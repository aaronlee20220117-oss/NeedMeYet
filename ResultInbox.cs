using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Globalization;

namespace AgentGlance {
 static partial class DesktopMetadata {
  static string Token(SHA256 sha,string pair){
   return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(pair))).Replace("-","");
  }
  static long Born(string id){
   Guid guid;
   return id.Length==36&&id[14]=='7'&&Guid.TryParseExact(id,"D",out guid)?
    Convert.ToInt64(guid.ToString("N").Substring(0,12),16):-1;
  }
  static bool Eligible(SHA256 sha,string pair,long cutoff,long now,HashSet<string> pending){
   if(pair.Length!=72)return false;
   Guid thread;
   if(!Guid.TryParseExact(pair.Substring(0,36),"D",out thread)||thread==Guid.Empty)return false;
   long born=Born(pair.Substring(36));
   return born>0&&born<=now&&(born>cutoff||pending.Contains(Token(sha,pair)));
  }
  static bool HasColumn(IntPtr db,string table,string column){
   using(var s=new Statement(db,"SELECT 1 FROM pragma_table_info('"+table+"') WHERE name=?1")){
    s.Bind(column);return s.Next();
   }
  }
  static bool FinalMarker(IntPtr db,string pair){
   using(var exact=new Statement(db,"SELECT turn_id,CASE WHEN typeof(final_agent_ordinal)='integer' AND final_agent_ordinal>=0 THEN 'yes' ELSE 'no' END "+
     "FROM main.turns WHERE rollout=substr(?1,1,36) COLLATE BINARY AND turn_id=substr(?1,37,36) COLLATE BINARY LIMIT 2")){
    exact.Bind(pair);
    return exact.Next()&&exact.Value(36)==pair.Substring(36)&&exact.Value(3,1)=="yes"&&!exact.Next();
   }
  }
  // Call only after FinalMarker succeeds. A tie or open turn rejects the endpoint.
  static bool UniqueLatest(IntPtr db,string pair){
   using(var top=new Statement(db,"SELECT turn_id FROM main.turns WHERE rollout=substr(?1,1,36) COLLATE BINARY "+
    "AND typeof(position)='integer' AND position>=0 AND position=(SELECT max(position) FROM main.turns WHERE rollout=substr(?1,1,36) COLLATE BINARY) "+
    "AND NOT EXISTS(SELECT 1 FROM main.turns WHERE rollout=substr(?1,1,36) COLLATE BINARY AND position<0) LIMIT 2")){
    top.Bind(pair);
    return top.Next()&&top.Value(36)==pair.Substring(36)&&!top.Next();
   }
  }
  // A native Desktop completion is a publication endpoint only with an
  // independent final marker on the same full thread and turn identifiers.
  // Use precisely the token of the normal published-turn receipt.
  internal static Dictionary<string,string> NativeNotices(string home,IEnumerable<string> pairs,HashSet<string> newest=null){
   var verified=new Dictionary<string,string>();
   using(var sha=SHA256.Create()){
    bool ok=Snapshot(Path.Combine(home,"turn_metadata_1.sqlite"),"turns",db=>{
     bool ordered=newest!=null&&HasColumn(db,"turns","position");
     foreach(string pair in pairs)if(pair.Length==72&&FinalMarker(db,pair)){
      verified[pair]=Token(sha,pair);
      // A delayed receipt for a prior turn cannot end a newer worker.
      if(ordered&&UniqueLatest(db,pair))newest.Add(pair);
     }
    });
    if(!ok)verified.Clear();
   }
   return verified;
  }
  // Dot-created native turns sometimes have neither a read-receipt row
  // nor a notification. Bind an unfinished, unique turn while it is
  // actually working. A final row encountered for the first time is never
  // enough, including at startup. Never persist an unconfirmed binding.
  internal sealed class OpenTurn {
   internal string Pair;
   internal DateTime Start,Observed;
  }
  internal static Dictionary<string,string> ObservedStops(string home,Model model,
    HashSet<string> listed,DateTime now,Dictionary<string,OpenTurn> tracking){
   var result=new Dictionary<string,string>();
   if(listed==null||listed.Count==0){tracking.Clear();return result;}
   var utc=now.ToUniversalTime();
   var candidates=new Dictionary<string,string>();
   using(var sha=SHA256.Create()){
    foreach(string id in listed.Where(CanonicalId)){
     string key=SessionTitles.Key(sha,id);
     TaskInfo t;
     if(!model.Tasks.TryGetValue(key,out t)||t.Source!="Codex"||!t.HasStart||
        t.StartInvalidated||t.MissingEnd||t.ToolFailed||t.Start.ToUniversalTime()>utc)continue;
     OpenTurn open;
     if(tracking.TryGetValue(key,out open)&&(open.Start!=t.Start||open.Pair.Substring(0,36)!=id))
      tracking.Remove(key);
     if(t.Terminal){
      if(t.State!="ended"||!t.SawStop||!tracking.TryGetValue(key,out open)||
         t.Last.ToUniversalTime()<open.Observed||t.Last.ToUniversalTime()>utc||
         utc-t.Last.ToUniversalTime()>TimeSpan.FromMinutes(2))continue;
     }else if(!tracking.ContainsKey(key)&&!model.LinkedWork.Any(x=>x.Id==key&&x.Source=="Codex"&&Model.IsWorking(x,now)))continue;
     candidates[key]=candidates.ContainsKey(key)?null:id;
    }
    foreach(string key in tracking.Keys.ToArray())
     if(!candidates.ContainsKey(key)||candidates[key]==null)tracking.Remove(key);
    var check=candidates.Where(p=>p.Value!=null&&(!tracking.ContainsKey(p.Key)||model.Tasks[p.Key].Terminal)).ToArray();
    if(check.Length==0)return result;
    var absent=new HashSet<string>();
    if(!Snapshot(Path.Combine(home,"state_5.sqlite"),"thread_read_receipts",db=>{
     foreach(var owner in check)using(var q=new Statement(db,
      "SELECT 1 FROM main.thread_read_receipts WHERE thread_id=?1 COLLATE BINARY LIMIT 1")){
      q.Bind(owner.Value);if(!q.Next())absent.Add(owner.Value);
     }
    }))return result;
    if(absent.Count==0)return result;
    var captured=new Dictionary<string,OpenTurn>();
    if(!Snapshot(Path.Combine(home,"turn_metadata_1.sqlite"),"turns",db=>{
     foreach(var owner in check){
      if(!absent.Contains(owner.Value))continue;
      TaskInfo t=model.Tasks[owner.Key];OpenTurn open;
      if(!tracking.TryGetValue(owner.Key,out open)){
       using(var q=new Statement(db,"SELECT turn_id,CASE WHEN position=-1 AND final_agent_ordinal IS NULL THEN 'yes' ELSE 'no' END "+
        "FROM main.turns WHERE rollout=?1 COLLATE BINARY AND position<0 LIMIT 2")){
        q.Bind(owner.Value);
        if(!q.Next()||q.Value(3,1)!="yes")continue;
        string turn=q.Value(36);
        if(!CanonicalId(turn)||q.Next())continue;
        long born=Born(turn),prompt=(t.Start.ToUniversalTime().Ticks-621355968000000000L)/10000;
        // A UUID clock is only a rejection guard. It never identifies a turn.
        if(born<=0||born>prompt||prompt-born>5000)continue;
        captured[owner.Key]=new OpenTurn{Pair=owner.Value+turn,Start=t.Start,Observed=utc};
       }
      }else if(FinalMarker(db,open.Pair)&&UniqueLatest(db,open.Pair)){
       result[Token(sha,open.Pair)]=owner.Key;
      }
     }
    })){result.Clear();return result;}
    foreach(var item in captured)tracking[item.Key]=item.Value;
   }
   return result;
  }
  static bool CanonicalId(string value){
   Guid id;
   return Guid.TryParseExact(value,"D",out id)&&id!=Guid.Empty&&id.ToString("D")==value;
  }
  sealed class ReadBoundary {
   internal string Owner,Last,First,Revision,ReadyFirst;
   internal readonly HashSet<string> Tokens=new HashSet<string>();
  }
  // Missing columns, absent rows, bad IDs and an explicit SQL NULL are
  // distinct. Only NULL in a valid row means read through last publication.
  static Dictionary<string,ReadBoundary> Boundaries(string home,HashSet<string> wanted){
   var rows=new Dictionary<string,ReadBoundary>();
   var seen=new HashSet<string>();
   using(var sha=SHA256.Create()){
    if(!Snapshot(Path.Combine(home,"state_5.sqlite"),"thread_read_receipts",db=>{
     using(var q=new Statement(db,"SELECT thread_id,last_published_turn,revision,"+
      "first_unread_turn,CASE WHEN first_unread_turn IS NULL THEN 'yes' ELSE 'no' END FROM main.thread_read_receipts r "+
      "WHERE EXISTS(SELECT 1 FROM main.threads t WHERE t.id=r.thread_id COLLATE BINARY AND t.archived=0 "+
      "AND typeof(t.name)='text' AND length(trim(t.name)) BETWEEN 1 AND 4096)")){
      while(q.Next()){
       string id=q.Value(36);
       if(!CanonicalId(id))continue;
       string key=SessionTitles.Key(sha,id);
       if(!wanted.Contains(key))continue;
       if(!seen.Add(key)){rows.Remove(key);continue;}
       string last=q.Value(36,1),rev=q.Value(256,2),first=q.Value(36,3);
       if(!CanonicalId(last)||String.IsNullOrWhiteSpace(rev)||rev.IndexOf('\0')>=0||(q.Value(3,4)!="yes"&&!CanonicalId(first)))continue;
       rows[key]=new ReadBoundary{Owner=id,Last=last,Revision=rev,First=first};
      }
     }
    }))rows.Clear();
   }
   return rows;
  }
  // A thread read boundary covers only already journaled turns with an
  // exact SHA-256 token, unambiguous order and a real final marker.
  // Never synthesize receipts from earlier entries in the turns table.
  internal static HashSet<string> ReadReceipts(string home,IEnumerable<TaskInfo> records,
    Dictionary<string,string> lagging=null,Dictionary<string,string> ready=null){
   var confirmed=new HashSet<string>();
   var wanted=records.Where(r=>r.Unread).GroupBy(r=>r.Id)
    .ToDictionary(g=>g.Key,g=>new HashSet<string>(g.Select(r=>r.ResultId)));
   // The first unread publication can already be complete while the final
   // marker for a different, later publication is still being committed.
   // Both pointers must have independently passed the install cutoff.
   if(lagging!=null&&ready!=null&&lagging.Count!=0)using(var h=SHA256.Create()){
    foreach(var endpoint in lagging.Keys){
     string key=SessionTitles.Key(h,endpoint.Substring(0,36));
     if(!wanted.ContainsKey(key))wanted.Add(key,new HashSet<string>());
    }
   }
   if(wanted.Count==0)return confirmed;
   var bounds=Boundaries(home,new HashSet<string>(wanted.Keys));
   if(bounds.Count==0)return confirmed;
   using(var sha=SHA256.Create()){
    if(!Snapshot(Path.Combine(home,"turn_metadata_1.sqlite"),"turns",db=>{
     foreach(var item in bounds){
      var b=item.Value;
      // Inspect only final turn IDs and positions for matching owners.
      // Interrupted or ambiguous rows are not evidence of a read.
      const string sql="SELECT turn_id,CAST(position AS TEXT),"+
       "CASE WHEN typeof(position)<>'integer' OR position<0 THEN 'no' "+
       "WHEN typeof(final_agent_ordinal)='integer' AND final_agent_ordinal>=0 THEN 'ok' "+
       "WHEN final_agent_ordinal IS NULL THEN 'lag' ELSE 'no' END "+
       "FROM main.turns WHERE rollout=?1 COLLATE BINARY";
      var positions=new Dictionary<string,long>();
      var unfinished=new HashSet<string>();
      var seen=new HashSet<long>();var duplicates=new HashSet<long>();
      using(var q=new Statement(db,sql)){
       q.Bind(b.Owner);
       while(q.Next()){
        string id=q.Value(36);long pos;
        if(!CanonicalId(id))continue;
        string status=q.Value(3,2);
        if(status=="lag")unfinished.Add(id);
        if(positions.ContainsKey(id)||(status!="ok"&&status!="lag")||!Int64.TryParse(q.Value(20,1),NumberStyles.None,CultureInfo.InvariantCulture,out pos)){
         positions[id]=-1;continue;
        }
        positions[id]=pos;
        if(!seen.Add(pos))duplicates.Add(pos);
       }
      }
      long last,first=Int64.MaxValue;
      if(!positions.TryGetValue(b.Last,out last)||last<0||duplicates.Contains(last))continue;
      if(b.First!=null&&(!positions.TryGetValue(b.First,out first)||first<0||first>last||
         duplicates.Contains(first)||unfinished.Contains(b.First)))continue;
      if(unfinished.Contains(b.Last)){
       // Never read through an unfinished last turn. Use only the earlier
       // explicit, finalized FIRST unread boundary, verified in both stores.
       string pair;
       if(lagging==null||ready==null||b.First==null||first>=last||
          !lagging.TryGetValue(b.Owner+b.Last,out pair)||pair!=b.Owner+b.First)continue;
       b.ReadyFirst=Token(sha,pair);
      }
      foreach(var row in positions){
       if(unfinished.Contains(row.Key)||row.Value<0||row.Value>last||row.Value>=first||duplicates.Contains(row.Value))continue;
       string token=Token(sha,b.Owner+row.Key);
       if(wanted[item.Key].Contains(token))b.Tokens.Add(token);
      }
     }
    }))return confirmed;
   }
   if(!bounds.Values.Any(b=>b.Tokens.Count!=0||b.ReadyFirst!=null))return confirmed;
   // Revisions are opaque tokens. Never compare them by timestamp or order.
   // State and turn metadata live in separate databases. Recheck the
   // exact revision before committing, never carry a stale sample forward.
   var again=Boundaries(home,new HashSet<string>(bounds.Keys));
   foreach(var item in bounds){
    ReadBoundary a;var b=item.Value;
    if(again.TryGetValue(item.Key,out a)&&a.Owner==b.Owner&&a.Revision==b.Revision&&a.Last==b.Last&&a.First==b.First)
    {
     if(b.ReadyFirst!=null)ready[b.ReadyFirst]=item.Key;
     confirmed.UnionWith(b.Tokens);
    }
   }
   return confirmed;
  }
  // An endpoint is required. Never infer that all earlier final turns were published.
  internal static Dictionary<string,string> Published(string home,long cutoff,long now,
    HashSet<string> pending,HashSet<string> activeAtInstall,Dictionary<string,string> lagging=null){
   var pairs=new List<string>();
   var firsts=new Dictionary<string,string>();
   var observe=new List<string>();
   var alreadyPublished=new HashSet<string>();
   var found=new Dictionary<string,string>();
   using(var sha=SHA256.Create()){
    if(!Snapshot(Path.Combine(home,"state_5.sqlite"),"thread_read_receipts",db=>{
     bool first=HasColumn(db,"thread_read_receipts","first_unread_turn");
     string field=first?"||CASE WHEN length(first_unread_turn)=36 THEN first_unread_turn ELSE '' END":"";
     using(var s=new Statement(db,"SELECT thread_id||last_published_turn"+field+" FROM main.thread_read_receipts WHERE length(thread_id)=36 AND length(last_published_turn)=36")){
      while(s.Next()){
       string row=s.Value(108);
       if(row==null||(row.Length!=72&&row.Length!=108))continue;
       string last=row.Substring(0,72);
       if(activeAtInstall!=null){
        alreadyPublished.Add(Token(sha,last));
        if(row.Length==108)alreadyPublished.Add(Token(sha,row.Substring(0,36)+row.Substring(72)));
       }
       if(!Eligible(sha,last,cutoff,now,pending))continue;
       pairs.Add(last);
       if(row.Length!=108)continue;
       string earlier=row.Substring(0,36)+row.Substring(72);
       if(earlier!=last&&Eligible(sha,earlier,cutoff,now,pending))firsts[last]=earlier;
      }
     }
     if(activeAtInstall!=null&&activeAtInstall.Count>0){
      using(var s=new Statement(db,"SELECT id FROM main.threads")){
       while(s.Next()){
        string id=s.Value(36);Guid parsed;
        if(id!=null&&Guid.TryParseExact(id,"D",out parsed)&&activeAtInstall.Contains(SessionTitles.Key(sha,id)))observe.Add(id);
       }
      }
     }
    }))return null;
    if(!Snapshot(Path.Combine(home,"turn_metadata_1.sqlite"),"turns",db=>{
     bool ordered=(firsts.Count>0||observe.Count>0)&&HasColumn(db,"turns","position");
     // Only a currently active session and its latest unfinished exact turn
     // can cross the first-scan cutoff. Retain only its opaque token in RAM.
     if(ordered)foreach(string thread in observe){
      using(var s=new Statement(db,"SELECT turn_id FROM main.turns WHERE rollout=?1 COLLATE BINARY AND final_agent_ordinal IS NULL AND typeof(position)='integer' AND position=(SELECT max(position) FROM main.turns WHERE rollout=?1 COLLATE BINARY) LIMIT 2")){
       s.Bind(thread);
       if(!s.Next())continue;
       string id=s.Value(36);
       if(id==null||s.Next()||Born(id)<=0||Born(id)>cutoff)continue;
       string key=Token(sha,thread+id);
       if(!alreadyPublished.Contains(key))pending.Add(key);
      }
     }
     foreach(string pair in pairs){
      string thread=pair.Substring(0,36),turn=pair.Substring(36);
      if(!FinalMarker(db,pair)){
       string first;
       if(lagging!=null&&ordered&&firsts.TryGetValue(pair,out first))lagging[pair]=first;
       continue;
      }
      string key=SessionTitles.Key(sha,thread),earlier;
      found[Token(sha,pair)]=key;
      if(!ordered||!firsts.TryGetValue(pair,out earlier))continue;
      using(var e=new Statement(db,"SELECT a.turn_id FROM main.turns a JOIN main.turns b ON a.rollout=b.rollout COLLATE BINARY "+
       "WHERE a.rollout=substr(?1,1,36) COLLATE BINARY AND a.turn_id=substr(?1,37,36) COLLATE BINARY AND b.turn_id=substr(?1,73,36) COLLATE BINARY "+
       "AND typeof(a.position)='integer' AND typeof(b.position)='integer' AND a.position<b.position AND typeof(a.final_agent_ordinal)='integer' AND a.final_agent_ordinal>=0 LIMIT 2")){
       e.Bind(earlier+turn);
       if(e.Next()&&e.Value(36)==earlier.Substring(36)&&!e.Next())found[Token(sha,earlier)]=key;
      }
     }
    }))return null;
   }
   return found;
  }
 }

 // The journal contains only a baseline, opaque receipt IDs, session keys,
 // observation times and read flags. No private names or conversation data.
 sealed class ResultInbox {
  readonly string home,file;
  internal string MetadataHome {get{return home;}}
  HashSet<string> pending=new HashSet<string>();
  internal ResultInbox(string index,string journalDirectory){
   home=Path.GetDirectoryName(index);
   file=Path.Combine(journalDirectory,"results-v1.tsv");
  }
  static long UnixMs(DateTime at){return (at.ToUniversalTime().Ticks-621355968000000000L)/10000;}
  static TaskInfo Card(string id,string token,long ticks,bool read){
   var at=new DateTime(ticks,DateTimeKind.Utc).ToLocalTime();
   return new TaskInfo{Id=id,ResultId=token,Read=read,Source="Codex",
    Start=at,Last=at,State="ended",Reason=read?"Result · READ":"Result · UNREAD"};
  }
  static bool AddNew(Dictionary<string,TaskInfo> records,Dictionary<string,string> incoming,long ticks){
   if(incoming==null||incoming.Count==0)return false;
   int before=records.Count;
   foreach(var pair in incoming)if(!records.ContainsKey(pair.Key))
    records.Add(pair.Key,Card(pair.Value,pair.Key,ticks,false));
   return records.Count!=before;
  }
  readonly Dictionary<string,DesktopMetadata.OpenTurn> openNative=new Dictionary<string,DesktopMetadata.OpenTurn>();
  internal bool Sync(Model model,DateTime now,string mark=null,Dictionary<string,string> linked=null,HashSet<string> listed=null){
   try{
    // Poll without creating lock files. Serialize only durable changes.
    string[] prior=null;
    var records=new Dictionary<string,TaskInfo>();
    bool first=!File.Exists(file);
    long cutoff=UnixMs(now);
    if(!first){
     string[] lines=prior=File.ReadAllLines(file);
     if(lines.Length==0||!Int64.TryParse(lines[0],NumberStyles.None,CultureInfo.InvariantCulture,out cutoff)||cutoff<=0)return false;
     foreach(string line in lines.Skip(1)){
      string[] f=line.Split('\t');long ticks;
      if(f.Length!=4||!Regex.IsMatch(f[0],@"\A[0-9a-f]{12}\z")||!Regex.IsMatch(f[1],@"\A[A-F0-9]{64}\z")||
         !Int64.TryParse(f[2],NumberStyles.None,CultureInfo.InvariantCulture,out ticks)||(f[3]!="0"&&f[3]!="1"))return false;
      records.Add(f[1],Card(f[0],f[1],ticks,f[3]=="1"));
     }
    }
    string[] accepted=null;
    bool dirty=first;
    var baseline=first?new HashSet<string>():pending;
    if(mark!=null){
     if(!records.ContainsKey(mark))return false;
     var t=records[mark];records[mark]=Card(t.Id,mark,t.Last.ToUniversalTime().Ticks,true);dirty=true;
    }else{
     var active=first?new HashSet<string>(model.Tasks.Values.Where(t=>t.Source=="Codex"&&
      (Model.Status(t,now)=="work"||Model.Waiting(t.State))).Select(t=>t.Id)):null;
     var lagging=new Dictionary<string,string>();
     var confirmed=DesktopMetadata.Published(home,cutoff,UnixMs(now),baseline,active,lagging);
     if(confirmed==null)lagging.Clear();
     var stopped=DesktopMetadata.ObservedStops(home,model,listed,now,openNative);
     if(stopped.Count>0){
      accepted=stopped.Values.ToArray();
      if(confirmed==null)confirmed=new Dictionary<string,string>();
      foreach(var returned in stopped)confirmed[returned.Key]=returned.Value;
     }
     if(confirmed==null&&first&&(linked==null||linked.Count==0))return false;
     if(linked!=null&&linked.Count>0){
      if(confirmed==null)confirmed=new Dictionary<string,string>();
      foreach(var receipt in linked)confirmed[receipt.Key]=receipt.Value;
     }
     // New publications must be visible to receipt matching in this same scan.
     long ticks=now.ToUniversalTime().Ticks;
     dirty|=AddNew(records,confirmed,ticks);
     var ready=new Dictionary<string,string>();
     var read=DesktopMetadata.ReadReceipts(home,records.Values,lagging,ready);
     dirty|=AddNew(records,ready,ticks);
     foreach(string token in read){
      var t=records[token];records[token]=Card(t.Id,token,t.Last.ToUniversalTime().Ticks,true);dirty=true;
     }
    }
    if(dirty)using(var gate=new FileStream(file+".lock",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose)){
     // Another viewer may have read this result since the scan. Retry on
     // the next poll rather than overwriting a newer acknowledgement.
     if(!first&&!File.ReadAllLines(file).SequenceEqual(prior))return false;
     string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
     try{
      using(var writer=new StreamWriter(temp,false,new UTF8Encoding(false))){
       writer.WriteLine(cutoff.ToString(CultureInfo.InvariantCulture));
       foreach(var t in records.Values)writer.WriteLine(t.Id+"\t"+t.ResultId+"\t"+t.Last.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture)+"\t"+(t.Read?"1":"0"));
      }
      if(first)File.Move(temp,file);else File.Replace(temp,file,null);
     }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    if(accepted!=null)foreach(string owner in accepted)openNative.Remove(owner);
    if(first)pending=baseline;
    model.Results=records.Values.ToArray();
    return true;
   }catch(Exception){return false;}
  }
 }
}
