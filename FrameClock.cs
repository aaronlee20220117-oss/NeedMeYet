using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace AgentGlance {
 // The host UI controls Active. This clock schedules invalidation only.
 // The worker owns its handles and never waits for a UI callback to finish.
 sealed class FrameClock : IDisposable {
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
  static extern SafeWaitHandle CreateWaitableTimerEx(IntPtr sa,string name,uint flags,uint access);
  [DllImport("kernel32.dll")]
  static extern bool SetWaitableTimer(SafeWaitHandle h,ref long due,int period,IntPtr fn,IntPtr arg,bool wake);
  sealed class Deadline : WaitHandle {
   Deadline(SafeWaitHandle h){SafeWaitHandle=h;}
   internal static Deadline Open(){
    try{
     // Per-handle high resolution on supported Windows versions, then a
     // standard one-shot timer. Never change global timer resolution.
     foreach(uint flags in new uint[]{2,0}){
      var h=CreateWaitableTimerEx(IntPtr.Zero,null,flags,0x100002);
      if(!h.IsInvalid)return new Deadline(h);
      h.Dispose();
     }
    }catch(EntryPointNotFoundException){}catch(DllNotFoundException){}
    return null;
   }
   internal bool Arm(long delay){
    long due=-delay;
    return SetWaitableTimer(SafeWaitHandle,ref due,0,IntPtr.Zero,IntPtr.Zero,false);
   }
  }
  readonly object gate=new object();
  readonly AutoResetEvent changed;
  readonly Control host;
  readonly Action paint;
  readonly int hz;
  volatile bool enabled,stopped;
  int queued;
  public FrameClock(Control host,Action paintFrame,int frequency){
   if(host==null)throw new ArgumentNullException("host");
   if(paintFrame==null)throw new ArgumentNullException("paintFrame");
   if(frequency<1||frequency>1000)throw new ArgumentOutOfRangeException("frequency");
   this.host=host;paint=paintFrame;hz=frequency;
   changed=new AutoResetEvent(false);
   try{new Thread(Run){IsBackground=true,Name="AgentGlance animation"}.Start();}
   catch{changed.Dispose();throw;}
  }
  public bool Active {
   get{return enabled;}
   set{lock(gate){
    if(stopped||enabled==value)return;
    enabled=value;
    changed.Set();
   }}
  }
  void Deliver(){
   try{if(enabled&&!stopped&&!host.IsDisposed&&host.IsHandleCreated)paint();}
   finally{Interlocked.Exchange(ref queued,0);}
  }
  void Run(){
   try{
    using(var timer=Deadline.Open()){
     var waits=timer==null?null:new WaitHandle[]{changed,timer};
     MethodInvoker deliver=Deliver;
     var watch=new Stopwatch();
     while(!stopped){
      if(!enabled){changed.WaitOne();continue;}
      watch.Restart();
      long tick=1;
      while(enabled&&!stopped){
       long delay=Math.Max(1,tick*TimeSpan.TicksPerSecond/hz-watch.Elapsed.Ticks);
       if(timer!=null&&timer.Arm(delay)){
        if(WaitHandle.WaitAny(waits)==0)break;
       }else if(changed.WaitOne((int)((delay+9999)/10000)))break;
       if(!enabled||stopped)break;
       if(host.IsDisposed)return;
       if(host.IsHandleCreated&&Interlocked.CompareExchange(ref queued,1,0)==0){
        try{host.BeginInvoke(deliver);}
        catch(InvalidOperationException){
         // Handles can be recreated while a frame is being posted.
         Interlocked.Exchange(ref queued,0);
         if(host.IsDisposed)return;
        }
       }
       // Skip missed frames after sleep, a long paint or a busy UI thread.
       tick=Math.Max(tick+1,watch.Elapsed.Ticks*hz/TimeSpan.TicksPerSecond+1);
      }
     }
    }
   }finally{lock(gate){enabled=false;stopped=true;changed.Dispose();}}
  }
  public void Dispose(){
   // Never Join here. BeginInvoke may be acquiring a control lock on shutdown.
   lock(gate){
    if(stopped)return;
    enabled=false;stopped=true;changed.Set();
   }
  }
 }
}
