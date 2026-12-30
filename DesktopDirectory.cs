using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace AgentGlance {
 // Immutable projection of an account-scoped, nonarchived Codex listing.
 // The host may publish a new complete catalog at any time. No status in
 // a persisted snapshot is allowed to keep a working label alive.
 sealed class DesktopEntry {
  internal string Id,Key,Name,State;
  internal bool Local,Blocked,ListedOrigin,MixedHost;
  internal static DesktopEntry Make(string id,string name,bool local,string state){
   Guid guid;
   if(!Guid.TryParseExact(id,"D",out guid)||guid==Guid.Empty||id!=guid.ToString("D"))throw new InvalidDataException();
   using(var sha=SHA256.Create()){
    string key=SessionTitles.Key(sha,id);
    name=SessionTitles.Clean(name);
    if(String.Equals(name,key,StringComparison.OrdinalIgnoreCase)||String.Equals(name,key.Substring(0,6),StringComparison.OrdinalIgnoreCase))name=null;
    return new DesktopEntry{Id=id,Name=name,Key=key,Local=local,State=state,Blocked=name==null||state=="excluded"};
   }
  }
 }
 sealed class DesktopCatalog {
  internal readonly Dictionary<string,DesktopEntry> Items=new Dictionary<string,DesktopEntry>();
  internal DateTime Stamp=DateTime.MinValue;
  internal bool Full;
  internal static DesktopCatalog Parse(string data,DateTime utc){
   var lines=data.TrimEnd('\n','\r').Split('\n');
   long stamp;
   if(lines.Length>50001||!lines[0].StartsWith("AG1|",StringComparison.Ordinal)||
      !Int64.TryParse(lines[0].Substring(4).TrimEnd('\r'),out stamp)||stamp<=0||stamp>utc.Ticks)
    throw new InvalidDataException();
   var result=new DesktopCatalog{Full=true,Stamp=new DateTime(stamp,DateTimeKind.Utc)};
   foreach(string line in lines.Skip(1)){
    string[] f=line.TrimEnd('\r').Split('\t');
    if(f.Length!=4||(f[0]!="local"&&f[0]!="durable")||f[3].Length>24576||
      !new[]{"work","approval","question","idle","unknown","excluded"}.Contains(f[2]))throw new InvalidDataException();
    string title=new UTF8Encoding(false,true).GetString(Convert.FromBase64String(f[3]));
    var item=DesktopEntry.Make(f[1],title,f[0]=="local",f[2]);
    DesktopEntry prev;
    if(result.Items.TryGetValue(item.Id,out prev)){
     // One conversation may be exposed by both hosts. Resolve only
     // compatible states. Conflicting active and idle records fail closed.
     item.MixedHost=prev.MixedHost||item.Local!=prev.Local;
     item.Local|=prev.Local;
     if(prev.Blocked||prev.Name!=item.Name)item.Blocked=true;
     if(item.State=="unknown")item.State=prev.State;
     else if(prev.State!="unknown"&&prev.State!=item.State)item.Blocked=true;
    }
    result.Items[item.Id]=item;
   }
   return result;
  }
  internal static DesktopCatalog Load(string directory,DateTime utc){
   var path=Path.Combine(directory,"desktop-threads.bin");
   if(File.Exists(path)){
    if(!DesktopMetadata.LocalFile(path)||new FileInfo(path).Length>8388608)throw new InvalidDataException();
    return Parse(new UTF8Encoding(false,true).GetString(ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser)),utc);
   }
   var result=new DesktopCatalog();
   var old=DesktopConversation.Legacy(directory);
   if(old!=null)result.Items[old.Id]=DesktopEntry.Make(old.Id,old.Name,false,"unknown");
   return result;
  }
 }
 static partial class DesktopMetadata {
  internal const string HostedOrigin="cloud_threads.create";
  // Use the current account's known local IDs as anchors. Compare owner
  // columns in SQLite only. Never export those columns or read previews.
  internal static List<DesktopEntry> Discover(string home,DesktopCatalog catalog){
   var list=new List<DesktopEntry>();
   var anchors=catalog.Items.Values.Where(x=>x.Local).Select(x=>x.Id).ToArray();
   if(catalog.Full&&anchors.Length==0)return null;
   bool ok=Snapshot(Path.Combine(home,"state_5.sqlite"),"threads",db=>{
    string owner="";
    if(anchors.Length>0){
     // GUIDs were canonicalized and validated before constructing this set.
     string ids=String.Join(",",anchors.Take(32).Select(s=>"'"+s+"'"));
     owner=" AND EXISTS(SELECT 1 FROM main.threads AS a WHERE a.id IN ("+ids+") AND "+
      "a.creator_user_id=t.creator_user_id AND a.creator_account_id=t.creator_account_id)";
    }else{
     using(var check=new Statement(db,"SELECT 1 FROM main.threads GROUP BY creator_user_id,creator_account_id LIMIT 2"))
      if(!check.Next()||check.Next())throw new InvalidDataException();
    }
    // The Desktop can create top-level Codex work on the user's behalf.
    // Admit only this exact origin and a full, unambiguous local listing.
    // The listing grants identity, never permanent activity. A native rename
    // remains authoritative. Never infer a relationship from the title.
    string sql="SELECT t.id,CASE WHEN t.archived=0 AND t.archived_at IS NULL "+
      "AND t.source COLLATE BINARY IN ('vscode','cli','appServer','app_server') AND t.attached_thread_parent_id IS NULL "+
      "AND t.agent_path IS NULL AND t.agent_nickname IS NULL AND t.agent_role IS NULL "+
      "AND typeof(t.name)='text' AND length(t.name)<=4096 THEN t.thread_source ELSE '' END,t.name "+
      "FROM main.threads t WHERE length(t.id)=36"+owner;
    using(var data=new Statement(db,sql))while(data.Next()){
     string id=data.Value(36),origin=data.Value(32,1);
     if(!CanonicalId(id))continue;
     DesktopEntry listed;
     bool host=origin==HostedOrigin&&catalog.Full&&catalog.Items.TryGetValue(id,out listed)&&
       listed.Local&&!listed.Blocked&&listed.Name!=null;
     var item=DesktopEntry.Make(id,origin=="user"||host?data.Value(4096,2):null,true,"unknown");
     item.ListedOrigin=host&&!item.Blocked;
     list.Add(item);
    }
   });
   return ok?list:null;
  }
 }
 // Windows events are hints only. The worker owns UIA registrations and
 // all state reads. A callback never fetches an element or inspects its data.
 sealed class DesktopWake {
  internal const int Settle=240,MaxBurst=360,Fallback=900;
  readonly object gate=new object();
  readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
  long due=-1,limit;
  bool closed;
  int published;
  internal void Signal(){
   lock(gate){
    if(closed)return;
    long now=clock.ElapsedMilliseconds;
    if(due<0)limit=now+MaxBurst;
    due=Math.Min(limit,now+Settle);
    Monitor.Pulse(gate);
   }
  }
  internal bool Wait(out bool triggered){
   lock(gate){
    triggered=false;
    long fallback=clock.ElapsedMilliseconds+Fallback;
    while(!closed){
     long now=clock.ElapsedMilliseconds;
     // Clear before scanning. A signal during the scan schedules another pass.
     if(due>=0&&now>=due){due=-1;triggered=true;return true;}
     if(now>=fallback)return true;
     Monitor.Wait(gate,(int)((due<0?fallback:Math.Min(due,fallback))-now));
    }
    return false;
   }
  }
  internal void Publish(){Interlocked.Exchange(ref published,1);}
  internal bool Consume(){return Interlocked.Exchange(ref published,0)!=0;}
  internal void Close(){lock(gate){closed=true;Monitor.Pulse(gate);}}
 }
 static partial class DesktopMetadata {
  // A native turn can close even when Stop and the publication channel
  // are both absent. This is negative evidence about earlier waits only:
  // never fabricate a publication, a success, a read or a Hook return.
  internal sealed class WaitWitness {
   internal string Owner,Turn;
   internal DateTime Prompt,Observed;
   internal HashSet<string> Keys;
  }
  internal static Dictionary<string,WaitWitness> ClosedWaits(string home,Model model,
      DateTime utc,Dictionary<string,string> owners,Dictionary<string,WaitWitness> watched){
   var done=new Dictionary<string,WaitWitness>();
   var eligible=new Dictionary<string,string>();
   foreach(var pair in owners){
    TaskInfo t;
    if(model.Tasks.TryGetValue(pair.Key,out t)&&t.Source=="Codex"&&t.HasStart&&!t.StartInvalidated&&
       Model.Waiting(t.State)&&t.Start.ToUniversalTime()<=utc)eligible.Add(pair.Key,pair.Value);
   }
   foreach(string key in watched.Keys.Where(k=>!eligible.ContainsKey(k)).ToArray())watched.Remove(key);
   if(eligible.Count==0)return done;
   var next=new Dictionary<string,WaitWitness>();
   using(var sha=SHA256.Create()){
    bool ok=Snapshot(Path.Combine(home,"turn_metadata_1.sqlite"),"turns",db=>{
     foreach(var pair in eligible){
      string id=pair.Value,key=pair.Key;
      if(!CanonicalId(id)||SessionTitles.Key(sha,id)!=key)continue;
      TaskInfo t=model.Tasks[key];
      string active=null;
      using(var q=new Statement(db,"SELECT turn_id,CASE WHEN position=-1 AND final_agent_ordinal IS NULL THEN 'yes' ELSE 'no' END "+
        "FROM main.turns WHERE rollout=?1 COLLATE BINARY AND (typeof(position)<>'integer' OR position<0) LIMIT 2")){
       q.Bind(id);
       if(q.Next()){
        active=q.Value(36);
        if(!CanonicalId(active)||q.Value(3,1)!="yes"||q.Next())continue;
       }
      }
      if(active!=null){
       // The timestamp only vetoes an unrelated or ambiguous prompt. Bind
       // by full owner + unique open turn and the exact anonymous requests.
       long born=Born(active);
       if(born<=0||!model.SamePrompt(key,born))continue;
       using(var q=new Statement(db,"SELECT 1 FROM main.turns WHERE rollout=substr(?1,1,36) COLLATE BINARY AND turn_id=substr(?1,37,36) COLLATE BINARY LIMIT 2")){
        q.Bind(id+active);if(!q.Next()||q.Next())continue;
       }
       var keys=t.LiveWaitKeys(utc);
       if(keys.Count!=0)next[key]=new WaitWitness{Owner=id,Turn=active,Prompt=t.Start,Observed=utc,Keys=keys};
       continue;
      }
      WaitWitness old;
      if(!watched.TryGetValue(key,out old)||old.Owner!=id||old.Prompt!=t.Start||old.Observed>=utc||
         !model.SamePrompt(key,Born(old.Turn)))continue;
      using(var q=new Statement(db,"SELECT turn_id FROM main.turns WHERE rollout=?1 COLLATE BINARY "+
        "AND position=(SELECT max(position) FROM main.turns WHERE rollout=?1 COLLATE BINARY) LIMIT 2")){
       q.Bind(id);
       if(!q.Next()||q.Value(36)!=old.Turn||q.Next())continue;
      }
      if(FinalMarker(db,id+old.Turn))done[key]=old;
      else next[key]=old; // marker may be committed later
     }
    });
    if(!ok){done.Clear();return done;}
   }
   watched.Clear();foreach(var pair in next)watched.Add(pair.Key,pair.Value);
   return done;
  }
 // A result card carries an opaque, already accepted publication token.
 // To use it as an end boundary, independently verify that the unique
 // latest turn still has this exact owner, token, and final marker.
  internal static Dictionary<string,DateTime> VerifiedEnds(string home,Model model,DateTime now,
     Dictionary<string,string> owners,HashSet<string> installed){
   var ends=new Dictionary<string,DateTime>();
   if(owners.Count==0||model.Results.Length==0)return ends;
   var candidates=new Dictionary<string,Dictionary<string,DateTime>>();
   foreach(var r in model.Results){
    TaskInfo t;
    if(!owners.ContainsKey(r.Id)||r.Source!="Codex"||String.IsNullOrEmpty(r.ResultId)||
       installed.Contains(r.ResultId)||r.Last>now||!model.Tasks.TryGetValue(r.Id,out t)||
       t.Source!=r.Source||!t.HasStart||t.Terminal||r.Last<t.Start)continue;
    Dictionary<string,DateTime> tokens;
    if(!candidates.TryGetValue(r.Id,out tokens))candidates[r.Id]=tokens=new Dictionary<string,DateTime>();
    tokens[r.ResultId]=r.Last.ToUniversalTime();
   }
   if(candidates.Count==0)return ends;
   var accepted=new List<string>();
   using(var sha=SHA256.Create()){
    bool ok=Snapshot(Path.Combine(home,"turn_metadata_1.sqlite"),"turns",db=>{
     const string sql="SELECT turn_id,CASE WHEN typeof(final_agent_ordinal)='integer' AND final_agent_ordinal>=0 THEN 'yes' ELSE 'no' END "+
      "FROM main.turns WHERE rollout=?1 COLLATE BINARY AND position=(SELECT max(position) FROM main.turns WHERE rollout=?1 COLLATE BINARY) "+
      "AND NOT EXISTS(SELECT 1 FROM main.turns WHERE rollout=?1 COLLATE BINARY AND (typeof(position)<>'integer' OR position<0)) LIMIT 2";
     foreach(var pair in candidates){
      string id=owners[pair.Key];
      if(!CanonicalId(id)||SessionTitles.Key(sha,id)!=pair.Key)continue;
      using(var q=new Statement(db,sql)){
       q.Bind(id);
       if(!q.Next()||q.Value(3,1)!="yes")continue;
       string turn=q.Value(36);
       if(!CanonicalId(turn)||q.Next()||!FinalMarker(db,id+turn))continue;
       string token=Token(sha,id+turn);DateTime observed;
       if(!pair.Value.TryGetValue(token,out observed))continue;
       // UUID time can veto an assignment. It never supplies an endpoint.
       long born=Born(turn);
       if(born<=0||!model.SamePrompt(pair.Key,born))continue;
       ends.Add(pair.Key,observed);accepted.Add(token);
      }
     }
    });
    if(!ok)ends.Clear();else installed.UnionWith(accepted);
   }
   return ends;
  }
 }
 // One desktop worker. The UI thread snapshots its latest completed scan.
 sealed partial class DesktopDirectory {
  // Separate from live cards and request history. Retain only the latest
  // actual work observation, never the time of a later unsuccessful poll.
  sealed class LastWork {
   internal DesktopEntry Owner;
   internal bool SeenOnDesktop;
   internal DateTime Utc;
  }
  readonly Dictionary<string,LastWork> observedWork=new Dictionary<string,LastWork>();
  readonly object gate=new object();
  readonly Dictionary<string,DesktopConversation> tracks=new Dictionary<string,DesktopConversation>();
  readonly Dictionary<string,string> pending=new Dictionary<string,string>();
  readonly Dictionary<string,DateTime> nativeNotices=new Dictionary<string,DateTime>();
  readonly Dictionary<string,string> history=new Dictionary<string,string>();
  readonly Dictionary<string,TaskInfo> current=new Dictionary<string,TaskInfo>();
  readonly HashSet<string> blocked=new HashSet<string>();
  readonly HashSet<string> seen=new HashSet<string>();
  // Reuse the verified UUIDs in the independent lifecycle/title check.
  readonly HashSet<string> listedOrigins=new HashSet<string>();
  internal HashSet<string> ListedOrigins(){lock(gate)return new HashSet<string>(listedOrigins);}
  readonly HashSet<string> localKeys=new HashSet<string>();
  readonly Dictionary<string,string> remote=new Dictionary<string,string>();
  readonly HashSet<string> fromFeed=new HashSet<string>(),corroborated=new HashSet<string>();
  readonly Dictionary<string,DateTime> settledThrough=new Dictionary<string,DateTime>();
  // Even across a viewer restart, a known idle sample rules out any
  // earlier open hook as the clock of a later turn. It never creates work.
  readonly Dictionary<string,DateTime> idleBound=new Dictionary<string,DateTime>();
  readonly Dictionary<string,TaskInfo> confirmedWaits=new Dictionary<string,TaskInfo>();
  // One continuous sidebar status is one observation. A missing control
  // cannot create a fresh request. Only a visible change starts a new edge.
  sealed class WaitEdge {internal string State;internal DateTime Since;}
  readonly Dictionary<string,WaitEdge> edges=new Dictionary<string,WaitEdge>();
  readonly Dictionary<string,DateTime> returns=new Dictionary<string,DateTime>();
  static void Advance(Dictionary<string,DateTime> map,string key,DateTime at){
   DateTime last;
   if(!map.TryGetValue(key,out last)||at>last)map[key]=at;
  }
  static bool Covered(Dictionary<string,DateTime> map,string key,DateTime at){
   DateTime through;
   return map.TryGetValue(key,out through)&&at<=through;
  }
  readonly Dictionary<string,string> nativeOwners=new Dictionary<string,string>();
  readonly HashSet<string> appliedEnds=new HashSet<string>();
  readonly Dictionary<string,DateTime> barriers=new Dictionary<string,DateTime>();
  readonly Dictionary<string,DateTime> freshPrompts=new Dictionary<string,DateTime>();
  // Reconcile only on successful inbox sync. A read flag, a click, or an
  // idle guess is never proof. Keep receipts and raw hook history intact.
  readonly Dictionary<string,string> waitOwners=new Dictionary<string,string>();
  readonly Dictionary<string,DesktopMetadata.WaitWitness> watchedWaits=new Dictionary<string,DesktopMetadata.WaitWitness>();
  bool ReconcileClosedWaits(Model model,DateTime now,string home){
   Dictionary<string,string> owners;
   lock(gate){
    // An old directory of identities may help locate native metadata,
    // but a stalled native scanner cannot certify the current owner.
    if(sampled>now||now-sampled>=TimeSpan.FromSeconds(5))return false;
    owners=new Dictionary<string,string>(waitOwners);
   }
   bool changed=false;
   var utc=now.ToUniversalTime();
   var closed=DesktopMetadata.ClosedWaits(home,model,utc,owners,watchedWaits);
   lock(gate)foreach(var pair in closed){
    string key=pair.Key,id;
    var proof=pair.Value;
    if(sampled>now||!waitOwners.TryGetValue(key,out id)||id!=proof.Owner||blocked.Contains(key))continue;
    TaskInfo row;
    bool had=current.TryGetValue(key,out row);
    if(had&&Model.Waiting(row.State)&&fromFeed.Contains(key)&&authority<=utc&&
       authority!=DateTime.MinValue&&utc-authority<TimeSpan.FromSeconds(5)){
     // Do not overrule an explicit current wait. Recheck the same witness
     // if the feed expires. A newer wait has its own evidence and identity.
     watchedWaits[key]=proof;continue;
    }
    var hook=model.Tasks[key];
    var keys=hook.LiveWaitKeys(utc);
    keys.IntersectWith(proof.Keys);
    if(keys.Count==0)continue;
    resumedRequests.UnionWith(keys);
    hook.ReconcileRequests(DateTime.MinValue,DateTime.MinValue,resumedRequests);
    changed=true;
    if(had&&Model.Waiting(row.State)&&row.WaitEvidenceUtc<=proof.Observed&&keys.Contains(row.SharedWaitKey)){
     Advance(returns,key+"|"+row.State,proof.Observed);
     confirmedWaits.Remove(key);current.Remove(key);
    }
    // Neither an old spinner nor a visibility gap can become fresh work
    // merely because the pending Hook signal no longer masks the row.
    LastWork previous;
    if((had&&row.State=="work"&&row.FirstWorkingUtc<=proof.Observed&&
        !(fromFeed.Contains(key)&&authority>proof.Observed))||
       (observedWork.TryGetValue(key,out previous)&&previous.Utc<=proof.Observed)){
     if(had&&row.State=="work")current.Remove(key);
     observedWork.Remove(key);contradicted.Add(id);Advance(barriers,id,proof.Observed);
    }
   }
   return changed;
  }
  internal bool ReconcilePublished(Model model,DateTime now,string home){
   Dictionary<string,string> owners;
   lock(gate)owners=new Dictionary<string,string>(nativeOwners);
   var ends=DesktopMetadata.VerifiedEnds(home,model,now,owners,appliedEnds);
   if(ends.Count==0)return ReconcileClosedWaits(model,now,home);
   bool changed=false;
   lock(gate)foreach(var pair in ends){
    string key=pair.Key,id;var end=pair.Value;
    if(!nativeOwners.TryGetValue(key,out id)||owners[key]!=id||blocked.Contains(key)){
     // Owner set changed during the independent metadata transaction.
     foreach(var r in model.Results)if(r.Id==key)appliedEnds.Remove(r.ResultId);
     continue;
    }
    var hook=model.Tasks[key];
    // Only pre-existing requests whose original anonymous files were
    // emitted by this boundary qualify. Preserve all later waits.
    hook.ReconcileRequests(DateTime.MinValue,end,resumedRequests);
    changed=true;
    TaskInfo row;
    bool had=current.TryGetValue(key,out row);
    bool newer=had&&Model.Waiting(row.State)&&row.WaitEvidenceUtc>end;
    foreach(var state in new[]{"approval","question"})
     Advance(returns,key+"|"+state,end);
    if(!newer&&had&&Model.Waiting(row.State)){
     confirmedWaits.Remove(key);current.Remove(key);
    }
    LastWork past;
    bool oldWork=(had&&row.State=="work"&&row.FirstWorkingUtc.HasValue&&row.FirstWorkingUtc.Value<=end)||
      (observedWork.TryGetValue(key,out past)&&past.Utc<=end);
    if(!newer&&oldWork&&!(fromFeed.Contains(key)&&authority>end)){
     if(had&&row.State=="work")current.Remove(key);
     observedWork.Remove(key);contradicted.Add(id);Advance(barriers,id,end);
     if(authority!=DateTime.MinValue&&authority<=end)endedFeed[id]=authority;
    }
   }
   return ReconcileClosedWaits(model,now,home)||changed;
  }
  readonly Dictionary<string,DateTime> resumedThrough=new Dictionary<string,DateTime>();
  readonly HashSet<string> resumedRequests=new HashSet<string>();
  // A pre-launch exact local work/idle sample only rules out requests
  // written before that sample. It cannot create a card or worker.
  readonly Dictionary<string,DateTime> beforeLaunch=new Dictionary<string,DateTime>();
  static bool ResolvedHook(Dictionary<string,DateTime> quiet,HashSet<string> resolved,TaskInfo local){
   var when=local.Requested==DateTime.MinValue?local.Last:local.Requested;
   if(!Model.Waiting(local.State))return false;
   // Real hook events have already been reconciled by their exact keys.
   // Do not suppress a surviving late writer using just its issue time.
   string key=Model.Key(local);
   return resolved.Contains(key)||(!key.StartsWith(local.Id+"|event|",StringComparison.Ordinal)&&
    Covered(quiet,local.Id,when.ToUniversalTime()));
  }
  bool Returned(Model model,TaskInfo row,TaskInfo local){
   if(local.Id!=row.Id||local.Source!=row.Source)return false;
   DateTime at=row.WaitEvidenceUtc;
   local=model.WaitTurn(local,at);
   if(local==null||local.ReturnedWaits==null)return false;
   if(row.SharedWaitKey!=null){
    TaskInfo.Signal signal;
    if(!local.ReturnedWaits.TryGetValue(row.SharedWaitKey,out signal)||signal.ReturnedUtc<at)return false;
    at=signal.ReturnedUtc;
   }else{
    // A first delivery after the return was never linked to its hook.
    // Reject just this observation, not a newer independent desktop edge.
    if(!waitOwners.ContainsKey(row.Id)||!local.ClosedAt(row.State,at))return false;
   }
   // A later, independent Desktop request must not inherit this return.
   Advance(returns,row.Id+"|"+row.State,at);
   confirmedWaits.Remove(row.Id);
   return true;
  }
  // Detect a boundary even when the file with the return and the next
  // snapshot are delivered together. Do not infer a new request from the
  // passage of time, another poll, a changed label or a missing sidebar.
  void CheckWaitBoundary(Model model,TaskInfo row,TaskInfo latest){
   if(row.WaitOriginKey==null&&row.WaitOriginUtc>=row.WaitEvidenceUtc)return;
   DateTime through;
   if(!returns.TryGetValue(row.Id+"|"+row.State,out through)||through<row.WaitOriginUtc||row.SharedWaitKey!=null)
    through=DateTime.MinValue;
   var folded=model.HiddenObservation(row);
   if(latest!=null&&latest.Source==row.Source&&latest.Id==row.Id){
    var old=model.WaitTurn(latest,row.WaitOriginUtc);
    if(old!=null&&old.ReturnedWaits!=null){
     DateTime end=DateTime.MinValue;
     TaskInfo.Signal signal;
     if(row.WaitOriginKey!=null){
      if(old.ReturnedWaits.TryGetValue(row.WaitOriginKey,out signal)&&signal.State==row.State)
       end=signal.ReturnedUtc;
     }else if(waitOwners.ContainsKey(row.Id))end=old.ReturnedThrough(row.State,row.WaitOriginUtc);
     if(end>through)through=end;
    }
    // The fold can belong to a middle observation. Two returns may
    // arrive together. Validate that observation in its own turn too.
    if(folded>through&&folded>row.WaitOriginUtc&&folded<row.WaitEvidenceUtc&&waitOwners.ContainsKey(row.Id)){
     var middle=model.WaitTurn(latest,folded);
     if(middle!=null){
      var end=middle.ReturnedThrough(row.State,folded);
      if(end>through)through=end;
     }
    }
   }
   model.SplitWait(row,through,folded);
  }
  readonly DesktopReader reader=new DesktopReader();
  // Negative evidence belongs to the full owner, not its display name.
  readonly HashSet<string> contradicted=new HashSet<string>();
  readonly Dictionary<string,DateTime> endedFeed=new Dictionary<string,DateTime>();
  readonly DateTime boot=DateTime.UtcNow;
  DateTime sampled,authority,lastStamp;
  DateTime pendingStamp;
  readonly Dictionary<string,string> pendingOwners=new Dictionary<string,string>();
  bool full;
  internal volatile bool CaptureReliability;
  ReliabilitySource reportSource;
  volatile bool closed;
  internal static DesktopDirectory Open(string directory,string home){
   var link=new DesktopDirectory();
   var worker=new Thread(()=>link.Poll(directory,home)){Name="AgentGlance Desktop status",IsBackground=true};
   worker.SetApartmentState(ApartmentState.MTA);worker.Start();
   return link;
  }
  readonly DesktopWake wake=new DesktopWake();
  internal bool ConsumeEventRefresh(){return wake.Consume();}
  internal void Close(){closed=true;wake.Close();}
  internal readonly ConnectionProbe Probe=new ConnectionProbe();
  // Keep the same single worker and wake schedule. Record each source
  // independently. A failed scan cannot refresh an earlier observation.
  internal void ScanOnce(string directory,string home,bool triggered){
   bool older=false;
   Probe.Begin(DateTime.UtcNow);
   try{
    var catalog=DesktopCatalog.Load(directory,DateTime.UtcNow);
    older=catalog.Stamp<lastStamp;
    if(older&&!catalog.Full)throw new FileNotFoundException();
    if(older)throw new InvalidDataException();
    lastStamp=catalog.Stamp;
    Probe.Catalog(catalog,boot);
    var local=DesktopMetadata.Discover(home,catalog);
    Probe.Metadata(local!=null,local==null&&catalog.Full&&!catalog.Items.Values.Any(e=>e.Local),DateTime.UtcNow);
    Refresh(catalog,local,reader.Read,DateTime.Now,home);
    if(triggered)wake.Publish();
   }catch(Exception error){Probe.Failure(error,older);}
  }
  void Poll(string directory,string home){
   using(var watch=new SidebarWatch(wake.Signal)){
    reader.Watch=watch;
    bool triggered=false;
    do{
     if(closed)break;
     ScanOnce(directory,home,triggered);
    }while(wake.Wait(out triggered));
   }
  }
  internal void Refresh(DesktopCatalog catalog,List<DesktopEntry> local,
   Func<HashSet<string>,Action<string,DateTime>,Dictionary<string,DesktopConversation.View>> read,DateTime now,string home=null){
   // A committed AG1 generation can be read many times. Once it reports
   // a wait, a conflicting re-read cannot clear it or swap its type.
   // Ignore the changed status only. Still apply lifecycle and UI updates.
   var all=new Dictionary<string,DesktopEntry>(catalog.Items);
   if(catalog.Full&&catalog.Stamp==lastStamp){
    if(pendingStamp!=catalog.Stamp){pendingOwners.Clear();pendingStamp=catalog.Stamp;}
    foreach(var e in catalog.Items.Values){
     if(e.Blocked)continue;
     string pendingType;
     if(!pendingOwners.TryGetValue(e.Id,out pendingType)){
      if(Model.Waiting(e.State))pendingOwners[e.Id]=e.State;
     }else if(e.State!=pendingType&&e.State!="unknown"){
      var uncertain=DesktopEntry.Make(e.Id,e.Name,e.Local,"unknown");
      uncertain.MixedHost=e.MixedHost;all[e.Id]=uncertain;
     }
    }
   }
   if(local!=null){
    var localIds=new HashSet<string>(local.Select(e=>e.Id));
    foreach(var item in catalog.Items.Values.Where(x=>x.Local&&!localIds.Contains(x.Id)))
     all.Remove(item.Id);
    foreach(var e in local){
     DesktopEntry listed;
     var item=DesktopEntry.Make(e.Id,e.Name,true,e.State);
     if(all.TryGetValue(e.Id,out listed)){
      // An exact native rename supersedes the title in a cached directory.
      item.State=listed.State;
      item.Blocked|=listed.State=="excluded"||(listed.Blocked&&listed.Name!=null);
     }
     all[e.Id]=item;
    }
   }
   var entries=all.Values.ToArray();
   var collisions=new HashSet<string>(entries.GroupBy(x=>x.Key).Where(g=>g.Count()>1).Select(g=>g.Key));
   var live=entries.Where(x=>!x.Blocked&&!collisions.Contains(x.Key)).ToArray();
   var unique=new HashSet<string>(live.GroupBy(x=>x.Name,StringComparer.Ordinal).Where(g=>g.Count()==1).Select(g=>g.Key));
   var active=new HashSet<string>(live.Select(x=>x.Id));
   lock(gate)foreach(string id in tracks.Keys.Where(k=>!active.Contains(k)).ToArray()){
    freshPrompts.Remove(id);barriers.Remove(id);
    edges.Remove(tracks[id].Key);
    confirmedWaits.Remove(tracks[id].Key);tracks.Remove(id);contradicted.Remove(id);endedFeed.Remove(id);
   }
   foreach(var item in live){
    DesktopConversation track;
    if(!tracks.TryGetValue(item.Id,out track)||track.Name!=item.Name)
     tracks[item.Id]=new DesktopConversation(item.Id,item.Name);
   }
   var nativeIds=new HashSet<string>(local==null?Enumerable.Empty<string>():
    local.Where(x=>!x.Blocked&&active.Contains(x.Id)).Select(x=>x.Id));
   Action<string,DateTime> dispatch=(line,utc)=>{
    int pos=24+DesktopConversation.Notice.Length;
    if(line.Length<pos+37)return;
    string id=line.Substring(pos,36);DesktopConversation found;
    if(!tracks.TryGetValue(id,out found))return;
    if(!all[id].Local){found.NoticeLine(line,utc);return;}
    if(home==null||!nativeIds.Contains(id))return;
    DateTime stamp;
    string turn=DesktopConversation.NoticeTurn(line,id,boot,utc,out stamp);
    if(turn!=null)nativeNotices[id+turn]=stamp;
   };
   if(read.Target==reader){
    reader.Guarded.Clear();
    lock(gate)foreach(var e in live){
     if(observedWork.ContainsKey(e.Key)||current.ContainsKey(e.Key)||contradicted.Contains(e.Id)||edges.ContainsKey(e.Key))
      reader.Guarded.Add(e.Name);
    }
   }
   var views=read(unique,dispatch);
   // A sidebar render can detach a row during an accessibility scan.
   // Retry only missing/racing work once. Never extend the old sample.
   bool retry;
   lock(gate)retry=read.Target==reader&&live.Any(item=>{
    DesktopConversation.View v;TaskInfo prev;
    return unique.Contains(item.Name)&&current.TryGetValue(item.Key,out prev)&&prev.State=="work"&&
     (!views.TryGetValue(item.Name,out v)||(!v.Working&&!v.Stop&&v.Wait==null));
   });
   if(retry){
    Thread.Sleep(65);
    var initialAmbiguity=new HashSet<string>(reader.Ambiguous,StringComparer.Ordinal);
    var second=read(unique,dispatch);
    // Either pass can rule out a unique identity for this scan.
    MergeRetry(views,second,reader.Ambiguous,initialAmbiguity);
   }
   // The turn table may commit after the notification arrives. Retry only
   // these exact pairs in RAM, never scan old turns for possible results.
   foreach(var pair in nativeNotices.Keys.ToArray()){
    if(now.ToUniversalTime()-nativeNotices[pair]>TimeSpan.FromMinutes(5)||
       (local!=null&&!nativeIds.Contains(pair.Substring(0,36))))nativeNotices.Remove(pair);
   }
   var newest=new HashSet<string>();
   var nativeReady=home!=null&&nativeNotices.Count>0&&local!=null?
     DesktopMetadata.NativeNotices(home,nativeNotices.Keys,newest):null;
   ReliabilitySource snapshot=null;
   if(CaptureReliability)try{snapshot=ReliabilitySource.Take(catalog,live,unique,views,now);}catch(Exception){}
   bool fresh=catalog.Full&&catalog.Stamp>=boot&&now.ToUniversalTime()>=catalog.Stamp&&
     now.ToUniversalTime()-catalog.Stamp<TimeSpan.FromSeconds(5);
   lock(gate){
    foreach(var pair in observedWork.ToArray()){
     var old=pair.Value.Owner;DesktopEntry entry;
     if(!active.Contains(old.Id)||!all.TryGetValue(old.Id,out entry)||old.Local!=entry.Local||
        old.Name!=entry.Name||!unique.Contains(old.Name)||pair.Value.Utc>now.ToUniversalTime())
      observedWork.Remove(pair.Key);
    }
    var nativeEnds=new Dictionary<string,DateTime>();
    if(nativeReady!=null)foreach(var pair in nativeReady){
     string owner=pair.Key.Substring(0,36);DesktopEntry listed;
     if(newest.Contains(pair.Key)){
      nativeEnds[owner]=nativeNotices[pair.Key];
      if(fresh&&catalog.Items.TryGetValue(owner,out listed)&&listed.State=="work"&&nativeNotices[pair.Key]>=catalog.Stamp)
       endedFeed[owner]=catalog.Stamp;
     }
     nativeNotices.Remove(pair.Key);
     pending[pair.Value]=all[pair.Key.Substring(0,36)].Key;
    }
    var sampleUtc=now.ToUniversalTime();
    var gap=sampleUtc-sampled.ToUniversalTime();
    bool continuous=sampled!=DateTime.MinValue&&gap>=TimeSpan.Zero&&gap<TimeSpan.FromSeconds(5);
    routeStamp=catalog.Stamp;
    sampled=now;full=catalog.Full;
    reportSource=snapshot;
    authority=fresh?catalog.Stamp:DateTime.MinValue;
    var prior=new Dictionary<string,TaskInfo>(current);
    current.Clear();fromFeed.Clear();corroborated.Clear();remote.Clear();
    if(full||local!=null)blocked.UnionWith(seen);
    if(local!=null){
     listedOrigins.Clear();
     foreach(var item in local){
      localKeys.Add(item.Key);
      if(item.ListedOrigin&&active.Contains(item.Id))listedOrigins.Add(item.Id);
     }
    }else listedOrigins.RemoveWhere(id=>!active.Contains(id)||!all[id].Local);
    nativeOwners.Clear();waitOwners.Clear();
    foreach(var e in live)if(nativeIds.Contains(e.Id)&&e.Local)nativeOwners[e.Key]=e.Id;
    foreach(var item in entries){seen.Add(item.Key);blocked.Add(item.Key);}
    foreach(var item in live){
     blocked.Remove(item.Key);
     if(!item.Local)history[item.Key]=item.Name;
     if(!item.Local&&!localKeys.Contains(item.Key))remote[item.Key]=item.Id;
     var track=tracks[item.Id];DesktopConversation.View view=null;
     if(unique.Contains(item.Name))views.TryGetValue(item.Name,out view);
     if(read.Target==reader&&reader.Ambiguous.Contains(item.Name))observedWork.Remove(item.Key);
     bool exact=fresh&&catalog.Items.ContainsKey(item.Id)&&item.State!="unknown";
     DesktopEntry bound;
     if(item.Local&&nativeIds.Contains(item.Id)&&catalog.Full&&catalog.Stamp<=sampleUtc&&
        catalog.Items.TryGetValue(item.Id,out bound)&&bound.Local&&!bound.Blocked&&!bound.MixedHost&&
        bound.Key==item.Key)waitOwners[item.Key]=item.Id;
     if(item.Local&&nativeIds.Contains(item.Id)&&catalog.Full&&catalog.Stamp<boot&&
        catalog.Stamp<=sampleUtc&&catalog.Items.TryGetValue(item.Id,out bound)&&bound.Local&&!bound.Blocked&&
        (item.State=="work"||item.State=="idle"))Advance(beforeLaunch,item.Key,catalog.Stamp);
     if(item.Local&&catalog.Full&&item.State=="idle"&&catalog.Stamp<=now.ToUniversalTime()){
      DateTime older;
      if(!idleBound.TryGetValue(item.Key,out older)||catalog.Stamp>older)idleBound[item.Key]=catalog.Stamp;
     }
     DateTime invalid;
     if(exact&&item.State=="work"&&endedFeed.TryGetValue(item.Id,out invalid)&&invalid==catalog.Stamp)exact=false;
     if(exact&&Model.Waiting(item.State)&&Covered(returns,item.Key+"|"+item.State,catalog.Stamp))exact=false;
     if(exact)fromFeed.Add(item.Key);
     if(exact&&item.State=="idle")Advance(settledThrough,item.Key,catalog.Stamp);
     if(exact&&item.State=="work")Advance(resumedThrough,item.Key,catalog.Stamp);
     if(exact)confirmedWaits.Remove(item.Key);
     bool delivered=false;
     if(!item.Local){
      track.Observe(view!=null&&view.Wait!=null?null:view,now);
      var notices=track.Receipts();delivered=notices.Count>0;
      foreach(var pair in notices)pending[pair.Key]=pair.Value;
      track.Saved(notices.Keys);
     }
     WaitEdge edge=null;
     if(view!=null&&!view.DocumentOnly){
      if(!Model.Waiting(view.Wait))edges.Remove(item.Key);
      else if(!edges.TryGetValue(item.Key,out edge)||edge.State!=view.Wait)
       edges[item.Key]=edge=new WaitEdge{State=view.Wait,Since=sampleUtc};
     }
     // A verified endpoint may invalidate an older Desktop mirror but
     // a separate newer wait (including a different turn) retains priority.
     DateTime completion=DateTime.MinValue;
     if(item.Local)nativeEnds.TryGetValue(item.Id,out completion);
     else if(delivered)completion=track.LastCompletionUtc;
     if(completion!=DateTime.MinValue){
      TaskInfo priorWait;
      if(prior.TryGetValue(item.Key,out priorWait)&&Model.Waiting(priorWait.State)&&
         priorWait.WaitEvidenceUtc<=completion){
       Advance(returns,item.Key+"|"+priorWait.State,completion);
       confirmedWaits.Remove(item.Key);
       if(exact&&item.State==priorWait.State&&catalog.Stamp<=completion)exact=false;
      }
     }
     DateTime settled;
     bool liveEdge=edge!=null&&(!settledThrough.TryGetValue(item.Key,out settled)||edge.Since>=settled)&&
      (!resumedThrough.TryGetValue(item.Key,out settled)||edge.Since>=settled)&&
      !Covered(returns,item.Key+"|"+edge.State,edge.Since);
     string desktop=view==null?null:liveEdge?edge.State:
      (item.Local?(view.Working||view.Stop?"work":null):(track.Working(now).Length>0?"work":null));
     // Replaying an older five-second work snapshot after delivery must
     // not reopen the finished turn for the remaining lifetime of the feed.
     // Notifications carry milliseconds while the directory uses ticks.
     // A sub-millisecond difference cannot establish a new generation.
     bool afterNotice=delivered&&catalog.Stamp.Ticks/TimeSpan.TicksPerMillisecond>
       completion.Ticks/TimeSpan.TicksPerMillisecond;
     if(delivered&&exact&&item.State=="work"&&!afterNotice)
      endedFeed[item.Id]=catalog.Stamp;
     // An uninterrupted spinner that predates an explicit idle cannot
     // become new evidence just because the idle snapshot has expired.
     // Missing UI is not a falling edge. A new feed or a verified change is.
     bool spinning=view!=null&&(view.Working||view.Stop);
     TaskInfo before;DateTime finished;
     bool preceding=prior.TryGetValue(item.Key,out before)&&before.State=="work";
     bool justEnded=item.Local?nativeEnds.TryGetValue(item.Id,out finished)&&preceding&&
       before.FirstWorkingUtc<=finished&&(!exact||catalog.Stamp<=finished):
       delivered&&!afterNotice;
     LastWork remembered;
     bool priorBusy=preceding?before.Last.ToUniversalTime()<=catalog.Stamp:
        observedWork.TryGetValue(item.Key,out remembered)&&remembered.Utc<=catalog.Stamp;
     if((view!=null&&!view.DocumentOnly&&(!spinning||Model.Waiting(view.Wait)))||(exact&&item.State=="work")){
      contradicted.Remove(item.Id);barriers.Remove(item.Id);
     }
     // If the endpoint arrived behind an overlay, the same spinner on
     // reopening is still not evidence of a fresh turn. Bind the barrier
     // to the previously verified owner and its actual observation time.
     LastWork priorWork;
     if(view==null&&observedWork.TryGetValue(item.Key,out priorWork)){
      DateTime end=completion;
      // A delayed exact-id idle sample may disprove an older observation.
      // It never grants a current state or clears an unrelated request.
      if(catalog.Full&&item.State=="idle"&&catalog.Stamp<=sampleUtc&&catalog.Stamp>end)end=catalog.Stamp;
      if(end>=priorWork.Utc&&(!exact||item.State!="work"||catalog.Stamp<=end)){
       contradicted.Add(item.Id);Advance(barriers,item.Id,end);
      }
     }
     if(spinning&&!Model.Waiting(view.Wait)&&(justEnded||(exact&&item.State=="idle"&&priorBusy))){
      contradicted.Add(item.Id);Advance(barriers,item.Id,justEnded?completion:catalog.Stamp);
     }
     // A fresh hook is a generation boundary, never a work lease. Require a
     // positive current UI observation of this exact, unique owner as well.
     DateTime prompt,barrier;
     if(item.Local&&nativeIds.Contains(item.Id)&&desktop=="work"&&spinning&&
        freshPrompts.TryGetValue(item.Id,out prompt)&&prompt<=sampleUtc&&
        barriers.TryGetValue(item.Id,out barrier)&&prompt>barrier&&(!exact||item.State=="work")){
      contradicted.Remove(item.Id);barriers.Remove(item.Id);
     }
     if(desktop=="work"&&contradicted.Contains(item.Id))desktop=null;
     // Expiration must not erase independent fresh UI observations.
     if(desktop!=null&&desktop==item.State)corroborated.Add(item.Key);
     string state=exact?item.State:desktop;
     // A live approval/question cannot be replaced by an earlier spinner.
     if(state=="work"&&Model.Waiting(desktop))state=desktop;
     // Clear on affirmative observations, even if the worker vanishes
     // in the same scan. A detached control alone says nothing about completion.
     LastWork priorObservation;
     bool sawWorker=desktop=="work"||(view==null&&observedWork.TryGetValue(item.Key,out priorObservation)&&priorObservation.SeenOnDesktop);
     if(view!=null||exact||completion!=DateTime.MinValue||delivered||Model.Waiting(state)||
        confirmedWaits.ContainsKey(item.Key)||contradicted.Contains(item.Id))observedWork.Remove(item.Key);
     // A delayed receipt for an older turn must not blank a newer
     // independent, exact work snapshot for even one refresh.
     if(delivered&&!Model.Waiting(state)&&!confirmedWaits.ContainsKey(item.Key)&&
        !(exact&&state=="work"&&afterNotice))continue;
     TaskInfo lastWait;
     if(!exact&&confirmedWaits.TryGetValue(item.Key,out lastWait)&&!Model.Waiting(state)){
      current[item.Key]=lastWait;continue;
     }
     if(state!="work"&&!Model.Waiting(state))continue;
     if(state=="work"&&unique.Contains(item.Name)){
      DateTime at=desktop=="work"?sampleUtc:catalog.Stamp;
      observedWork[item.Key]=new LastWork{Owner=item,Utc=at,SeenOnDesktop=sawWorker};
     }
     TaskInfo previous;
     bool same=prior.TryGetValue(item.Key,out previous)&&previous.State==state;
     DateTime start=same?previous.Start:now;
     // Count from a real working observation, even on a background card.
     // Do not time a wait that preceded our first sight of this worker.
     DateTime? observed=previous!=null&&continuous?previous.FirstWorkingUtc:null;
     if(!observed.HasValue&&state=="work")observed=sampleUtc;
     current[item.Key]=new TaskInfo{Id=item.Key,Source="Codex",State=state,Start=start,FirstWorkingUtc=observed,
       Last=state=="work"?now:start,Reason=state=="approval"?"Review permission":state=="question"?"Reply requested":""};
     if(Model.Waiting(state)){
      var row=current[item.Key];
      DateTime evidence=exact&&item.State==state?catalog.Stamp:edge.Since;
      row.WaitEvidenceUtc=same&&previous.WaitEvidenceUtc>evidence?previous.WaitEvidenceUtc:evidence;
      // A shared hook key belongs to one observation, not to the wait
      // type. On newer evidence Apply must match the covering turn again:
      // a still-open hook can rebind, a unique closed interval can retire
      // the mirror, and an unproven wait keeps its own desktop identity.
      if(same&&row.WaitEvidenceUtc==previous.WaitEvidenceUtc)
       row.SharedWaitKey=previous.SharedWaitKey;
      row.WaitOriginUtc=same?previous.WaitOriginUtc:row.WaitEvidenceUtc;
      if(same){
       row.WaitAfterUtc=previous.WaitAfterUtc;
       row.WaitOriginKey=previous.WaitOriginKey;
      }
      confirmedWaits[item.Key]=row;
     }
    }
    // A change found by the fallback scan should not wait another UI poll.
    if(read.Target==reader&&Changed(prior,current,pending.Count))wake.Publish();
   }
   if(read.Target==reader){
    var native=new SideFacts();var cloud=new SideFacts();
    foreach(var e in live){
     DesktopConversation.View seenView=null;
     bool ambiguous=!unique.Contains(e.Name)||reader.Ambiguous.Contains(e.Name);
     if(!ambiguous)views.TryGetValue(e.Name,out seenView);
     bool obstructed=seenView==null&&reader.Obscured.Contains(e.Name);
     if(e.Local)native.Include(seenView,ambiguous,obstructed);else cloud.Include(seenView,ambiguous,obstructed);
    }
    Probe.Finish(native,cloud,reader.FoundClient,reader.ReadIssue,now.ToUniversalTime());
   }
  }
  internal static bool Changed(Dictionary<string,TaskInfo> old,Dictionary<string,TaskInfo> fresh,int notices){
   if(notices>0||old.Count!=fresh.Count)return true;
   foreach(var pair in fresh){
    TaskInfo prev;
    if(!old.TryGetValue(pair.Key,out prev)||prev.State!=pair.Value.State)return true;
   }
   return false;
  }
  internal static void MergeRetry(Dictionary<string,DesktopConversation.View> views,Dictionary<string,DesktopConversation.View> next,HashSet<string> ambiguous,HashSet<string> initial=null){
   // One scan, one retry. A detached peer is not a negative observation.
   if(initial!=null)ambiguous.UnionWith(initial);
   foreach(string name in ambiguous)views.Remove(name);
   foreach(var pair in next){
    DesktopConversation.View earlier;
    if(ambiguous.Contains(pair.Key))continue;
    if(views.TryGetValue(pair.Key,out earlier)&&Model.Waiting(earlier.Wait)&&pair.Value.DocumentOnly)continue;
    views[pair.Key]=pair.Value;
   }
  }
  internal Dictionary<string,string> Remote(){lock(gate)return new Dictionary<string,string>(remote);}
  internal string Lookup(TaskInfo row){
   if(row==null||row.Source!="Codex"||row.Id==null)return null;
   lock(gate){string value;return history.TryGetValue(row.Id,out value)?value:null;}
  }
  internal Dictionary<string,string> Receipts(){lock(gate)return new Dictionary<string,string>(pending);}
  internal void Saved(IEnumerable<string> tokens){lock(gate)foreach(var id in tokens)pending.Remove(id);}
  internal bool Apply(Model model,DateTime now){
   lock(gate){
    model.MetricSource=reportSource;
    bool recent=sampled<=now&&now-sampled<TimeSpan.FromSeconds(5);
    bool official=recent&&authority!=DateTime.MinValue&&authority<=now.ToUniversalTime()&&now.ToUniversalTime()-authority<TimeSpan.FromSeconds(5);
    var excluded=new HashSet<string>(blocked);
    var quiet=new Dictionary<string,DateTime>(settledThrough);
    var known=full?new HashSet<string>(seen):null;
    var rows=new List<TaskInfo>();
    foreach(var localTurn in model.Tasks.Values){
     DateTime idle;string owner;
     if(localTurn.Source=="Codex"&&localTurn.HasStart&&!localTurn.Terminal&&
        localTurn.Start<=now&&nativeOwners.TryGetValue(localTurn.Id,out owner))
      Advance(freshPrompts,owner,localTurn.Start.ToUniversalTime());
     if(localTurn.Source=="Codex"&&Model.Waiting(localTurn.State)&&!excluded.Contains(localTurn.Id)&&
        (known==null||known.Contains(localTurn.Id))){
      DateTime through,initial;TaskInfo active;
      quiet.TryGetValue(localTurn.Id,out through);
      beforeLaunch.TryGetValue(localTurn.Id,out initial);
      if(official&&fromFeed.Contains(localTurn.Id)&&current.TryGetValue(localTurn.Id,out active)&&
         active.State=="work"&&authority>through)through=authority;
      localTurn.ReconcileRequests(through,initial,resumedRequests);
     }
     if(localTurn.Source=="Codex"&&localTurn.HasStart&&!localTurn.Terminal&&
       idleBound.TryGetValue(localTurn.Id,out idle)&&localTurn.Start.ToUniversalTime()<=idle)
      localTurn.StartInvalidated=true;
    }
    var resumed=new HashSet<string>(resumedRequests);
    foreach(var pair in current){
     if(!Model.Waiting(pair.Value.State)&&(!recent||
         (!official&&fromFeed.Contains(pair.Key)&&!corroborated.Contains(pair.Key))))continue;
     var item=pair.Value;TaskInfo local;
     item.LinkedTurnStart=null;
     model.Tasks.TryGetValue(pair.Key,out local);
     if(Model.Waiting(item.State))CheckWaitBoundary(model,item,local);
     if(local!=null){
      // Keep observation start and request keys intact. Only a concurrent
      // native hook for this verified owner supplies a turn clock.
      if(localKeys.Contains(pair.Key)&&local.Source==item.Source&&local.Id==item.Id&&
         local.HasStart&&!local.Terminal&&(local.State=="work"||Model.Waiting(local.State)))
       item.LinkedTurnStart=local.TurnStart;
      bool feedWork=official&&fromFeed.Contains(pair.Key)&&item.State=="work";
      if(Model.Waiting(item.State)&&Returned(model,item,local))continue;
      // A request which survived the exact file cutoff outranks the
      // worker. Never settle it again by comparing the issue time alone.
      bool resolved=ResolvedHook(quiet,resumed,local);
      // Do not mask a newer hook or bind its key to a mirror that
      // predates it. A distinct older request can still be outstanding.
      if(!resolved&&Model.Waiting(local.State)&&local.Source==item.Source&&
         (!Model.Waiting(item.State)||local.NewerRequest(item.WaitEvidenceUtc)))continue;
      if(feedWork&&local.Terminal&&local.Last.ToUniversalTime()>authority&&!corroborated.Contains(pair.Key))continue;
      if(!resolved&&local.State==item.State&&Model.Waiting(item.State)){
       // Keep a single display identity across the two observations, even if
       // the local hook stream goes quiet before the Desktop wait resolves.
       item.SharedWaitKey=Model.Key(local);
       if(item.WaitOriginKey!=item.SharedWaitKey){
        // Repeated polling can see more than one status before a delayed
        // return arrives. Keep the first binding, not the last refresh.
        item.WaitOriginKey=item.SharedWaitKey;
        item.WaitOriginUtc=item.WaitEvidenceUtc;
       }
       continue;
      }
      if(local.State=="work"&&item.State=="work")item.Agents=local.Agents;
     }
     rows.Add(item);
    }
    model.LinkedWork=rows.ToArray();
    var present=new HashSet<string>(rows.Select(t=>t.Id));
    var gaps=new List<TaskInfo>();
    foreach(var pair in observedWork.ToArray()){
     string key=pair.Key;DateTime at=pair.Value.Utc;
     TaskInfo hook;
     if(model.Tasks.TryGetValue(key,out hook)&&hook.Source=="Codex"&&
        ((hook.Terminal&&hook.Last.ToUniversalTime()>=at)||Model.Waiting(hook.State)&&!ResolvedHook(quiet,resumed,hook))){
      observedWork.Remove(key);continue;
     }
     if(present.Contains(key)||blocked.Contains(key)||now.ToUniversalTime()<at)continue;
     // Display projection only. Never inserted into Tasks, LinkedWork,
     // counters, receipts or history. Only the view may navigate it.
     gaps.Add(new TaskInfo{Id=key,Source="Codex",State=pair.Value.SeenOnDesktop?"last-confirmed":"unknown",Last=at.ToLocalTime()});
    }
    model.CoverageGaps=gaps.ToArray();
    // A tool event can supply timing and subagent detail, but it is
    // not a lease on a working status. Never fall back to an unterminated
    // local event after the current status expires or its row disappears.
    var workers=new HashSet<TaskInfo>(rows.Where(t=>t.State=="work"));
    model.DesktopAllows=t=>t.Source!="Codex"||((t.State!="work"||workers.Contains(t))&&!excluded.Contains(t.Id)&&(known==null||known.Contains(t.Id))&&
      !(ResolvedHook(quiet,resumed,t)&&!rows.Contains(t)));
    return official;
   }
  }
 }
}
