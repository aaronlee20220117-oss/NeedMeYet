using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace AgentGlance {
 // A single short-lived queue drain. No timer, network, UI automation, file
 // watcher, database reader, or dependency from monitoring back into metrics.
 internal sealed class ReliabilityMonitor : IDisposable {
  readonly object gate=new object();
  readonly Queue<Action> jobs=new Queue<Action>();
  readonly string file;
  readonly Func<DateTime> clock;
  bool busy,closing,firstRecord;
  volatile bool accepting,loading=true,fault,damaged,unsaved;
  int skipped;
  FileStream owner;
  ReliabilityBook book;
  ReliabilityEvidence evidence;
  volatile ReliabilityReport day,week;
  DateTime lastWrite,lastTrim;
  long stamp;
  internal bool Collecting {get{return accepting&&!loading;}}
  internal bool Busy {get{lock(gate)return busy;}}
  internal ReliabilityMonitor(string directory,Func<DateTime> utc=null){
   file=Path.Combine(directory,"stability-v1.bin");
   clock=utc??(()=>DateTime.UtcNow);
   Send(Load,true);
  }
  void Send(Action job,bool control=false){
   lock(gate){
    if(closing)return;
    if(!control&&jobs.Count>=12)return;
    jobs.Enqueue(job);
    if(!busy){
     busy=true;
     if(!ThreadPool.QueueUserWorkItem(Drain)){busy=false;fault=true;jobs.Clear();loading=false;accepting=false;}
    }
   }
  }
  void Drain(object unused){
   while(true){
    Action job;
    lock(gate){if(jobs.Count==0){busy=false;Monitor.PulseAll(gate);return;}job=jobs.Dequeue();}
    try{job();}catch(Exception){fault=true;accepting=false;loading=false;}
   }
  }
  static bool Link(string path){return (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;}
  void Load(){
   var now=clock();
   book=new ReliabilityBook();
   try{
    if(Link(Path.GetDirectoryName(file)))throw new InvalidDataException();
    owner=new FileStream(file+".lock",FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose);
    firstRecord=!File.Exists(file);
    if(!firstRecord){
     if(Link(file))throw new InvalidDataException();
     using(var fs=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
      if(fs.Length>ReliabilityBook.MaxBytes)throw new InvalidDataException();
      using(var r=new BinaryReader(fs))book=ReliabilityBook.Decode(r.ReadBytes((int)fs.Length),now);
     }
    }
   }catch(Exception){fault=true;damaged=owner!=null;book.Enabled=false;}
   evidence=new ReliabilityEvidence(book);
   lastWrite=lastTrim=now;
   if(book.Dirty)Save(now);
   Publish(now);accepting=book.Enabled;loading=false;
  }
  bool Due(DateTime now){
   const long period=5*TimeSpan.TicksPerMinute;
   return now<lastWrite||now.Ticks/period!=lastWrite.Ticks/period;
  }
  bool Save(DateTime now){
   lastWrite=now;
   if(!book.Dirty||owner==null)return !book.Dirty;
   firstRecord=false;
   string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
   bool own=false;
   try{
    if(Link(Path.GetDirectoryName(file)))throw new InvalidDataException();
    long revision=book.Revision;
    var data=book.Encode();
    if(revision!=book.Revision)Publish(now);
    if(File.Exists(file)&&(Link(file)||new FileInfo(file).Length+data.Length>ReliabilityBook.MaxBytes))throw new InvalidDataException();
    using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
     own=true;fs.Write(data,0,data.Length);fs.Flush(true);
    }
    if(File.Exists(file)){
     if(Link(file))throw new InvalidDataException();
     File.Replace(tmp,file,null);
    }else File.Move(tmp,file);
    own=false;fault=unsaved=false;book.Dirty=false;return true;
   }catch(Exception){fault=unsaved=true;return false;}
   finally{if(own)try{File.Delete(tmp);}catch(Exception){fault=true;}}
  }
  void Publish(DateTime now){
   day=book.Report(now,24);week=book.Report(now,168);
  }
  internal ReliabilityReport Read(int hours){
   var r=(hours==168?week:day);
   var copy=r==null?new ReliabilityReport{Hours=hours}:r.Copy();
   copy.Fault=fault;copy.Loading=loading;
   copy.ReadOnly=!loading&&owner==null;copy.ResetRequired=damaged;copy.Unsaved=unsaved;
   long ticks=Interlocked.Read(ref stamp),diff=clock().Ticks-ticks;
   copy.AgeSeconds=ticks>0&&diff>=0?diff/TimeSpan.TicksPerSecond:-1;
   return copy;
  }
  internal void Push(ReliabilityFrame frame){
   if(frame==null)return;
   lock(gate){
    if(!Collecting||closing)return;
    if(jobs.Count>=12){if(skipped<Int32.MaxValue)skipped++;return;}
    // Attach the loss to the next admitted observation, never a frame
    // already queued before the interruption.
    int lost=skipped;skipped=0;
    Send(()=>Record(frame,lost));
   }
  }
  void Record(ReliabilityFrame frame,int lost){
    if(!book.Enabled)return;
    var now=frame.Time;
    long prior=book.Revision;
    if(lost>0){evidence.Break();book.Skip(now,lost);}
    evidence.Accept(frame);
    Interlocked.Exchange(ref stamp,evidence.Stamp.Ticks);
    if(now<lastTrim||now-lastTrim>=TimeSpan.FromMinutes(1)){
     book.Trim(now);lastTrim=now;Publish(now);
    }else if(prior!=book.Revision)Publish(now);
    // Commit the first genuine observation once on a new install.
    if((firstRecord&&book.Dirty)||Due(now))Save(now);
  }
  // Also perform retention while paused, using only the host's existing tick.
  long nextSweep;
  internal void Sweep(DateTime at){
   if(loading||at.Ticks<nextSweep&&nextSweep-at.Ticks<=TimeSpan.TicksPerMinute)return;
   nextSweep=at.Ticks+TimeSpan.TicksPerMinute;
   Send(()=>{book.Trim(at);Publish(at);if(book.Dirty&&Due(at))Save(at);});
  }
  void Set(bool? enabled){
   if(loading||owner==null||(damaged&&enabled.HasValue))return;
   accepting=false;loading=true;
   int lost;lock(gate){lost=skipped;skipped=0;}
   Send(()=>{
    var now=clock();
    var prior=book;
    if(enabled.HasValue){
     evidence.Break();book.Skip(now,lost);
     book.Enabled=enabled.Value;
    }else book=new ReliabilityBook{Enabled=book.Enabled};
    book.Dirty=true;book.Trim(now);
    if(Save(now))damaged=false;
    else{
     // A failed clear must keep the prior aggregates, and a failed
     // preference change cannot claim that a new mode was persisted.
     book=prior;book.Enabled=false;
    }
    evidence=new ReliabilityEvidence(book);
    Interlocked.Exchange(ref stamp,0);
    Publish(now);accepting=book.Enabled;loading=false;
   },true);
  }
  internal void Enable(bool value){Set(value);}
  internal void Clear(){Set(null);}
  public void Dispose(){
   lock(gate){
    if(closing)return;
    accepting=false;
    Send(()=>{
     try{accepting=false;if(book!=null){evidence.Break();book.Skip(clock(),skipped);book.Trim(clock());Save(clock());}}
     finally{if(owner!=null){owner.Dispose();owner=null;}}
    },true);
    closing=true;
    // Bound shutdown, including a just-confirmed pause or clear operation.
    if(busy)Monitor.Wait(gate,350);
   }
  }
 }

 partial class MainWindow {
  internal ReliabilityMonitor metrics;
  ReliabilityPage metricsPage;
  bool priorActions,priorVisible;
  void StartMetrics(string directory){
   if(linked==null)return;
   try{metrics=new ReliabilityMonitor(directory);}catch(Exception){metrics=null;}
  }
  void StopMetrics(){
   try{
    box.MetricPaint=null;box.MetricRows=null;
    if(metricsPage!=null)metricsPage.Dispose();
    if(metrics!=null)metrics.Dispose();
   }catch(Exception){}
  }
  void BeginMetrics(bool refresh,bool changed){
   if(metrics==null)return;
   try{
    var utc=DateTime.UtcNow;
    if(refresh)metrics.Sweep(utc);
    bool enabled=metrics.Collecting;
    if(linked!=null)linked.CaptureReliability=enabled;
    bool visible=Visible&&WindowState!=FormWindowState.Minimized;
    if(!enabled){box.MetricRows=null;box.MetricPaint=null;return;}
    if(!refresh&&!changed&&expanded==priorActions&&visible==priorVisible)return;
    priorVisible=visible;priorActions=expanded;
    box.MetricRows=new ReliabilityFrame{Source=model.MetricSource};
   }catch(Exception){box.MetricRows=null;}
  }
  void EndMetrics(DateTime now){
   var f=box.MetricRows;if(f==null)return;
   box.MetricRows=null;
   try{
    f.Bind(model,box,priorVisible,now);
    box.MetricPaint=null;
    Action submit=()=>{f.Time=DateTime.UtcNow;metrics.Push(f);};
    if(f.Visible)box.MetricPaint=submit;
    else submit();
   }catch(Exception){}
  }
  internal ReliabilityPage CreateReliabilityPage(){
   return new ReliabilityPage(metrics.Read,metrics.Enable,metrics.Clear);
  }
  void ShowReliability(){
   if(metrics==null)return;
   try{
    if(metricsPage==null||metricsPage.IsDisposed){
     metricsPage=CreateReliabilityPage();
     if(!offlinePreview)metricsPage.Show(page!=null&&!page.IsDisposed?(Form)page:this);
    }else{metricsPage.Reload();if(!offlinePreview)metricsPage.Activate();}
   }catch(Exception){
    // An unavailable settings view must not terminate the LIVE window.
    if(metricsPage!=null)try{metricsPage.Dispose();}catch(Exception){}
    metricsPage=null;
   }
  }
 }
 partial class Box {
  internal Action MetricPaint;
  internal ReliabilityFrame MetricRows;
  internal void MetricsPainted(){
   var action=MetricPaint;MetricPaint=null;
   if(action!=null)try{action();}catch(Exception){}
  }
 }
}
