using System;
using System.Runtime.InteropServices;

namespace AgentGlance {
 static class Scenes {
  internal static readonly string[] Work={"状态文字","萤火虫","Agent 天气","推箱子"};
  internal const int ClockId=0,GardenId=1,SkyId=2,LavaId=3,RainId=4,FlowerId=5;
  internal static readonly string[] Idle={"时钟","花园","天空","熔岩灯","代码雨","小花待机"};
 }
 // GetSystemTimes includes idle time in kernel. Never display an invented
 // load, a stale reading from a different scene, or an invalid delta.
 sealed class CpuSample {
  [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
  long lastIdle,lastKernel,lastUser;
  int tick;
  bool ready;
  internal int? Value {get;private set;}
  internal void Reset(){ready=false;Value=null;}
  internal void Observe(long idle,long kernel,long user){
   long i=idle-lastIdle,k=kernel-lastKernel,u=user-lastUser;
   Value=null;
   if(ready&&k>=0&&u>=0&&k+u>0&&i>=0&&i<=k)
    Value=(int)Math.Round(100.0*(k+u-i)/(k+u));
   lastIdle=idle;lastKernel=kernel;lastUser=user;ready=true;
  }
  internal void Poll(){
   int now=Environment.TickCount;
   if(ready&&unchecked((uint)(now-tick))<1000)return;
   if(ready&&unchecked((uint)(now-tick))>5000)Reset();
   tick=now;
   long idle,kernel,user;
   try{
    if(GetSystemTimes(out idle,out kernel,out user))Observe(idle,kernel,user);
    else Reset();
   }catch(EntryPointNotFoundException){Reset();}
    catch(DllNotFoundException){Reset();}
  }
 }
 partial class Box {
  internal int Subagents,Stops;
  internal int Lights {get{return TaskCount;}}
  readonly CpuSample cpu=new CpuSample();
  internal void UpdateCpu(bool active){if(active)cpu.Poll();else cpu.Reset();}
  internal string LoadLabel {get{return "CPU  "+(cpu.Value.HasValue?cpu.Value.Value+"%":"—");}}
  internal static double Daylight(DateTime now){
   return Math.Min(1,Math.Max(0,.5+.5*(6-Math.Abs(12-now.TimeOfDay.TotalHours))));
  }
 }
}

