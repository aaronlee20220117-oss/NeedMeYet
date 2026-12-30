using System;
using System.Collections.Generic;
using System.Linq;

namespace AgentGlance {
 // Shallow, bounded, RAM-only projections. Keys are the existing short local
 // owner keys. Never retain a catalog, title, UI element, argument or hook.
 internal sealed class ReliabilitySource {
  internal const int Limit=512;
  internal DateTime At,Stamp;
  internal int Eligible;
  internal bool Overflow;
  internal readonly Dictionary<string,int> Raw=new Dictionary<string,int>();
  internal readonly Dictionary<string,int> Listed=new Dictionary<string,int>();
  internal static ReliabilitySource Take(DesktopCatalog catalog,DesktopEntry[] live,HashSet<string> unique,
   Dictionary<string,DesktopConversation.View> views,DateTime now){
   var s=new ReliabilitySource{At=now.ToUniversalTime(),Stamp=catalog.Full?catalog.Stamp:DateTime.MinValue,Eligible=live.Length};
   if(live.Length>Limit){s.Overflow=true;return s;}
   foreach(var owner in live){
    DesktopConversation.View v;
    if(unique.Contains(owner.Name)&&views.TryGetValue(owner.Name,out v)&&v!=null&&!v.DocumentOnly){
     s.Raw[owner.Key]=v.Wait=="approval"?2:v.Wait=="question"?4:(v.Working||v.Stop)?1:0;
    }
   }
   // A cached native listing may have been superseded by authoritative
   // archive/deletion/title metadata. Only count current eligible owners
   // listed on the same host, never an unlisted sidebar row.
   foreach(var owner in live){
    DesktopEntry x;
    if(!catalog.Items.TryGetValue(owner.Id,out x)||x.Blocked||x.Local!=owner.Local||x.Key!=owner.Key)continue;
    if(s.Listed.Count>=Limit){s.Overflow=true;return s;}
    if(s.Listed.ContainsKey(x.Key)){s.Listed[x.Key]=-1;continue;}
    s.Listed[x.Key]=x.State=="idle"?0:x.State=="work"?1:x.State=="approval"?2:x.State=="question"?4:-1;
   }
   return s;
  }
 }

 internal sealed class ReliabilityFrame {
  internal DateTime Time;
  internal ReliabilitySource Source;
  internal bool Visible,Counts,Overflow,Partial;
  internal string CardKey;
  internal int CardBit,Workers,Alerts;
  internal readonly Dictionary<string,int> Shown=new Dictionary<string,int>();
  internal readonly HashSet<string> Missing=new HashSet<string>();
  internal readonly List<MetricEdge> Events=new List<MetricEdge>();
  internal int Bits(string key){int b;return Shown.TryGetValue(key,out b)?b:0;}
  internal static int Bit(TaskInfo t,DateTime now){
   return t==null?0:t.Unread?8:t.ResultId!=null?0:Model.IsWorking(t,now)?1:t.State=="approval"?2:t.State=="question"?4:0;
  }
  internal void Count(TaskInfo t,DateTime now){
   if(t.Source!="Codex"||String.IsNullOrEmpty(t.Id))return;
   if(Shown.Count>=ReliabilitySource.Limit){Overflow=true;return;}
   Shown[t.Id]=Bits(t.Id)|Bit(t,now);
   // A journal timestamp marks local ingestion, never server completion.
   if(t.Unread)Edge(t.Id,8,t.Last,t.ResultId);
  }
  internal void Edge(string key,int bit,DateTime at,string token){
   if(at==DateTime.MinValue||String.IsNullOrEmpty(key))return;
   if(Events.Count>=ReliabilitySource.Limit){Overflow=true;return;}
   Events.Add(new MetricEdge{Key=key,Bit=bit,Start=at.ToUniversalTime(),Token=token});
  }
  internal void Bind(Model model,Box box,bool visible,DateTime now){
   bool held=box.Task!=null&&box.Task.State=="last-confirmed";
   Visible=visible&&!box.History&&!box.Demo&&!held;Counts=Visible&&!box.Actions;
   Workers=box.TaskCount;Alerts=box.AlertCount;
   Partial=box.MissingCount>0;
   if(Visible&&box.Task!=null){CardKey=box.Task.Id;CardBit=Bit(box.Task,now);}
   if(model.CoverageGaps.Length>ReliabilitySource.Limit){Overflow=true;return;}
   foreach(var g in model.CoverageGaps)Missing.Add(g.Id);
   // Approval requests and explicit prompts have clocks. An old active row,
   // a replayed hook, "Stop", a generic unread bit and tool returns do not.
   var candidates=new HashSet<string>(Shown.Keys);
   if(Source!=null)candidates.UnionWith(Source.Raw.Keys);
   foreach(var id in candidates){
    TaskInfo t;
    if(!model.Tasks.TryGetValue(id,out t)||t.Source!="Codex"||t.Terminal||t.StartInvalidated)continue;
    if(t.HasStart&&t.State=="work")Edge(t.Id,1,t.Start,null);
    if(Model.Waiting(t.State))Edge(t.Id,t.State=="approval"?2:4,t.Requested,t.SharedWaitKey);
   }
  }
 }
 internal sealed class MetricEdge {
  internal string Key,Token;
  internal int Bit;
  internal DateTime Start;
  internal string Identity {get{return Key+"|"+Bit+"|"+Start.Ticks+"|"+Token;}}
 }

