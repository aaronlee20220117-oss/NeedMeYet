using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace AgentGlance {
 // No tool IDs are recorded. A category stays pending until every observed
 // call and request in that group can be accounted for by a return.
 class ToolGroup {
  public int Starts, Requests, Returns;
  public bool Resolved {get{return Returns>=Math.Max(Starts,Requests);}}
 }
 class TaskInfo {
  internal string ResultId;
  internal bool Read;
  internal bool AwaitResume;
  // A wait is identified by the request, not later tool/agent activity.
  internal DateTime Requested;
  internal int RequestSequence;
  internal string SharedWaitKey;
  // Keep the timestamp of a matching return, never that of a later unrelated tool.
  internal Dictionary<string,Signal> ReturnedWaits;
  internal DateTime WaitEvidenceUtc;
  // A snapshot is not a request ID. Retain one observation for matching
  // a late return and a separate, stable boundary for display identity.
  internal DateTime WaitOriginUtc, WaitAfterUtc;
  internal string WaitOriginKey;
  internal bool Unread {get{return !String.IsNullOrEmpty(ResultId)&&!Read;}}
  public string Id, Title, Source, State, Reason;
  internal string OwnerKey {get{return Source+"|"+Id;}}
  public DateTime Start, Last;
  public int Agents, Questions;
  public bool ToolFailed,MissingEnd,HasStart,SawStop;
  // Start also identifies a first observation for navigation and wait keys.
  // Only the actual turn-start event may drive a real elapsed clock.
  internal DateTime? LinkedTurnStart;
  // Display-only and in-memory. Never a turn start or proof of activity.
  internal DateTime? FirstWorkingUtc;
  internal bool StartInvalidated;
  internal DateTime? TurnStart {
   get{return StartInvalidated||ResultId!=null?null:HasStart?(DateTime?)Start:LinkedTurnStart;}
  }
  public readonly Dictionary<string,ToolGroup> Tools=new Dictionary<string,ToolGroup>();
  public bool Terminal {get{return State=="ended"||State=="review"||State=="error";}}
  public bool HasQuestion {get{return Questions>0||Tools.ContainsKey("Question");}}
  public string Approval {
   get {
    foreach(var pair in Tools)if(pair.Value.Requests>0)
     return pair.Key==""||pair.Key=="Question"?"Review permission":pair.Key;
    return null;
   }
  }
  // A generic request and the matching uncategorized tool share a key.
  static string ToolKey(string reason){return reason=="Review permission"?"":reason;}
  public void UpdateTool(string kind,string reason){
   string key=ToolKey(reason);
   ToolGroup group;
   if(!Tools.TryGetValue(key,out group)){
    if(kind!="PreToolUse"&&kind!="PermissionRequest")return;
    Tools[key]=group=new ToolGroup();
   }
   if(kind=="PreToolUse")group.Starts++;
   else if(kind=="PermissionRequest")group.Requests++;
   else {group.Returns++;if(group.Resolved)Tools.Remove(key);}
  }
  // The hook omits call IDs. A request belongs to its own tool category.
  // Never reuse another category's timestamp, identity or retirement.
  internal sealed class Signal {
   internal string Group,State,Reason,Key;
   internal DateTime When,ReturnedUtc;
   internal int Sequence;
  }
  readonly List<Signal> signals=new List<Signal>();
  int nextSignal;
  internal void UpdateRequests(string kind,string reason,DateTime time,string fileKey){
   string group=ToolKey(reason);
   bool permission=kind=="PermissionRequest";
   bool direct=kind=="Question"||kind=="Elicitation";
   if(permission||direct||(kind=="PreToolUse"&&group=="Question")){
    string state=permission?"approval":"question";
    int seq=++nextSignal;
    string detail=permission?(group==""||group=="Question"?"Review permission":group):"Reply requested";
    // The writer's anonymous file suffix survives insertion of an earlier
    // event and replay. No path, official request ID or content is stored.
    string identity=fileKey!=null&&Regex.IsMatch(fileKey,@"\A[0-9]{19}_[0-9a-f]{32}\z")?
     Id+"|event|"+fileKey+"|"+state:Id+"|"+Start.Ticks+"|"+time.Ticks+"|"+seq+"|"+state;
    signals.Add(new Signal{Group=direct?null:group,State=state,Reason=detail,When=time,Sequence=seq,Key=identity});
   }else if(kind=="ElicitationResult"?Questions==0:
     (kind=="PostToolUse"||kind=="PostToolUseFailure")&&!Tools.ContainsKey(group)){
    if(kind=="ElicitationResult")group=null;
    for(int i=signals.Count-1;i>=0;i--){
     var signal=signals[i];if(signal.Group!=group)continue;
     if(ReturnedWaits==null)ReturnedWaits=new Dictionary<string,Signal>();
     signal.ReturnedUtc=time.ToUniversalTime();
     ReturnedWaits[signal.Key]=signal;
     signals.RemoveAt(i);
    }
   }
   SelectRequest();
  }
  void SelectRequest(){
   Signal selected=null;
   foreach(var s in signals)
    if(selected==null||s.State=="approval"||selected.State=="question")selected=s;
   State=selected==null?"work":selected.State;
   Reason=selected==null?"":selected.Reason;
   Requested=selected==null?DateTime.MinValue:selected.When;
   RequestSequence=selected==null?0:selected.Sequence;
   SharedWaitKey=selected==null?null:selected.Key;
  }
  // A closed turn can revoke only requests already observed on its open
  // side. Reject late writers, synthetic fallback keys and future events.
  long EventTicks(Signal s){
   long written;
   string prefix=Id+"|event|";
   return s.Key.StartsWith(prefix,StringComparison.Ordinal)&&s.Key.Length>=prefix.Length+19&&
    Int64.TryParse(s.Key.Substring(prefix.Length,19),out written)&&written>0?written:0;
  }
  bool WrittenBy(Signal s,DateTime limit){
   if(s.When.ToUniversalTime()>limit)return false;
   long written=EventTicks(s);
   return written>0&&written<=limit.Ticks;
  }
  internal bool IssuedAfter(DateTime end){
   return Requested.ToUniversalTime()>end&&signals.Any(s=>s.Key==SharedWaitKey&&EventTicks(s)>end.Ticks);
  }
  // A delayed status has no request ID. Only an unambiguous interval in
  // this turn can disqualify that mirror. Never consume a live signal.
  internal bool ClosedAt(string type,DateTime stamp){return ReturnedThrough(type,stamp)!=DateTime.MinValue;}
  internal DateTime ReturnedThrough(string type,DateTime stamp){
   // A later request cannot overlap this older sample. It stays in the
   // ledger, even if a subsequent interruption leaves it without a return.
   if(ReturnedWaits==null||signals.Any(s=>s.State==type&&s.When.ToUniversalTime()<=stamp))return DateTime.MinValue;
   DateTime found=DateTime.MinValue;
   foreach(var s in ReturnedWaits.Values){
    if(s.State!=type||stamp>=s.ReturnedUtc||!WrittenBy(s,stamp))continue;
    if(found!=DateTime.MinValue)return DateTime.MinValue;
    found=s.ReturnedUtc;
   }
   return found;
  }
  internal bool NewerRequest(DateTime stamp){
   if(Requested.ToUniversalTime()>stamp)return true;
   return signals.Any(s=>s.Key==SharedWaitKey&&s.Key.StartsWith(Id+"|event|",StringComparison.Ordinal)&&!WrittenBy(s,stamp));
  }
  internal HashSet<string> LiveWaitKeys(DateTime utc){
   return new HashSet<string>(signals.Where(s=>WrittenBy(s,utc)).Select(s=>s.Key));
  }
  internal void ReconcileRequests(DateTime through,DateTime priorScan,HashSet<string> retired){
   if(Terminal||signals.Count==0)return;
   for(int i=signals.Count-1;i>=0;i--){
    var s=signals[i];
    DateTime when=s.When.ToUniversalTime();
    if(!retired.Contains(s.Key)){
     // Both clocks must precede a live negative boundary. An event can
     // carry an earlier timestamp but be emitted after the host sampled.
     bool covered=when<=through&&(!s.Key.StartsWith(Id+"|event|",StringComparison.Ordinal)||WrittenBy(s,through));
     if(!covered&&!WrittenBy(s,priorScan))continue;
    }
    retired.Add(s.Key);signals.RemoveAt(i);
   }
   // A resumed conversation is not proof of an individual tool return.
   // Leave the raw tool counts intact for overlap checks and history.
   SelectRequest();
  }
  public void Finish(bool sawStop){
   if(ToolFailed){State="error";Reason="Tool failure reported";}
   else {
    State="review";
    if(Approval!=null)Reason=HasQuestion?"Approval and reply unconfirmed":"Approval unconfirmed";
    else if(HasQuestion)Reason="Reply unconfirmed";
    else if(Tools.Count>0)Reason="Tool return unconfirmed";
    else if(Agents>0)Reason="Agent status unconfirmed";
    else if(!sawStop)Reason="Turn status unknown";
    else {State="ended";Reason="Stop observed";}
   }
   Agents=0;
  }
 }
 class Model {
  public readonly Dictionary<string,TaskInfo> Tasks=new Dictionary<string,TaskInfo>();
  // Historical rows use event labels only. Subsequent prompts replace the
  // current instance; retain the previous turn even for the same session.
  readonly List<TaskInfo> past=new List<TaskInfo>();
  readonly Dictionary<string,DateTime> hidden=new Dictionary<string,DateTime>();
  internal TaskInfo[] Results=new TaskInfo[0];
  public void ResetEvents(){Tasks.Clear();past.Clear();}
  // A delayed mirror may describe a turn that has already been replaced.
  // Never borrow a return from an earlier turn across an uncovered gap.
  internal TaskInfo WaitTurn(TaskInfo latest,DateTime utc){
   if(latest.Start.ToUniversalTime()<=utc)return latest;
   for(int i=past.Count-1;i>=0;i--){
    var t=past[i];
    if(t.Id!=latest.Id||t.Source!=latest.Source||t.Start.ToUniversalTime()>utc)continue;
    return t.Last.ToUniversalTime()>=utc?t:null;
   }
   return null;
  }
  internal bool SamePrompt(string key,long born){
   var start=Tasks[key].Start;
   long prompt=(start.ToUniversalTime().Ticks-621355968000000000L)/10000;
   return born<=prompt&&prompt-born<=5000&&!past.Any(t=>t.Id==key&&t.HasStart&&
    (t.Start.ToUniversalTime().Ticks-621355968000000000L)/10000>=born);
  }
  public static string Key(TaskInfo t){
   if(t.ResultId!=null)return t.ResultId;
   if(Waiting(t.State))return t.SharedWaitKey??WaitKey(t);
   return t.Id+"|"+t.Start.Ticks+"|"+t.Last.Ticks+"|"+t.State;
  }
  // Only confirmed requests and receipt records can require action. End
  // reasons describe history and must never manufacture an alert or work.
  internal static bool IsAlert(TaskInfo t){return t.ResultId==null?Waiting(t.State):t.Unread;}
  internal static bool IsWorking(TaskInfo t,DateTime now){return t.ResultId==null&&Status(t,now)=="work";}
  static bool LiveSignal(TaskInfo t,DateTime now){return IsAlert(t)||IsWorking(t,now);}
  public static bool CanHide(TaskInfo t,DateTime now){return t!=null&&IsAlert(t);}
  public void Hide(TaskInfo t,DateTime now){if(CanHide(t,now))hidden[Key(t)]=t.WaitEvidenceUtc;}
  public void Restore(){hidden.Clear();}
  public bool IsHidden(TaskInfo t){return hidden.Count>0&&hidden.ContainsKey(Key(t));}
  static string WaitKey(TaskInfo t){
   if(t.WaitAfterUtc!=DateTime.MinValue)return t.OwnerKey+"|after|"+t.WaitAfterUtc.Ticks+"|"+t.State;
   return t.Id+"|"+t.Start.Ticks+"|"+t.Requested.Ticks+"|"+t.RequestSequence+"|"+t.State;
  }
  internal DateTime HiddenObservation(TaskInfo row){
   DateTime at;
   return hidden.Count>0&&hidden.TryGetValue(WaitKey(row),out at)?at:DateTime.MinValue;
  }
  internal void SplitWait(TaskInfo row,DateTime through,DateTime folded){
   // A return predating the first joined observation cannot split it.
   if(through<row.WaitOriginUtc||through<=row.WaitAfterUtc||through>=row.WaitEvidenceUtc)return;
   row.SharedWaitKey=null;
   // A late return can arrive after the user already hid the successor.
   // Carry only a hide made on evidence strictly beyond that return.
   bool keep=folded>through;
   row.WaitAfterUtc=through;
   row.WaitOriginUtc=keep?folded:row.WaitEvidenceUtc;
   row.WaitOriginKey=null;
   row.Start=row.Last=row.WaitEvidenceUtc.ToLocalTime();
   if(keep)hidden[Key(row)]=folded;
  }
  // Event ingestion always uses the raw ledger. Apply the same title gate
  // before ranking cards, taking history limits, or deriving global counts.
  internal Func<TaskInfo,bool> HasTitle;
  bool Included(TaskInfo t){return HasTitle==null||HasTitle(t);}
  // History uses the existing title rule. LIVE also requires current eligibility.
  internal Func<TaskInfo,bool> LiveEligible;
  internal Func<TaskInfo,bool> DesktopAllows;
  bool InLiveScope(TaskInfo t){return (DesktopAllows==null||DesktopAllows(t))&&(LiveEligible==null?Included(t):LiveEligible(t));}
  internal ReliabilitySource MetricSource;
  internal TaskInfo[] LinkedWork=new TaskInfo[0];
  internal TaskInfo[] CoverageGaps=new TaskInfo[0];
  // View continuity only. A gap never becomes an event, run, notification
  // or history row. Share the same live title and revocation checks.
  internal IEnumerable<TaskInfo> LastConfirmed(DateTime now){
   foreach(var t in CoverageGaps){
    if(t.Last>now||!InLiveScope(t))continue;
    if(Results.Any(r=>r.Source==t.Source&&r.Id==t.Id&&r.Last>=t.Last))continue;
    TaskInfo active;
    if(Tasks.TryGetValue(t.Id,out active)&&active.Source==t.Source&&
       (active.Terminal||Waiting(active.State)||active.HasStart&&active.Start>t.Last)&&active.Last>=t.Last)continue;
    yield return t;
   }
  }
  internal TaskInfo[] DisplayQueue(TaskInfo[] live,DateTime now){
   if(CoverageGaps.Length==0)return live;
   return live.Concat(LastConfirmed(now).Where(t=>t.State=="last-confirmed").OrderByDescending(t=>t.Last).ThenBy(t=>t.Id,StringComparer.Ordinal)).ToArray();
  }
  IEnumerable<TaskInfo> AllRows(){
   // An old terminal hook must not mask newer work, or a new status mask a receipt.
   return Tasks.Values.Where(t=>t.Terminal||!LinkedWork.Any(x=>x.Id==t.Id&&x.Source==t.Source))
    .Concat(past).Concat(Results).Concat(LinkedWork);
  }
  IEnumerable<TaskInfo> Rows(){return AllRows().Where(Included);}
  internal IEnumerable<TaskInfo> TitleCandidates(DateTime now,bool history,bool garden){
   return AllRows().Where(t=>LiveSignal(t,now)||(history&&t.Terminal)||
    (garden&&t.SawStop&&t.Last.Date==now.Date));
  }
  public int HiddenCount(){return hidden.Count==0?0:AllRows().Count(t=>InLiveScope(t)&&IsAlert(t)&&IsHidden(t));}
  public TaskInfo[] Recent(){
   // Limit only the named history projection. LIVE and receipts use all rows.
   return Rows().Where(t=>t.Terminal).OrderByDescending(t=>t.Last.ToUniversalTime())
    .ThenByDescending(t=>t.Start.ToUniversalTime()).ThenBy(t=>t.Id,StringComparer.Ordinal)
    .ThenBy(t=>t.ResultId,StringComparer.Ordinal).Take(5).ToArray();
  }
  public int StopsToday(DateTime now){
   return AllRows().Count(t=>InLiveScope(t)&&t.SawStop&&t.Last.Date==now.Date&&t.Last<=now);
  }
  // Counters and navigation share one eligible set. Hiding changes only
  // visibility. An ordinary Stop is a history record, not a result receipt.
  internal IEnumerable<TaskInfo> Active(DateTime now){
   return AllRows().Where(t=>LiveSignal(t,now)&&InLiveScope(t));
  }
  public TaskInfo[] Live(DateTime now){return VisibleCards(Active(now));}
  internal TaskInfo[] VisibleCards(IEnumerable<TaskInfo> active){
   // The active set already excludes stale work and closed turns.
   return active.Where(t=>!IsHidden(t)).OrderBy(Priority).ThenByDescending(t=>t.Last).ToArray();
  }
  public void Apply(Dictionary<string,object> e,string fileKey=null) {
   string id=Get(e,"id"), kind=Get(e,"event"), reason=Get(e,"reason");
   DateTime time;
   if(id==""||!DateTime.TryParse(Get(e,"time"),out time))return;
   time=time.ToLocalTime();
   TaskInfo t;
   bool start=kind=="UserPromptSubmit"||kind=="TurnStart";
   bool fail=kind=="StopFailure"||kind=="Interrupt"||kind=="TurnFailed";
   if(Tasks.TryGetValue(id,out t)&&time<t.Last)return;
   // A resumed Desktop session may issue tools without UserPromptSubmit.
   // SessionStart alone is not work. A late return never starts a turn.
   if(t!=null&&t.Terminal&&kind=="SessionStart"){t.AwaitResume=true;return;}
   if(t!=null&&kind=="SessionEnd")t.AwaitResume=false;
   bool resumed=t!=null&&t.Terminal&&t.AwaitResume&&
    (kind=="PreToolUse"||kind=="PermissionRequest"||kind=="Elicitation"||kind=="Question");
   if((start||resumed)&&t!=null&&t.State!="idle"){
    if(!t.Terminal){t.MissingEnd=true;t.Finish(false);}
    past.Add(t);
   }
   if(t==null||start||resumed){
    t=new TaskInfo{Id=id,HasStart=start,Source=Get(e,"source"),State="idle",Start=time,Last=time,Reason=""};
    Tasks[id]=t;
   }
   // Only a new prompt starts a fresh turn. A late Stop or SessionEnd
   // cannot erase a failure, an unresolved wait or the actual end time.
   if(fail){
    if(t.State=="error")return;
    t.State="error";t.Reason=kind=="Interrupt"?"Interrupted":"Turn failed";
    if(!t.SawStop)t.Last=time;
    t.Agents=0;return;
   }
   if(t.Terminal&&kind=="PostToolUseFailure"&&t.State!="error"){
    t.State="error";t.Reason="Tool failure reported";return;
   }
   if(t.Terminal||kind=="SessionStart")return;
   switch(kind){
    case "UserPromptSubmit":case "TurnStart":break;
    case "PreToolUse":case "PermissionRequest":case "PostToolUse":case "PostToolUseFailure":
     if(kind=="PostToolUseFailure")t.ToolFailed=true;
     t.UpdateTool(kind,reason);break;
    case "Elicitation":case "Question":t.Questions++;break;
    case "ElicitationResult":t.Questions=Math.Max(0,t.Questions-1);break;
    case "SubagentStart":t.Agents++;break;
    case "SubagentStop":t.Agents=Math.Max(0,t.Agents-1);break;
    case "Stop":case "TurnCompleted":t.Last=time;t.SawStop=true;t.Finish(true);return;
    case "SessionEnd":
     if(t.State!="idle"){t.Last=time;t.MissingEnd=true;t.Finish(false);}
     return;
    default:return;
   }
   t.Last=time;
   t.UpdateRequests(kind,reason,time,fileKey);
  }
  public static string Get(Dictionary<string,object> e,string key){object o;return e.TryGetValue(key,out o)&&o!=null?Convert.ToString(o):"";}
  public static string Status(TaskInfo t,DateTime now){
   // Silence cannot answer a pending question or resolve a permission request.
   return t.State=="work"&&(now-t.Last).TotalMinutes>=5?"stale":t.State;
  }
  public static bool Waiting(string s){return s=="approval"||s=="question";}
  // Preserve the existing order of waits, then receipts. Both outrank work.
  static int Priority(TaskInfo t){return Waiting(t.State)?0:t.Unread?1:2;}
  public TaskInfo[] Visible(DateTime now){return Live(now).Where(t=>(now-t.Last).TotalHours<12).ToArray();}
 }
 // Only trusted local name metadata is eligible. Never copy these names
 // into the event ledger, output files, captions or preferences.
 sealed class SessionTitles {
  readonly string path;
  readonly Dictionary<string,string> names=new Dictionary<string,string>();
  static readonly Regex idField=new Regex(@"(?:^\s*\{|,)\s*""id""\s*:\s*""([a-fA-F0-9-]{36})""");
  public SessionTitles(string file){path=file;}
  public static string IndexPath(){
   string home=Environment.GetEnvironmentVariable("CODEX_HOME");
   if(String.IsNullOrWhiteSpace(home))home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
   try {
    // Never follow a network home, mapped network drive, or junction.
    if(!Regex.IsMatch(home,@"^[a-zA-Z]:[\\/]"))return null;
    var dir=new DirectoryInfo(home);
    if(new DriveInfo(dir.Root.FullName).DriveType!=DriveType.Fixed)return null;
    for(var d=dir;d!=null;d=d.Parent)if((d.Attributes&FileAttributes.ReparsePoint)!=0)return null;
    return Path.Combine(dir.FullName,"session_index.jsonl");
   }catch(Exception){return null;}
  }
  public static string Key(SHA256 sha,string id){
   byte[] hash=sha.ComputeHash(Encoding.UTF8.GetBytes("Codex"+id));
   return BitConverter.ToString(hash,0,6).Replace("-","").ToLowerInvariant();
  }
  public static string Clean(string value){
   if(String.IsNullOrWhiteSpace(value)||value.Length>4096)return null;
   // Collapse line breaks and suppress bidi overrides and invisible separators.
   value=Regex.Replace(value,@"[\u061C\u200B\u200E\u200F\u202A-\u202E\u2066-\u2069\uFEFF]","");
   value=Regex.Replace(value,@"[\s\p{Cc}]+"," ").Trim();
   if(value==""||value.IndexOf('\uFFFD')>=0||Regex.IsMatch(value,@"\A(?:Codex|Claude)\s*[·•:#-]\s*[0-9a-f]{6,12}\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))return null;
   Guid uuid;
   if(Guid.TryParseExact(value,"D",out uuid)||Regex.IsMatch(value,@"\A[\p{Cf}\p{Mn}\s]+\z"))return null;
   try{new UTF8Encoding(false,true).GetByteCount(value);}
   catch(EncoderFallbackException){return null;}
   return value;
  }
  public string Lookup(TaskInfo t){
   string name;
   return t!=null&&t.Source=="Codex"&&t.Id!=null&&names.TryGetValue(t.Id,out name)?name:null;
  }
  // Never promote an index-only name to LIVE. During an unavailable scan
  // retain only titles already confirmed for the same in-scope sessions.
  readonly Dictionary<string,string> verified=new Dictionary<string,string>();
  bool registeredLocal;
  readonly HashSet<string> localKeys=new HashSet<string>();
  readonly Dictionary<string,string> remoteNames=new Dictionary<string,string>();
  internal string LiveName(TaskInfo t,DesktopConversation linked=null){
   if(t==null||t.Source!="Codex"||t.Id==null)return null;
   string name;
   if(verified.TryGetValue(t.Id,out name))return name;
   // A registered remote thread need not have a local SQLite row. Preserve
   // only that exact binding. Once a local row is seen it governs lifecycle.
   if(remoteNames.TryGetValue(t.Id,out name))return name;
   return !registeredLocal&&linked!=null?linked.Lookup(t):null;
  }
  public void Refresh(IEnumerable<TaskInfo> visible,DesktopConversation linked=null,DesktopDirectory directory=null){
   names.Clear();remoteNames.Clear();
   if(path==null)return;
   var wanted=new HashSet<string>(visible.Where(t=>t!=null&&t.Source=="Codex"&&t.Id!=null&&Regex.IsMatch(t.Id,@"\A[0-9a-f]{12}\z")).Select(t=>t.Id));
   foreach(string k in verified.Keys.Where(k=>!wanted.Contains(k)).ToArray())verified.Remove(k);
   if(wanted.Count==0)return;
   var owners=new Dictionary<string,string>();
   ReadIndex(wanted,owners);
   // Recheck each poll even when a WAL update has not changed the main file.
   var admitted=new HashSet<string>();
   var native=new HashSet<string>();
   bool complete=DesktopMetadata.Read(Path.Combine(Path.GetDirectoryName(path),"state_5.sqlite"),wanted,owners,names,admitted,native,
    directory==null?null:directory.ListedOrigins());
   localKeys.UnionWith(native);
   if(directory!=null)foreach(var pair in directory.Remote()){
    string prior;
    if(owners.TryGetValue(pair.Key,out prior)&&prior!=pair.Value){localKeys.Add(pair.Key);verified.Remove(pair.Key);admitted.Remove(pair.Key);}
    if(localKeys.Contains(pair.Key)||!wanted.Contains(pair.Key))continue;
    string n=directory.Lookup(new TaskInfo{Id=pair.Key,Source="Codex"});
    if(n!=null)remoteNames[pair.Key]=n;
   }
   if(complete)verified.Clear(); // successful absence also revokes eligibility
   if(linked!=null){
    string owner;
    if(native.Contains(linked.Key)||(owners.TryGetValue(linked.Key,out owner)&&owner!=linked.Id))
     registeredLocal=true;
   }
   foreach(var key in wanted){
    string name;
    if(names.TryGetValue(key,out name)&&(String.Equals(name,key,StringComparison.OrdinalIgnoreCase)||
     String.Equals(name,key.Substring(0,6),StringComparison.OrdinalIgnoreCase)))names.Remove(key);
    string owner;
    if(owners.TryGetValue(key,out owner)&&(owner==""||(linked!=null&&key==linked.Key&&owner!=linked.Id))){verified.Remove(key);continue;}
    if(complete&&admitted.Contains(key)&&names.TryGetValue(key,out name))verified[key]=name;
   }
  }
  void ReadIndex(HashSet<string> wanted,Dictionary<string,string> owners){
   try{
    if(!DesktopMetadata.LocalFile(path))return;
    using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
    using(var input=new StreamReader(stream,Encoding.UTF8))
    using(var sha=SHA256.Create()){
     var json=new JavaScriptSerializer();
     var times=new Dictionary<string,DateTimeOffset>();
     string line;
     while((line=input.ReadLine())!=null){
      // Inspect only IDs before deserializing a matching metadata row.
      if(line.Length>65536)continue;
      Match m=idField.Match(line);
      if(!m.Success)continue;
      string id=m.Groups[1].Value;
      Guid parsed;
      if(!Guid.TryParseExact(id,"D",out parsed))continue;
      string key=Key(sha,id);
      if(!wanted.Contains(key))continue;
      Dictionary<string,object> row;
      try{row=json.Deserialize<Dictionary<string,object>>(line);}
      catch(ArgumentException){continue;}
      catch(InvalidOperationException){continue;}
      if(row==null||Model.Get(row,"id")!=id)continue;
      string owner;
      if(owners.TryGetValue(key,out owner)&&owner!=id){
       owners[key]="";names.Remove(key);continue; // Ambiguous short hash.
      }
      owners[key]=id;
      object raw;
      if(!row.TryGetValue("thread_name",out raw))continue;
      DateTimeOffset at,last;
      if(DateTimeOffset.TryParse(Model.Get(row,"updated_at"),CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out at)){
       if(times.TryGetValue(key,out last)&&at<last)continue;
       times[key]=at;
      }
      string name=Clean(raw as string);
      if(name==null)names.Remove(key);else names[key]=name;
     }
    }
   }catch(Exception){names.Clear();} // A missing, locked or changing index is optional.
  }
 }
 // Draw the non-system controls in device pixels with grayscale antialiasing.
 static class Chrome {
  public static void Label(Graphics g,string text,Color color,Size bounds,float em,bool bold){
   g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
   using(var f=new Font(bold?"Segoe UI Semibold":"Segoe UI",em,FontStyle.Regular,GraphicsUnit.Pixel))
   using(var b=new SolidBrush(color))
   using(var sf=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,
    FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter})
    g.DrawString(text,f,b,new RectangleF(0,0,bounds.Width,bounds.Height),sf);
  }
 }
 sealed class PanelButton:Button {
  bool hover;
  public PanelButton(){DoubleBuffered=true;ResizeRedraw=true;FlatStyle=FlatStyle.Flat;}
  protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
  protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
  protected override void OnPaint(PaintEventArgs e){
   var g=e.Graphics;
   g.Clear(Box.black);
   bool primary=Text=="MARK READ"||Text=="RETRY READ";
   string label=Text=="MARK READ"?"标为已读":Text=="RETRY READ"?"重试已读":
    Text=="HIDE HERE"?"本机隐藏":Text=="RESTORE"?"恢复":Text=="NEXT"?"下一张":
    Text=="HISTORY"?"历史":Text=="BACK"?"返回":Text;
   g.SmoothingMode=SmoothingMode.AntiAlias;
   if(primary||hover||Focused&&ShowFocusCues){
    float inset=Height*.07f;
    using(var shape=Box.Round(inset,inset,Width-2*inset,Height-2*inset,Height*.42f))
    using(var fill=new SolidBrush(primary?(hover?Box.cream:Box.finish):Color.FromArgb(54,54,59))){
     g.FillPath(fill,shape);
     if(Focused&&ShowFocusCues)using(var pen=new Pen(primary?Box.black:ForeColor,1))g.DrawPath(pen,shape);
    }
   }
   g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
   using(var f=new Font("Microsoft YaHei UI",Height*.43f,FontStyle.Bold,GraphicsUnit.Pixel))
   using(var pen=new SolidBrush(primary?Box.black:Text=="NEXT"||hover?Box.cream:Box.soft))
   using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap})
    g.DrawString(label,f,pen,ClientRectangle,format);

  }
 }
 sealed class PanelInfo:Label {
  public PanelInfo(){DoubleBuffered=true;ResizeRedraw=true;}
  protected override void OnPaint(PaintEventArgs e){
   Chrome.Label(e.Graphics,Text,ForeColor,ClientSize,Height*0.60f,false);
  }
 }
 partial class MainWindow:Form {
  readonly SessionTitles titles;
  readonly Box box=new Box(); readonly Button theme=new PanelButton(), next=new PanelButton(), pin=new PanelButton(),history=new PanelButton();
  readonly DesktopDirectory linked;
  bool partialCoverage;
  string NameFor(TaskInfo t){return titles.Lookup(t)??(linked==null?null:linked.Lookup(t));}
  readonly ResultInbox inbox;
  readonly PanelButton mark=new PanelButton();
  string pressedResult;
  readonly PanelButton local=new PanelButton();
  readonly Label info=new PanelInfo();
  readonly Timer timer=new Timer(); readonly Model model=new Model(); readonly JavaScriptSerializer json=new JavaScriptSerializer();
  readonly string events=Environment.GetEnvironmentVariable("AGENTGLANCE_EVENT_DIR")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AgentGlance","events");
  readonly HashSet<string> seen=new HashSet<string>();
  string newestFile="";
  DateTime poll=DateTime.MinValue; int skin=Scenes.FlowerId, workSkin=0, demoIndex=0; bool demo;
  [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);
  int layoutDpi;
  Icon panelIcon,smallPanelIcon;
  internal int WindowDpi(){
   try{uint dpi=GetDpiForWindow(Handle);if(dpi>0)return (int)dpi;}
   catch(EntryPointNotFoundException){}
   using(var g=CreateGraphics())return (int)Math.Round(g.DpiX);
  }
  int Px(int units){return (int)Math.Round(units*layoutDpi/96.0,MidpointRounding.AwayFromZero);}
  void SetPanelIcon(){
   var big=Brand.AtSize(Px(32));var small=Brand.AtSize(Px(16));
   var prior=panelIcon;var priorSmall=smallPanelIcon;
   panelIcon=big;smallPanelIcon=small;
   Icon=big;
   SetWindowIcons();
   if(prior!=null)prior.Dispose();
   if(priorSmall!=null)priorSmall.Dispose();
  }
  void SetWindowIcons(){
   if(!IsHandleCreated||panelIcon==null||smallPanelIcon==null)return;
   const int WM_SETICON=0x80;
   SendMessage(Handle,WM_SETICON,new IntPtr(1),panelIcon.Handle);
   SendMessage(Handle,WM_SETICON,IntPtr.Zero,smallPanelIcon.Handle);
  }

  // Form synthesizes a small icon after HandleCreated. Install the exact
  // multi-size ICO frames once the framework has finished creating the HWND.
  protected override void CreateHandle(){
   base.CreateHandle();SetWindowIcons();
  }
  internal void ApplyDpi(int dpi){
   if(dpi<=0)return;
   bool changed=layoutDpi!=dpi;
   layoutDpi=dpi;
   SuspendLayout();
   try{
    LayoutSquare(offlinePreview?Px(320):pocketSize);
    if(changed)SetPanelIcon();
   }finally{ResumeLayout(false);}
   Invalidate(true);
  }
  protected override void OnLoad(EventArgs e){
   base.OnLoad(e);
   ApplyDpi(WindowDpi());
   StartDisplay();
   var work=Screen.FromHandle(Handle).WorkingArea;
   Location=new Point(work.X+(work.Width-Width)/2,work.Y+(work.Height-Height)/2);
   RestoreWindow();
  }
  protected override void WndProc(ref Message msg){
   if(msg.Msg==0x02B1||msg.Msg==0x218||msg.Msg==0x16)PresenceMessage(msg.Msg,unchecked((int)msg.WParam.ToInt64()));
   const int WmDpiChanged=0x02E0;
   if(msg.Msg==WmDpiChanged&&layoutDpi!=0){
    int dpi=(int)(msg.WParam.ToInt64()&0xffff);
    Point nextLocation=msg.LParam==IntPtr.Zero?Location:new Point(Marshal.ReadInt32(msg.LParam),Marshal.ReadInt32(msg.LParam,4));
    // The window is a pixel target. Accept the suggested position, never its DPI-scaled extent.
    Location=nextLocation;
    ApplyDpi(dpi);ClampSquare();msg.Result=IntPtr.Zero;
    return;
   }
   base.WndProc(ref msg);
  }
  protected override void Dispose(bool disposing){
   if(disposing){StopMetrics();StopDisplay();if(linked!=null)linked.Close();timer.Dispose();if(panelIcon!=null){panelIcon.Dispose();panelIcon=null;}if(smallPanelIcon!=null){smallPanelIcon.Dispose();smallPanelIcon=null;}}
   base.Dispose(disposing);
  }
  public MainWindow(bool startLive=true,string journalDirectory=null,bool discover=false){
   selection=new CardSelection(model);
   string indexPath=startLive?SessionTitles.IndexPath():null;
   titles=new SessionTitles(indexPath);
   if(indexPath!=null&&journalDirectory!=null)inbox=new ResultInbox(indexPath,journalDirectory);
   if(discover&&inbox!=null)linked=DesktopDirectory.Open(journalDirectory,Path.GetDirectoryName(indexPath));
   StartMetrics(journalDirectory);
   model.HasTitle=t=>NameFor(t)!=null;
   model.LiveEligible=t=>titles.LiveName(t)!=null;
   demo=!startLive;offlinePreview=!startLive;
   if(startLive)breaks=new ActiveBreaks(journalDirectory);
   AutoScaleMode=AutoScaleMode.None;
   Text=Brand.Name+" | LIVE";BackColor=Box.caseColor;ForeColor=Color.White;
   FormBorderStyle=FormBorderStyle.None;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;
   Controls.Add(box);
   info.ForeColor=Color.FromArgb(174,179,185);info.TextAlign=ContentAlignment.MiddleCenter;Controls.Add(info);

   AddButton(theme,"THEME",OpenThemes);
   theme.AccessibleDescription="Select separate working and standby scenes.";
   AddButton(next,"NEXT",Advance);
   AddButton(pin,"PIN",TogglePin);
   AddButton(history,"HISTORY",ToggleHistory);
   AddButton(mark,"MARK READ",()=>{MarkRead(pressedResult??(box.Task==null?null:box.Task.ResultId));pressedResult=null;});
   mark.AccessibleDescription="Acknowledge this result locally. Never approves or answers a request.";
   mark.MouseDown+=(s,e)=>{pressedResult=box.Task==null?null:box.Task.ResultId;};
   mark.KeyDown+=(s,e)=>{pressedResult=box.Task==null?null:box.Task.ResultId;};
   AddButton(local,"HIDE HERE",LocalButton);
   local.AccessibleDescription="Hide or restore an alert on this display only. This never replies or grants permission.";
   SetupCardNavigation(journalDirectory,indexPath);
   WireDisplay();
   ApplyDpi(96);
   timer.Interval=100;timer.Tick+=(s,e)=>{RefreshAt(DateTime.Now);};timer.Start();RefreshBox();
  }
  void AddButton(Button b,string title,Action action){
   b.Text=title;b.FlatAppearance.BorderColor=Color.FromArgb(61,65,70);b.BackColor=Box.caseColor;
   b.ForeColor=Color.FromArgb(196,195,198);b.Click+=(s,e)=>action();Controls.Add(b);
  }
  TaskInfo[] Demo(){DateTime now=DateTime.Now;string[] states={"work","approval","ended","question","error","stale","idle","review","work"};string[] titles={"Build sample app","Update sample file","Check examples","Choose chart format","Run validation","Waiting for signal","No active sessions","Run local checks","小屏高清显示测试"};var state=states[demoIndex%states.Length];if(state=="idle")return new TaskInfo[0];return new[]{new TaskInfo{Id="demo",Title=titles[demoIndex%titles.Length],Source=demoIndex%2==0?"Codex":"Claude",State=state,Reason=state=="approval"?"Permission required":state=="question"?"Choose an output format":state=="error"?"Interrupted":state=="review"?"Approval unconfirmed":state=="ended"?"Review the result":"",Start=now.AddMinutes(-6),Last=state=="stale"?now.AddMinutes(-6):now,Agents=state=="work"?2:0},new TaskInfo{Id="demo2",Title="Check references",Source="Codex",State="work",Start=now.AddMinutes(-2),Last=now,Agents=1},new TaskInfo{Id="demo3",Title="Inspect local results",Source="Claude",State="approval",Start=now.AddMinutes(-4),Last=now,Reason="Review permission"}};}
  internal bool InHistory {get;private set;}
  readonly bool offlinePreview;
  bool showLocal;
  TaskInfo[] examples;
  // The selected card and the last observed alert are separate. A worker
  // may be rebuilt every poll, and one owner can have several receipts.
  internal sealed class CardSelection {
   string selected;
   bool next;
   readonly HashSet<string> observed=new HashSet<string>();
   readonly Model ledger;
   internal CardSelection(){}
   internal CardSelection(Model model){ledger=model;}
   sealed class Wait {
    internal string State;
    internal DateTime Start,Requested,EvidenceUtc;
    internal int Sequence;
   }
   Dictionary<string,Wait> waits=new Dictionary<string,Wait>();
   // The previous frame may have shown a delayed snapshot. Distinguish
   // a newly delivered successor from the hook alias of that observation.
   bool LateSuccessor(Wait prior,TaskInfo t){
    if(prior.Sequence!=0||prior.EvidenceUtc==DateTime.MinValue||t.RequestSequence==0)return false;
    var old=ledger==null?t:ledger.WaitTurn(t,prior.EvidenceUtc);
    if(old==null||old.Start.ToUniversalTime()>prior.EvidenceUtc)return false;
    var end=old.ReturnedThrough(prior.State,prior.EvidenceUtc);
    return end!=DateTime.MinValue&&t.IssuedAfter(end);
   }
   static string Card(TaskInfo t){
    if(t.ResultId!=null)return t.OwnerKey+"|result|"+t.ResultId;
    if(t.Terminal)return t.OwnerKey+"|turn|"+t.Start.Ticks;
    return t.OwnerKey;
   }
   internal void Reset(){selected=null;next=false;}
   internal void Next(){next=true;}
   // Observe the entire batch in existing LIVE order. Refreshes, duplicate
   // sources and the resolution of an approval over an older question are
   // not new requests. Remember exact event IDs across temporary omissions.
   internal int Observe(TaskInfo[] live){
    int arrival=-1;
    var current=new Dictionary<string,Wait>();
    for(int i=0;i<live.Length;i++){
     var t=live[i];
     if(!Model.IsAlert(t))continue;
     bool fresh;
     if(t.Unread)fresh=observed.Add(Card(t));
     else {
      string owner=t.OwnerKey;
      fresh=observed.Add(owner+"|wait|"+Model.Key(t)+"|"+t.State);
      Wait prior;
      if(waits.TryGetValue(owner,out prior)){
       // Desktop snapshots can acquire the hook identity after first
       // sighting. Only a later request or an escalation should interrupt.
       bool same=t.RequestSequence==0||
        (prior.Sequence==0?t.Requested<=prior.Start||t.Requested.ToUniversalTime()<=prior.EvidenceUtc:
         t.Requested==prior.Requested&&t.RequestSequence==prior.Sequence);
       bool successor=t.SharedWaitKey==null&&t.WaitAfterUtc!=DateTime.MinValue;
       if(fresh&&same&&!successor&&!(prior.State=="question"&&t.State=="approval"))
        fresh=LateSuccessor(prior,t);
      }
      current[owner]=new Wait{State=t.State,Start=t.Start,Requested=t.Requested,
       Sequence=t.RequestSequence,EvidenceUtc=t.WaitEvidenceUtc};
     }
     if(fresh&&arrival<0)arrival=i;
    }
    waits=current;
    return arrival;
   }
   internal int Slot(TaskInfo[] cards,int arrival){
    int slot=arrival;
    if(slot<0&&selected!=null){
     slot=Array.FindIndex(cards,t=>Card(t)==selected);
     if(slot>=0&&next)slot=(slot+1)%cards.Length;
    }
    // An expired selection falls back to the first eligible card or idle.
    next=false;
    if(slot<0)slot=0;
    selected=cards.Length==0?null:Card(cards[slot]);
    return slot;
   }
  }
  readonly CardSelection selection;
  void ResetView(bool historyMode){
   CancelCardTap();
   selection.Reset();
   InHistory=historyMode;poll=DateTime.MinValue;
   examples=null;
   if(demo&&historyMode){
    var now=DateTime.Now;
    examples=new[]{
     new TaskInfo{Id="sample1",HasStart=true,Source="Codex",Title="小屏高清显示测试",State="ended",Reason="Review the result",Start=now.AddMinutes(-8).AddSeconds(-12),Last=now.AddMinutes(-2)},
     new TaskInfo{Id="sample2",HasStart=true,Source="Codex",Title="Run local checks",State="review",Reason="Approval unconfirmed",Start=now.AddMinutes(-11),Last=now.AddMinutes(-10)}
    };
   }
   RefreshBox();
  }
  internal void ToggleHistory(){ResetView(!InHistory);}
  internal bool MarkRead(string token){
   var t=box.Task;
   if(inbox==null||demo||t==null||!t.Unread||token!=t.ResultId)return false;
   if(!inbox.Sync(model,DateTime.Now,token)){mark.Text="RETRY READ";failedRead=token;expanded=true;UpdateDisplay(true,model.HiddenCount(),false);return false;}
   mark.Text="MARK READ";ResetView(false);return true;
  }
  internal void LocalAction(){
   if(demo||!showLocal)return;
   if(!InHistory&&Model.CanHide(box.Task,DateTime.Now))model.Hide(box.Task,DateTime.Now);
   else model.Restore();
   ResetView(false);
  }
  internal void CycleTheme(){ChooseTheme(false,(skin+1)%Scenes.Idle.Length);}
  internal void ChooseTheme(bool working,int choice){
   if(choice<0||choice>=(working?Scenes.Work:Scenes.Idle).Length)throw new ArgumentOutOfRangeException();
   if(working)workSkin=choice;
   else {skin=choice;if(skin==Scenes.GardenId)poll=DateTime.MinValue;}
   RefreshBox();
  }
  internal ContextMenuStrip ThemeMenu(){
   var menu=new ContextMenuStrip{ShowCheckMargin=true,ShowImageMargin=false};
   foreach(bool running in new[]{true,false}){
    if(!running)menu.Items.Add(new ToolStripSeparator());
    menu.Items.Add(new ToolStripMenuItem(running?"工作   WORK":"待机   STANDBY"){Enabled=false});
    bool work=running;
    string[] names=work?Scenes.Work:Scenes.Idle;
    for(int i=0;i<names.Length;i++){
     int id=i;
     var item=new ToolStripMenuItem(names[i]){Tag=work?id:id+4,Checked=(work?workSkin:skin)==id};
     item.Click+=(s,e)=>ChooseTheme(work,id);
     menu.Items.Add(item);
    }
   }
   return menu;
  }
  void OpenThemes(){
   ShowOptions(new Point(theme.Left,theme.Top),true);
  }
  internal void Advance(){
   CancelCardTap();
   if(demo&&!InHistory)demoIndex++;else selection.Next();
   RefreshBox();
  }
  internal void RefreshBox(){RefreshAt(DateTime.Now);box.Invalidate();}
  void RefreshSources(DateTime now){
   LoadEvents();
   if(linked!=null)partialCoverage=!linked.Apply(model,now);
   if(inbox!=null){
    var receipts=linked==null?null:linked.Receipts();
    if(inbox.Sync(model,now,null,receipts,linked==null?null:linked.ListedOrigins())&&receipts!=null){
     linked.Saved(receipts.Keys);
     if(linked.ReconcilePublished(model,now,inbox.MetadataHome))linked.Apply(model,now);
    }
   }
   // Refresh even on standby. An untitled session can become eligible
   // without another hook event, and a cleared name must disappear.
   titles.Refresh(model.TitleCandidates(now,InHistory,skin==Scenes.GardenId).Concat(model.CoverageGaps),null,linked);
  }
  internal void RefreshAt(DateTime now){
   bool triggered=linked!=null&&linked.ConsumeEventRefresh();
   bool refresh=triggered||now<poll||(now-poll).TotalSeconds>=1;
   if(refresh){
    poll=now;
    if(!demo)RefreshSources(now);
   }
   // Reuse one eligibility pass for this frame only. Hidden rows still count.
   var active=demo?Demo():model.Active(now).ToArray();
   var current=demo?active:model.VisibleCards(active);
   int arrival=demo?-1:selection.Observe(current);
   if(InHistory&&arrival>=0){InHistory=false;arrival=0;}
   var tasks=InHistory?(demo?examples:model.Recent()):demo?current:model.DisplayQueue(current,now);
   int slot=demo&&!InHistory?0:selection.Slot(tasks,arrival);
   TaskInfo t=tasks.Length==0?null:tasks[slot];
   bool cardChanged=box.Task!=t||box.History!=InHistory||box.Total!=tasks.Length||box.Index!=(t==null?0:slot+1);
   box.Task=t;
   box.History=InHistory;
   box.LiveTitle=demo?null:InHistory?NameFor(t):titles.LiveName(t);
   BeginMetrics(refresh,cardChanged);
   box.CountSessions(InHistory?tasks:active,now);
   box.SetCoverage(demo||InHistory?null:model,now);
   box.Index=t==null?0:slot+1;box.Total=tasks.Length;box.Demo=demo;box.Skin=t==null?skin:workSkin;
   if(!InHistory&&t==null&&skin==Scenes.GardenId)box.Stops=demo?9:model.StopsToday(now);
   box.UpdateCpu(!demo&&!InHistory&&t==null&&skin==Scenes.LavaId);
   if(refresh||cardChanged)box.Invalidate();

   history.Text=InHistory?"BACK":"HISTORY";
   history.ForeColor=InHistory?Color.FromArgb(198,182,255):next.ForeColor;
   int hidden=active.Length-current.Length;
   bool canHide=!demo&&!InHistory&&Model.CanHide(t,now);
   bool canRead=inbox!=null&&t!=null&&t.Unread;
   if(!canRead)mark.Text="MARK READ";
   showLocal=canHide||hidden>0;
   local.Text=canHide?"HIDE HERE":"RESTORE";

   UpdateDisplay(canRead,hidden,arrival>=0);
   RefreshBreaks(current);
   EndMetrics(now);
   if(refresh)RefreshConnections();
  }
  void LoadEvents(){
   hookFacts.Available=Directory.Exists(events);
   if(!hookFacts.Available)return;
   hookFacts.Issue=false;
   try{
    var files=Directory.GetFiles(events,"*.json");
    Array.Sort(files,StringComparer.Ordinal);
    // Hook writers rename a temporary file. If an earlier file arrives late,
    // replay in timestamp order so a prompt or wait isn't skipped after Stop.
    if(files.Any(f=>String.CompareOrdinal(f,newestFile)<0&&!seen.Contains(f))){
     seen.Clear();model.ResetEvents();newestFile="";
    }
    foreach(var f in files){
     if(!seen.Add(f))continue;
     try{
      var entry=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(f));
      // Only this provider has a verified title source. Do not let a
      // different provider reuse a Codex key or trust an event's label.
      if(Model.Get(entry,"source")=="Codex"&&Regex.IsMatch(Model.Get(entry,"id"),@"\A[0-9a-f]{12}\z"))
      {
       model.Apply(entry,Path.GetFileNameWithoutExtension(f));
       hookFacts.Event(Model.Get(entry,"event"),Model.Get(entry,"time"),DateTime.UtcNow);
      }
      newestFile=f;
     }catch{hookFacts.Issue=true;seen.Remove(f);}
    }
   }catch(IOException){hookFacts.Available=false;}catch(UnauthorizedAccessException){hookFacts.Available=false;}
  }
  // Draw each child once at its exact destination size. Never include the
  // OS desktop, native title bar or any session data in a client preview.
  internal Bitmap ClientPreview(){
   if(!offlinePreview||!demo)throw new InvalidOperationException();
   var result=new Bitmap(ClientSize.Width,ClientSize.Height);
   result.SetResolution(layoutDpi,layoutDpi);
   using(var g=Graphics.FromImage(result)){
    box.PaintPanel(g,ClientSize.Width);
   }
   return result;
  }
  public void Render(string dest,int state,int multiple=1,int themeId=0,bool client=false){
   if(!offlinePreview)throw new InvalidOperationException("Offline export requires a noninteractive preview instance.");
   // Export fixed examples only. A negative selection used to access
   // anonymous live events, which must never appear in any output.
   if(multiple<1||multiple>4||themeId<0||themeId>=(state==6?Scenes.Idle:Scenes.Work).Length||state<0||state>9)
    throw new ArgumentOutOfRangeException();
   demoIndex=state;
   skin=themeId;workSkin=themeId;poll=DateTime.MinValue;selection.Reset();
   if(state==9)ResetView(true);else RefreshBox();
   box.LiveTitle=null;
   if(client){
    if(!demo)throw new ArgumentException("Full interface previews require sample data.");
    ApplyDpi(96*multiple);
    using(var image=ClientPreview())image.Save(dest,System.Drawing.Imaging.ImageFormat.Png);
    return;
   }
   int side=304*multiple;
   using(var bmp=new Bitmap(side,side)){
    bmp.SetResolution(96*multiple,96*multiple);
    using(var g=Graphics.FromImage(bmp))box.PaintPanel(g,side);
    bmp.Save(dest,System.Drawing.Imaging.ImageFormat.Png);
   }
  }
 }
 partial class Box:Control{
  public TaskInfo Task;public bool Demo,History;public int TaskCount,WaitCount,Index,Total,Skin;
  readonly Color ink=cream, muted=soft;
  public Box(){DoubleBuffered=true;ResizeRedraw=true;}
  static string Family(string value){
   return value!=null&&Regex.IsMatch(value,@"[\u3000-\u30ff\u3400-\u9fff\uff01-\uff60]")?"Microsoft YaHei UI":"Segoe UI";
  }
  float scale=1;
  int Pixel(float units){return (int)Math.Round(units*scale,MidpointRounding.AwayFromZero);}
  void T(Graphics g,string s,float size,FontStyle style,Color color,float x,float y,float w=280,float h=80){
   // Use physical pixel fonts, never stretch a cached 304px text layer.
   var state=g.Save();
   try{
    g.ResetTransform();
    g.TextRenderingHint=size>=34?TextRenderingHint.AntiAlias:TextRenderingHint.AntiAliasGridFit;
    using(var f=new Font(Family(s),size*scale,style,GraphicsUnit.Pixel))
    using(var b=new SolidBrush(color))
    using(var sf=new StringFormat{Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.LineLimit})
     g.DrawString(s,f,b,new RectangleF(Pixel(x),Pixel(y),Pixel(w),Pixel(h)),sf);
   }finally{g.Restore(state);}
  }
  string liveName;
  public string LiveTitle {
   get{return liveName;}
   set{if(liveName!=value){liveName=value;ForgetLayout();}}
  }
  // Start cuts only at text element boundaries. Also keep emoji joined by
  // ZWJ, modifiers and paired regional indicators together on .NET Framework.
  static bool CanCut(string s,int at){
   if(at==0)return true;
   int next=Char.ConvertToUtf32(s,at);
   if(s[at-1]=='\u200D'||s[at]=='\u200D'||(next>=0x1F3FB&&next<=0x1F3FF))return false;
   if(next>=0x1F1E6&&next<=0x1F1FF){
    int count=0;
    for(int i=at-2;i>=0&&Char.IsSurrogatePair(s,i);i-=2){
     int prev=Char.ConvertToUtf32(s,i);
     if(prev<0x1F1E6||prev>0x1F1FF)break;
     count++;
    }
    if(count%2==1)return false;
   }
   return true;
  }
  public static string FitTitle(Graphics g,Font font,string name,int width){
   if(name.Length<256&&g.MeasureString(name,font).Width<=width)return name;
   var elements=StringInfo.GetTextElementEnumerator(name);
   int end=0;
   while(elements.MoveNext()){
    int i=elements.ElementIndex;
    if(i>256)break;
    if(!CanCut(name,i))continue;
    if(g.MeasureString(name.Substring(0,i)+"…",font).Width>width)break;
    end=i;
   }
   return name.Substring(0,end).TrimEnd()+"…";
  }
  static Color Accent(string s){
   switch(s){
    case "work":return lilac;
    case "approval":return amber;
    case "question":return pink;
    case "result":return finish;
    case "review":return reviewGold;
    case "error":return coral;
    case "stale":return unknown;
    default:return soft;
   }
  }
  protected override void OnPaint(PaintEventArgs e){
   PaintFrame(e);
   PaintRouteNote(e.Graphics);
   RememberCard(e.ClipRectangle);
   if(MetricPaint!=null&&e.ClipRectangle.Contains(ClientRectangle))MetricsPainted();
  }
  internal void PaintPanel(Graphics g,int side){PaintAt(g,side,DateTime.Now);}
  internal void PaintAt(Graphics g,int side,DateTime now){
   if(side<=0)return;
   var state=g.Save();
   try{
    if(Task==null)ForgetLayout();
    scale=side/304f;
    g.PageUnit=GraphicsUnit.Pixel;
    if(!History&&!UsesCard(now)){
     PocketFace.PaintWorld(g,side,PocketData(now),this,now,MotionTime(now));return;
    }
    if(UsesCard(now)){
     Card card=PocketData(now);
     PocketFace.PaintLayer(g,side,card,this);
     PocketFace.PaintPetals(g,side,card,MotionTime(now));
     return;
    }
    g.Clear(caseColor);
    g.SmoothingMode=SmoothingMode.AntiAlias;
    g.ScaleTransform(scale,scale);
    using(var path=Round(0,0,304,304,13))
    using(var pen=new Pen(Color.FromArgb(55,55,56),1)){
     g.DrawPath(pen,path);Fill(g,black,path);
    }
    DrawHistory(g);
    DrawTools(g);
   }finally{g.Restore(state);}
  }
  internal int MissingCount;
  internal string LastWorkLabel="";
  internal void SetCoverage(Model model,DateTime now){
   MissingCount=0;LastWorkLabel="";
   if(History||Demo||model==null)return;
   DateTime first=DateTime.MaxValue;
   foreach(var t in model.LastConfirmed(now)){
    MissingCount++;
    if(t.Last<first)first=t.Last;
   }
   if(MissingCount==0)return;
   // If several sources went silent separately, use the earliest observation.
   string when=first.ToString(first.Date==now.Date?"HH:mm":"MM-dd HH:mm",CultureInfo.InvariantCulture);
   LastWorkLabel="上次确认 "+MissingCount+" 个进行中 · "+when;
  }
  int otherAlerts;
  internal int AlertCount {get{return WaitCount+otherAlerts;}}
  internal string WorkingLabel {get{return TaskCount==0?"":TaskCount+" working";}}
  internal string AlertLabel {get{return AlertCount==0?"":AlertCount+(AlertCount==1?" alert":" alerts");}}
  internal string AgentLabel {get{return Subagents==0?"":Subagents+(Subagents==1?" subagent":" subagents");}}
  // A session may have multiple unresolved turns
  // and also a new active turn. Count it at most once in each category.
  internal void CountSessions(IEnumerable<TaskInfo> cards,DateTime now){
   TaskCount=WaitCount=otherAlerts=Subagents=0;
   if(History)return;
   var working=new HashSet<string>();
   var waiting=new HashSet<string>();
   var alerts=new HashSet<string>();
   foreach(var row in cards){
    if(MetricRows!=null)try{MetricRows.Count(row,now);}catch(Exception){MetricRows.Overflow=true;}
    string session=row.OwnerKey;
    if(Model.IsWorking(row,now)&&working.Add(session))Subagents+=row.Agents;
    // Local visibility is independent of a confirmed wait or published result.
    if(Model.IsAlert(row)){
     alerts.Add(session);
     if(Model.Waiting(row.State))waiting.Add(session);
    }
   }
   TaskCount=working.Count;WaitCount=waiting.Count;
   otherAlerts=alerts.Count-WaitCount;
  }
  static TimeSpan? TurnSpan(TaskInfo task,DateTime until,bool preview){
   if(task==null||task.MissingEnd||task.ResultId!=null)return null;
   DateTime? begin=preview?(DateTime?)task.Start:task.TurnStart;
   if(!begin.HasValue||begin.Value==DateTime.MinValue)return null;
   var span=until.ToUniversalTime()-begin.Value.ToUniversalTime();
   return span.Ticks<0?null:(TimeSpan?)span;
  }
  internal static string ElapsedLabel(TaskInfo task,DateTime now,bool preview=false){
   var span=TurnSpan(task,task.Terminal?task.Last:now,preview);
   if(!span.HasValue)return "Unknown";
   return MinuteLabel(span.Value);
  }
  static string MinuteLabel(TimeSpan span){
   long minutes=span.Ticks/TimeSpan.TicksPerMinute;
   return minutes==0?"<1m":minutes.ToString(CultureInfo.InvariantCulture)+"m";
  }
  internal static bool Estimated(string text){return text.StartsWith("Est. ",StringComparison.Ordinal);}
  internal static string LiveElapsed(TaskInfo task,DateTime now,bool preview=false){
   var label=ElapsedLabel(task,now,preview);
   if(label!="Unknown"||preview||task.ResultId!=null||task.MissingEnd||task.TurnStart.HasValue||
     task.State!="work"||!task.FirstWorkingUtc.HasValue)return label;
   DateTime utc=now.ToUniversalTime(),observed=task.FirstWorkingUtc.Value,last=task.Last.ToUniversalTime();
   if(utc<last||last<observed||utc-last>=TimeSpan.FromSeconds(5))return label;
   return "Est. "+MinuteLabel(utc-observed);
  }
  internal static string Duration(TaskInfo task){
   var actual=TurnSpan(task,task.Last,false);
   if(!actual.HasValue)return "Unknown";
   var span=actual.Value;
   if(span.TotalSeconds<1)return "<1s";
   if(span.TotalHours>=1)return ((int)span.TotalHours)+"h "+span.Minutes+"m";
   return span.TotalMinutes>=1?span.Minutes+"m "+span.Seconds+"s":span.Seconds+"s";
  }
  void DrawHistory(Graphics g){
   Color accent=Task==null?muted:Accent(Task.ResultId!=null?"result":Task.State);
   T(g,Demo?"PREVIEW  ·  HISTORY":"HISTORY",14,FontStyle.Bold,muted,14,12,213,24);
   if(Total>0)T(g,Index+" of "+Total,14,FontStyle.Regular,muted,221,12,78,24);
   if(Task==null){
    T(g,"No past turns",28,FontStyle.Bold,ink,13,90,278,52);
    T(g,"BACK returns to LIVE",15,FontStyle.Regular,muted,14,151,278,32);
    return;
   }
   T(g,Task.Source,14,FontStyle.Regular,muted,14,46,278,22);
   DrawTitle(g,20,13,69,34);
   using(var pen=new Pen(Color.FromArgb(54,60,63),1))g.DrawLine(pen,16,110,288,110);
   T(g,Task.ResultId!=null?"all set.":Task.State=="ended"?"turn ended.":Task.State=="review"?"review this.":"check in.",34,FontStyle.Bold,accent,12,118,278,52);
   T(g,Task.Reason,15,FontStyle.Regular,ink,14,171,276,38);
   string stamp=Task.Last.ToString("yyyy-MM-dd  HH:mm:ss",CultureInfo.InvariantCulture);
   T(g,(Task.ResultId!=null?"Observed  ":Task.MissingEnd?"Last signal  ":"Ended  ")+stamp,14,FontStyle.Regular,muted,14,215,278,26);
   if(Task.ResultId==null)T(g,"Duration  "+Duration(Task),14,FontStyle.Regular,muted,14,240,278,25);
   T(g,"Past turn  ·  NEXT to browse",13,FontStyle.Regular,accent,14,274,278,23);
  }
 }
 static class Program{
  [STAThread] static void Main(string[] args){
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   if(args.Length>=2&&(args[0]=="--themes"||args[0]=="--theme-frames")){
    try{ThemePreview.Export(args[1],args[0]=="--theme-frames");}
    catch(Exception){Environment.ExitCode=1;}
    return;
   }
   if(args.Length>1&&(args[0]=="--render"||args[0]=="--render-ui")){
    try{
     using(var w=new MainWindow(false)){
      w.CreateControl();
      w.Render(args[1],args.Length>2?int.Parse(args[2]):0,args.Length>3?int.Parse(args[3]):1,
       args.Length>4?int.Parse(args[4]):0,args[0]=="--render-ui");
     }
    }catch(Exception){Environment.ExitCode=1;}
    return;
   }
   if(args.Length>0&&args[0]=="--selftest"){var m=new Model();var now=DateTime.Now;foreach(var e in new[]{"UserPromptSubmit","PreToolUse","PermissionRequest","PostToolUse","Stop","SessionEnd"}){m.Apply(new Dictionary<string,object>{{"id","test"},{"event",e},{"time",now.ToString("o")},{"title","Sample"},{"source","Codex"},{"reason","Shell request"}});}Environment.Exit(m.Tasks["test"].State=="ended"&&m.Tasks["test"].Agents==0?0:1);return;}
   Application.Run(new MainWindow(true,AppDomain.CurrentDomain.BaseDirectory,true));
  }
 }
}



