using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;

namespace AgentGlance {
 // One state machine per exact Codex conversation. All UIA calls are
 // read-only and run on a separate MTA. Never inspect a message or editor.
 sealed class DesktopConversation {
  internal readonly string Id,Name,Key;
  readonly object gate=new object();
  readonly Dictionary<string,string> pending=new Dictionary<string,string>();
  readonly HashSet<string> notifications=new HashSet<string>();
  readonly DateTime installed=DateTime.UtcNow;
  DateTime sampled,started,footerAt,observed;
  internal DateTime LastCompletionUtc {get;private set;}
  string question,previousAnswer;
  bool busy,notified,wasActive;
  internal DesktopConversation(string id,string name){
   Id=id;Name=name;
   using(var sha=SHA256.Create())Key=SessionTitles.Key(sha,id);
  }
  internal static DesktopConversation Legacy(string directory){
   try{
    var link=Path.Combine(directory,"desktop-link.bin");
    if(!DesktopMetadata.LocalFile(link)||new FileInfo(link).Length>16384)return null;
    var record=Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(link),null,DataProtectionScope.CurrentUser)).Split('\n');
    Guid id;
    if(record.Length!=2||!Guid.TryParseExact(record[0],"D",out id)||id==Guid.Empty)return null;
    string name=SessionTitles.Clean(record[1]);
    if(name==null||name!=record[1])return null;
    return new DesktopConversation(record[0],name);
   }catch(Exception){return null;}
  }
  internal string Lookup(TaskInfo t){return t!=null&&t.Source=="Codex"&&t.Id==Key?Name:null;}
  internal TaskInfo[] Working(DateTime now){
   lock(gate){
    if(!busy||now<sampled||now-sampled>=TimeSpan.FromSeconds(5))return new TaskInfo[0];
    return new[]{new TaskInfo{Id=Key,Source="Codex",State="work",Start=started,Last=sampled,Reason=""}};
   }
  }
  internal Dictionary<string,string> Receipts(){lock(gate)return new Dictionary<string,string>(pending);}
  internal void Saved(IEnumerable<string> tokens){lock(gate)foreach(var token in tokens)pending.Remove(token);}
  string Token(string marker){
   using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Id+marker))).Replace("-","");
  }
  internal sealed class View {
   internal bool Working,Selected,Stop,DocumentOnly;
   internal string Wait;
   internal string User,Answer;
  }
  // The foreground client may suppress OS notifications. Require a user
  // action-control anchor observed during work and a NEW paired response
  // footer after that exact anchor, with both busy indicators gone.
  internal void Observe(View v,DateTime now){
   lock(gate){
    // Loss of accessibility is not a falling edge. Keep the prior
    // notification barrier, but never refresh a spinner through the gap.
    // A clock rollback cannot bridge two observations into a completion.
    if(now<sampled){question=null;previousAnswer=null;observed=DateTime.MinValue;}
    if(v==null){busy=false;return;}
    bool running=v.Working||v.Stop;
    if(running&&!wasActive){
     started=now;notified=false;question=null;previousAnswer=null;
    }
    if(running&&v.Selected&&v.User!=null&&v.Answer==null){
     if(question!=null&&question!=v.User){started=now;notified=false;}
     question=v.User;observed=now;
    }
    if(v!=null&&v.Selected&&v.Answer!=null){
     if(!running&&!notified&&question!=null&&question==v.User&&previousAnswer!=v.Answer&&
        now>=observed&&now-observed<TimeSpan.FromMinutes(2)){
      pending[Token("ui:"+question+":"+v.Answer)]=Key;
      notified=true;footerAt=now;LastCompletionUtc=now.ToUniversalTime();question=null;
     }
     if(!running)previousAnswer=v.Answer;
    }
    sampled=now;busy=running&&!notified;wasActive=running;
   }
  }
  internal const string Notice=" info [electron-message-handler] [desktop-notifications] received turn-complete conversationId=";
  internal static string NoticeTurn(string line,string id,DateTime since,DateTime utc,out DateTime stamp){
   stamp=DateTime.MinValue;
   if(line.Length<100||line.Length>1024||!line.Substring(24).StartsWith(Notice+id+" ",StringComparison.Ordinal))return null;
   if(!DateTime.TryParseExact(line.Substring(0,24),"yyyy-MM-dd'T'HH:mm:ss.fff'Z'",CultureInfo.InvariantCulture,
     DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out stamp)||stamp<since||stamp>utc.AddSeconds(2))return null;
   if(Regex.IsMatch(line,@" (?:status|turnStatus|cancelled|canceled|failed|interrupted|error|success)=",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))return null;
   var match=Regex.Match(line,@" turnId=([0-9a-f-]{36})(?: |$)");
   Guid turn;
   if(!match.Success||!Guid.TryParseExact(match.Groups[1].Value,"D",out turn)||turn==Guid.Empty||
     line.IndexOf(" turnId=",StringComparison.Ordinal)!=line.LastIndexOf(" turnId=",StringComparison.Ordinal))return null;
   return turn.ToString("D");
  }
  internal void NoticeLine(string line,DateTime utc){
   DateTime stamp;
   string turn=NoticeTurn(line,Id,installed,utc,out stamp);
   if(turn==null)return;
   string token=Token(turn);
   lock(gate){
    if(!notifications.Add(token))return;
    // At most one notification may mirror a single response footer.
    // Exact notification repeats are already rejected by token above.
    if(footerAt!=DateTime.MinValue&&Math.Abs((stamp.ToLocalTime()-footerAt).TotalSeconds)<12&&notified){
     footerAt=DateTime.MinValue;return;
    }
    if(stamp>LastCompletionUtc)LastCompletionUtc=stamp;
    pending[token]=Key;notified=true;busy=false;question=null;
   }
  }
 }
 // Only watch verified, unambiguous Codex sidebar buttons. An element
 // replacement is reconciled during the normal scan, even on a quiet desktop.
 sealed class SidebarWatch : IDisposable {
  readonly Dictionary<string,AutomationElement> bound=new Dictionary<string,AutomationElement>();
  readonly StructureChangedEventHandler structure;
  readonly AutomationPropertyChangedEventHandler property;
  internal SidebarWatch(Action signal){
   structure=(sender,args)=>signal();
   property=(sender,args)=>signal();
  }
  void Remove(AutomationElement row){
   try{Automation.RemoveStructureChangedEventHandler(row,structure);}catch(Exception){}
   try{Automation.RemoveAutomationPropertyChangedEventHandler(row,property);}catch(Exception){}
  }
  internal void Sync(Dictionary<string,AutomationElement> rows){
   foreach(string key in bound.Keys.Where(k=>!rows.ContainsKey(k)).ToArray()){
    Remove(bound[key]);bound.Remove(key);
   }
   foreach(var item in rows){
    if(bound.ContainsKey(item.Key))continue;
    try{
     Automation.AddStructureChangedEventHandler(item.Value,TreeScope.Subtree,structure);
     bound[item.Key]=item.Value;
    }catch(Exception){continue;}
    try{
     Automation.AddAutomationPropertyChangedEventHandler(item.Value,TreeScope.Subtree,property,AutomationElement.NameProperty);
    }catch(Exception){/* Structure events and the ordinary scan still work. */}
   }
  }
  public void Dispose(){foreach(var row in bound.Values)Remove(row);bound.Clear();}
 }
 // One pass over the Desktop notification stream and sidebar per poll.
 sealed class DesktopReader {
  internal SidebarWatch Watch;
  internal bool FoundClient,ReadIssue;
  internal readonly HashSet<string> Obscured=new HashSet<string>(StringComparer.Ordinal);
  // Only re-check controls which just lost a meaningful status. Never
  // inspect a dialog name, its children, or any image or message content.
  internal readonly HashSet<string> Guarded=new HashSet<string>(StringComparer.Ordinal);
  static bool Shielded(AutomationElement window){
   if(!window.Current.IsEnabled)return true;
   var dialog=window.FindFirst(TreeScope.Descendants,new AndCondition(
     new PropertyCondition(AutomationElement.IsDialogProperty,true),
     new PropertyCondition(AutomationElement.IsOffscreenProperty,false)));
   return dialog!=null;
  }
  internal static bool Unavailable(DesktopConversation.View v,bool blocked){
   return blocked&&v!=null&&!v.Working&&!v.Stop&&!Model.Waiting(v.Wait);
  }
  internal readonly HashSet<string> Ambiguous=new HashSet<string>(StringComparer.Ordinal);
  internal static bool FirstRow(HashSet<string> seen,HashSet<string> ambiguous,string name){
   if(seen.Add(name))return true;
   ambiguous.Add(name);return false;
  }
  readonly Dictionary<string,long> offsets=new Dictionary<string,long>();
  const string Notice=DesktopConversation.Notice;
  // Read only the main renderer notification stream of the installed
  // Desktop app. Start at EOF and ignore historical records and partial lines.
  void Tail(Process app,Action<string,DateTime> dispatch){
   var day=DateTime.UtcNow;
   string directory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Packages",new DirectoryInfo(Path.GetDirectoryName(app.MainModule.FileName)).Parent.Name.Split('_')[0]+"_2p2nqsd0c76g0",
    "LocalCache","Local","Codex","Logs",day.ToString("yyyy/MM/dd",CultureInfo.InvariantCulture));
   if(!Directory.Exists(directory))return;
   foreach(string path in Directory.GetFiles(directory,"codex-desktop-*-"+app.Id+"-t0-*.log")){
    if(!DesktopMetadata.LocalFile(path))continue;
    using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
     long pos;
     if(!offsets.TryGetValue(path,out pos))pos=Math.Max(0,input.Length-65536);
     if(pos>input.Length)pos=0;
     input.Position=Math.Max(pos,input.Length-524288);
     long next=input.Position;
     var bytes=new byte[4096];var line=new byte[1025];
     int count=0,n;
     while((n=input.Read(bytes,0,bytes.Length))>0){
      for(int i=0;i<n;i++){
       if(bytes[i]==10){
        if(count>100&&count<=1024&&line[24]==32&&line[25]=='i'&&line[31]=='e'){
         int j=0;
         for(;j<Notice.Length&&line[j+24]==Notice[j];j++){}
         if(j==Notice.Length)dispatch(Encoding.UTF8.GetString(line,0,count).TrimEnd('\r'),day);
        }
        count=0;next=input.Position-n+i+1;
       }else if(count<line.Length)line[count++]=bytes[i];
      }
     }
     offsets[path]=next;
    }
   }
  }
  static Condition Is(ControlType type){return new PropertyCondition(AutomationElement.ControlTypeProperty,type);}
  static Condition Named(string name){return new PropertyCondition(AutomationElement.NameProperty,name);}
  static Condition Any(params string[] names){return new OrCondition(names.Select(Named).ToArray());}
  static string Runtime(AutomationElement el){return String.Join(".",el.GetRuntimeId().Select(x=>x.ToString()).ToArray());}
  static bool IsRow(AutomationElement b){
   if(!b.Current.ClassName.Contains("sidebar-item"))return false;
   for(int i=0;i<3;i++){
    b=TreeWalker.ControlViewWalker.GetParent(b);
    if(b==null)return false;
    if(b.Current.ControlType==ControlType.ListItem)return true;
   }
   return false;
  }
  // A selected thread can remain open when the sidebar is closed. Require
  // all three exact, visible controls in the same verified app window.
  // No reply controls or text are examined on this path.
  internal static bool DocumentSignal(int documents,int headers,int stops,bool visible,bool enabled){
   return documents==1&&headers==1&&stops==1&&visible&&enabled;
  }
  static bool HasDocumentWork(AutomationElement doc,string name){
   const TreeScope scope=TreeScope.Descendants;
   if(doc.Current.IsOffscreen||!doc.Current.IsEnabled)return false;
   var bar=doc.FindFirst(scope,Is(ControlType.ToolBar));
   if(bar==null||bar.Current.IsOffscreen)return false;
   var heads=bar.FindAll(scope,new AndCondition(Is(ControlType.Button),Named(name)));
   if(heads.Count!=1||heads[0].Current.IsOffscreen)return false;
   var stops=doc.FindAll(scope,new AndCondition(Is(ControlType.Button),Any("停止","Stop","Stop generating")));
   return stops.Count==1&&DocumentSignal(1,heads.Count,stops.Count,!stops[0].Current.IsOffscreen,
    stops[0].Current.IsEnabled)&&doc.Current.Name==name;
  }
  static DesktopConversation.View Inspect(AutomationElement doc,AutomationElement row,string name){
   var scope=TreeScope.Descendants;
   var view=new DesktopConversation.View();
   foreach(AutomationElement node in row.FindAll(scope,Is(ControlType.StatusBar))){
    switch(node.Current.Name){
     case "正在处理":case "Working":case "Working…":case "In progress":view.Working=true;break;
     case "等待批准":case "等待审批":case "Waiting for approval":view.Wait="approval";break;
     case "等待用户输入":case "Waiting for user input":view.Wait="question";break;
    }
   }
   if(doc==null)return view;
   try{
   var bar=doc.FindFirst(scope,Is(ControlType.ToolBar));
   if(bar==null||bar.FindFirst(scope,new AndCondition(Is(ControlType.Button),Named(name)))==null)return view;
   view.Selected=true;
   view.Stop=HasDocumentWork(doc,name);
   var actions=doc.FindAll(scope,new AndCondition(Is(ControlType.Button),Any("复制消息","Copy message","复制","Copy","反馈","Feedback")));
   bool copy=false;
   foreach(AutomationElement a in actions){
    var parent=TreeWalker.ControlViewWalker.GetParent(a);
    if(parent==null||!parent.Current.ClassName.Contains("thread-scroll-container"))continue;
    string n=a.Current.Name;
    if(n=="复制消息"||n=="Copy message"){view.User=Runtime(a);view.Answer=null;}
    if(copy&&(n=="反馈"||n=="Feedback")&&view.User!=null)view.Answer=Runtime(a);
    copy=n=="复制"||n=="Copy";
   }
   }catch(Exception){view.Selected=view.Stop=false;view.User=view.Answer=null;}
   return view;
  }
  internal Dictionary<string,DesktopConversation.View> Read(HashSet<string> wanted,Action<string,DateTime> dispatch){
   var result=new Dictionary<string,DesktopConversation.View>(StringComparer.Ordinal);
   FoundClient=ReadIssue=false;Obscured.Clear();
   var ambiguous=Ambiguous;ambiguous.Clear();
   var seenRows=new HashSet<string>(StringComparer.Ordinal);
   var open=new Dictionary<string,AutomationElement>(StringComparer.Ordinal);
   var duplicates=new HashSet<string>(StringComparer.Ordinal);
   var candidates=new Dictionary<string,AutomationElement>(StringComparer.Ordinal);
   var bindings=new Dictionary<string,AutomationElement>();
   if(wanted.Count==0){if(Watch!=null)Watch.Sync(bindings);return result;}
   foreach(var process in Process.GetProcessesByName("ChatGPT"))using(process){
    try{
     if(process.MainWindowHandle==IntPtr.Zero)continue;
     string path=process.MainModule.FileName;
     if(!path.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps","OpenAI.Codex_"),StringComparison.OrdinalIgnoreCase)||
       !path.EndsWith(@"__2p2nqsd0c76g0\app\ChatGPT.exe",StringComparison.OrdinalIgnoreCase))continue;
     FoundClient=true;
     try{Tail(process,dispatch);}catch(Exception){}
     var windows=AutomationElement.RootElement.FindAll(TreeScope.Children,new PropertyCondition(AutomationElement.ProcessIdProperty,process.Id));
     foreach(AutomationElement window in windows)try{
      // A title is never an identifier. Only ask for verified candidate names.
      bool? covered=null;
      // If the accessibility tree contains no named rows at all, the
      // dialog flag is advisory only. Absence already means unknown.
      var names=wanted.ToArray();
      for(int n=0;n<names.Length;n+=48){
       var titles=names.Skip(n).Take(48).ToArray();
       var match=titles.Length==1?Named(titles[0]):Any(titles);
       var rows=window.FindAll(TreeScope.Descendants,new AndCondition(Is(ControlType.Button),match));
       if(rows.Count==0&&titles.Any(Guarded.Contains)){
        if(!covered.HasValue)covered=Shielded(window);
        if(covered.Value)foreach(string t in titles)if(Guarded.Contains(t))Obscured.Add(t);
       }
       // Resolve the same exact document names in one pass per batch.
       // Rewalking the entire desktop tree once per row delayed event scans.
       var docs=new Dictionary<string,AutomationElement>(StringComparer.Ordinal);
       var matched=window.FindAll(TreeScope.Descendants,new AndCondition(Is(ControlType.Document),match));
       foreach(AutomationElement document in matched)try{
        string key=document.Current.Name;
        if(!wanted.Contains(key))continue;
        if(!docs.ContainsKey(key))docs[key]=document;
        if(open.ContainsKey(key))duplicates.Add(key);else open[key]=document;
       }catch(ElementNotAvailableException){ReadIssue=true;}
       foreach(AutomationElement row in rows)try{
        if(!IsRow(row))continue;
        string title=row.Current.Name;
        if(!wanted.Contains(title))continue;
        // A disabled, covered or detached first row still contributes
        // ambiguity. Never choose a sibling by sidebar group order.
        if(!FirstRow(seenRows,ambiguous,title))continue;
        AutomationElement doc;docs.TryGetValue(title,out doc);
        var observation=Inspect(doc,row,title);
        if(Guarded.Contains(title)&&Unavailable(observation,true)){
         if(!covered.HasValue)covered=Shielded(window);
         if(covered.Value||!row.Current.IsEnabled){
          Obscured.Add(title);
          continue;
         }
        }
        result[title]=observation;
        if(Watch!=null)candidates[title]=row;
       }catch(Exception){ReadIssue=true;/* A detached sibling must not discard the remaining rows. */}
      }
     }catch(Exception){ReadIssue=true;/* A closing popup is not a failed app-wide scan. */}
    }catch(Exception){ReadIssue=true;}
   }
   foreach(string name in ambiguous)result.Remove(name);
   foreach(string name in duplicates){
    DesktopConversation.View v;
    if(result.TryGetValue(name,out v)){v.Selected=v.Stop=false;v.User=v.Answer=null;}
   }
   foreach(var pair in open){
    string name=pair.Key;
    if(result.ContainsKey(name)||ambiguous.Contains(name)||duplicates.Contains(name))continue;
    try{
     if(HasDocumentWork(pair.Value,name))result[name]=new DesktopConversation.View{Stop=true,DocumentOnly=true};
    }catch(Exception){ReadIssue=true;/* A detached document is not an idle observation. */}
   }
   if(Watch!=null){
    foreach(var pair in candidates){
     if(!result.ContainsKey(pair.Key))continue;
     try{
      var row=pair.Value;
      string id=Runtime(row);
      if(id.Length!=0)bindings[row.Current.ProcessId+":"+id]=row;
     }catch(Exception){/* Detached between read and subscription. */}
    }
    Watch.Sync(bindings);
   }
   return result;
  }
 }
}