 // One sample per owner per new scan. Compare only a previously PAINTED,
 // stable, in-scope counter with a later independent official observation.
 // Never compare with the display computed from that observation.
 internal sealed class ReliabilityEvidence {
  readonly ReliabilityBook book;
  readonly List<ReliabilityFrame> trail=new List<ReliabilityFrame>();
  readonly Dictionary<string,MetricEdge> pending=new Dictionary<string,MetricEdge>();
  readonly HashSet<string> seenEdges=new HashSet<string>();
  HashSet<string> previous;
  DateTime lastStamp,lastCoverage,lastFrame,baseline,startedUtc;
  internal DateTime Stamp {get{return lastStamp;}}
  internal ReliabilityEvidence(ReliabilityBook stats){book=stats;}
  static bool Fresh(DateTime later,DateTime earlier,int ms){
   return earlier!=DateTime.MinValue&&later>=earlier&&(later-earlier).TotalMilliseconds<=ms;
  }
  internal void Break(){
   foreach(var p in pending.Values)book.Delay(lastFrame,p.Bit==1?0:1,null);
   trail.Clear();pending.Clear();seenEdges.Clear();previous=null;
   baseline=lastFrame=DateTime.MinValue;
  }
  internal void Accept(ReliabilityFrame f){
   if(!book.Enabled)return;
   var at=f.Time;var s=f.Source;
   if(lastFrame!=DateTime.MinValue&&!Fresh(at,lastFrame,3500)){
    Break();book.Skip(at);
   }
   if(lastFrame==DateTime.MinValue)baseline=at;
   if(startedUtc==DateTime.MinValue)startedUtc=at;
   bool valid=s!=null&&!s.Overflow&&Fresh(at,s.At,4500);
   bool warming=s==null&&lastCoverage==DateTime.MinValue&&Fresh(at,baseline,5000);
   if(!warming&&(lastCoverage==DateTime.MinValue||at<lastCoverage||(at-lastCoverage).TotalMinutes>=1)){
    lastCoverage=at;
    if(s!=null&&s.Overflow)book.Skip(at);
    else book.Coverage(at,!valid||(s.Eligible>0&&s.Raw.Count==0),f.Partial||(valid&&s.Raw.Count>0&&s.Raw.Count<s.Eligible),
     s==null||!Fresh(at,s.Stamp,600000));
   }
   if(s!=null&&s.Stamp>lastStamp&&s.Stamp<=at){
    bool timely=valid&&!f.Overflow&&Fresh(at,s.Stamp,3500)&&Fresh(s.At,s.Stamp,3000);
    if(s.Overflow){previous=null;}
    else{
     // AG1 includes the scan start, not the creation date. A first sighting
     // is countable but its discovery latency has an unknown starting point.
     if(previous!=null&&Fresh(s.Stamp,lastStamp,600000))
      foreach(string k in s.Listed.Keys)if(!previous.Contains(k))book.Listing(at,null);
     previous=new HashSet<string>(s.Listed.Keys);
     // Do not score a cached pre-launch directory as an observation.
     if(s.Stamp>startedUtc)Audit(f,timely);
    }
    lastStamp=s.Stamp;
   }
   if(f.Overflow||(s!=null&&s.Overflow)){Break();if(f.Overflow&&(s==null||!s.Overflow))book.Skip(at);return;}
   Delivery(f);
   trail.RemoveAll(x=>!Fresh(at,x.Time,8500));
   if(trail.Count>=48)trail.RemoveAt(0);
   trail.Add(f);lastFrame=at;
  }
  void Audit(ReliabilityFrame incoming,bool timely){
   var scan=incoming.Source;var start=scan.Stamp;
   var before=trail.LastOrDefault(x=>x.Time<start);
   var stable=trail.LastOrDefault(x=>x.Time<=start.AddMilliseconds(-1200));
   bool aligned=timely&&incoming.Visible&&incoming.Counts&&before!=null&&stable!=null&&
    Fresh(start,before.Time,1700)&&Fresh(start,stable.Time,3000)&&Fresh(incoming.Time,trail.Last().Time,2000);
   foreach(var item in scan.Listed){
    string id=item.Key;int truth=item.Value,raw=-1;
    bool independent=aligned&&truth>=0&&scan.Raw.TryGetValue(id,out raw)&&!incoming.Missing.Contains(id);
    int prior=before==null?0:before.Bits(id);
    // A state transition in the scan interval, a detached/ambiguous row,
    // a still-authoritative prior snapshot or a masked display censors it.
    if(independent)foreach(var held in trail){
     if(held.Time<stable.Time)continue;
     int v;var src=held.Source;
     if(!held.Counts||!held.Visible||held.Missing.Contains(id)||src==null||
        src.Stamp>=start||Fresh(held.Time,src.Stamp,5000)||!Fresh(held.Time,src.At,3000)||
        !src.Raw.TryGetValue(id,out v)||v!=raw||held.Bits(id)!=prior){
      independent=false;break;
     }
    }
    if(independent&&incoming.Events.Any(e=>e.Key==id&&e.Start>=stable.Time&&e.Start<=incoming.Time))
     independent=false;
    book.Check(incoming.Time,0,(prior&1)!=0,truth==1,independent);
    book.Check(incoming.Time,1,(prior&6)!=0,(truth&6)!=0,independent);
    // The official directory carries no independent result-read evidence.
    // Never claim correct delivery merely because the same receipt was read twice.
    book.Check(incoming.Time,2,(prior&8)!=0,null,false);
   }
  }
  void Delivery(ReliabilityFrame f){
   var at=f.Time;
   var present=new HashSet<string>();
   foreach(var e in f.Events){
    if(e.Start<=baseline)continue;
    string key=e.Identity;present.Add(key);
    if(!seenEdges.Add(key))continue;
    int lag=e.Bit==1?0:1;
    var first=trail.LastOrDefault(p=>p.Time<e.Start);
    if(first==null||!Fresh(at,e.Start,120000)||!Fresh(e.Start,first.Time,2500)||
       !first.Counts||first.Missing.Contains(e.Key)||(first.Bits(e.Key)&e.Bit)!=0||
       trail.Any(t=>t.Time>=e.Start&&(!t.Counts||t.Missing.Contains(e.Key)||(t.Bits(e.Key)&e.Bit)!=0))){
     book.Delay(at,lag,null);continue;
    }
    pending[key]=e;
   }
   foreach(var pair in pending.ToArray()){
    var e=pair.Value;
    bool direct=f.Visible&&f.CardKey==e.Key&&f.CardBit==e.Bit;
    bool ok=present.Contains(pair.Key)&&f.Visible&&!f.Missing.Contains(e.Key)&&Fresh(at,e.Start,120000);
    // Subsequent receipts in the same owner can leave the displayed state
    // unchanged. Never credit one unchanged badge for two deliveries.
    if(ok&&f.Events.Any(x=>x!=null&&x.Key==e.Key&&x.Bit==e.Bit&&x.Identity!=pair.Key))ok=false;
    var from=trail.LastOrDefault(p=>p.Time<e.Start);
    bool raised=from!=null&&(e.Bit==1?f.Workers>from.Workers:
     (from.Bits(e.Key)&14)==0&&f.Alerts>from.Alerts);
    // No visible edge when two sessions swap or two alerts share one count.
    // One per-session alert badge cannot identify two different events.
    // A directly drawn matching card may still identify its own class.
    int alerts=f.Bits(e.Key)&14;
    bool distinct=e.Bit==1||(alerts==e.Bit&&!f.Events.Any(x=>x.Key==e.Key&&(x.Bit&14)!=0&&x.Identity!=pair.Key));
    bool appears=ok&&(direct||(distinct&&raised&&f.Counts&&(f.Bits(e.Key)&e.Bit)!=0));
    if(!appears&&(f.Bits(e.Key)&e.Bit)!=0)ok=false;
    if(!appears&&ok&&f.Counts)continue;
    book.Delay(at,e.Bit==1?0:1,appears?(int?)Math.Round((at-e.Start).TotalMilliseconds):null);
    pending.Remove(pair.Key);
   }
   // Bound replay suppression to a continuous observation window.
   if(seenEdges.Count>4096){Break();book.Skip(at);baseline=at;}
  }
 }
}
