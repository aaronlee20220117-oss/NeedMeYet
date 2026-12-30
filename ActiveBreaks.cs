using System;
using System.IO;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace AgentGlance {
 // No date, session, account, input value or idle history is persisted.
 enum Nudge { None, Move, Water }

 sealed class ActiveBreaks {
  internal sealed class Cycle {
   internal bool Enabled=true;
   internal int Minutes;
   internal long Elapsed;
   internal bool Due;
   internal Cycle(int minutes){Minutes=minutes;}
   internal long Period {get{return Minutes*60000L;}}
   internal void Add(long ms){
    if(!Enabled||Due)return;
    Elapsed+=ms;
    if(Elapsed>=Period){Elapsed=Period;Due=true;}
   }
   internal void Reset(){Elapsed=0;Due=false;}
  }
  internal static readonly int[] MoveChoices={20,30,45,60},WaterChoices={30,45,60,90,120},IdleChoices={2,5,10,15};
  internal readonly Cycle Move=new Cycle(30),Water=new Cycle(60);
  internal int IdleMinutes {get;private set;}
  internal Nudge Showing {get;private set;}
  internal bool Active {get;private set;}
  internal bool SaveFailed {get;private set;}
  internal bool Enabled {get{return Move.Enabled||Water.Enabled;}}
  internal const int ShowMs=18000;
  long remaining;
  bool sampled;
  long lastAwake;
  uint lastUptime;
  readonly string path;

  internal ActiveBreaks(string directory){
   IdleMinutes=5;
   if(String.IsNullOrEmpty(directory))return;
   path=Path.Combine(directory,"breaks-v1.pref");
   try{
    if(!File.Exists(path)||new FileInfo(path).Length>160)return;
    string[] fields=File.ReadAllText(path).Trim().Split(' ');
    if(fields.Length!=8||fields[0]!="1")return;
    int[] v=new int[8];
    for(int i=1;i<8;i++)if(!Int32.TryParse(fields[i],NumberStyles.None,CultureInfo.InvariantCulture,out v[i]))return;
    if(v[1]>1||v[4]>1||Array.IndexOf(MoveChoices,v[2])<0||Array.IndexOf(WaterChoices,v[5])<0||
       Array.IndexOf(IdleChoices,v[7])<0||v[3]>=v[2]*60000||v[6]>=v[5]*60000)return;
    Move.Enabled=v[1]==1;Move.Minutes=v[2];Move.Elapsed=Move.Enabled?v[3]:0;
    Water.Enabled=v[4]==1;Water.Minutes=v[5];Water.Elapsed=Water.Enabled?v[6]:0;
    IdleMinutes=v[7];
   }catch(IOException){}catch(UnauthorizedAccessException){}
  }
  internal void Save(){
   if(path==null)return;
   string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{
    // The file is a single replaceable checkpoint. A deferred banner is
    // never converted into a backlog of missed notifications on launch.
    string value=String.Format(CultureInfo.InvariantCulture,"1 {0} {1} {2} {3} {4} {5} {6}",
      Move.Enabled?1:0,Move.Minutes,Move.Due?0:Move.Elapsed,
      Water.Enabled?1:0,Water.Minutes,Water.Due?0:Water.Elapsed,IdleMinutes);
    File.WriteAllText(temp,value,Encoding.ASCII);
    if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
    SaveFailed=false;
   }catch(IOException){SaveFailed=true;}catch(UnauthorizedAccessException){SaveFailed=true;}
   finally{try{if(File.Exists(temp))File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
  }
  internal void Set(Nudge type,bool enabled,int minutes){
   if(type==Nudge.None){
    if(Array.IndexOf(IdleChoices,minutes)<0)throw new ArgumentOutOfRangeException("minutes");
    IdleMinutes=minutes;Save();return;
   }
   if(Array.IndexOf(type==Nudge.Move?MoveChoices:WaterChoices,minutes)<0)throw new ArgumentOutOfRangeException("minutes");
   var c=type==Nudge.Move?Move:Water;
   if(c.Enabled!=enabled||c.Minutes!=minutes){
    bool wasEnabled=Enabled;
    c.Enabled=enabled;c.Minutes=minutes;c.Reset();
    if(Showing==type)Dismiss();
    if(!wasEnabled||!Enabled)Pause();
   }
   Save();
  }
  internal void Dismiss(){Showing=Nudge.None;remaining=0;}
  internal void Pause(){
   sampled=Active=false;Dismiss();
   // Preserve partial progress, never queue an old, already due nudge
   // for the user's return from an idle, locked or suspended interval.
   if(Move.Due)Move.Reset();
   if(Water.Due)Water.Reset();
  }
  internal void Sample(uint uptime,long awakeMs,uint idleMs,bool available,bool canPresent){
   // Uptime includes sleep. Unbiased interrupt time excludes sleep. Both
   // must describe one short, continuous sampling interval.
   if(!Enabled||!available||idleMs>=IdleMinutes*60000u){Pause();return;}
   long dt=awakeMs-lastAwake;
   uint span=unchecked(uptime-lastUptime);
   bool continuous=sampled&&dt>=0&&dt<=5000&&span<=5000&&Math.Abs(dt-(long)span)<=250;
   lastUptime=uptime;lastAwake=awakeMs;sampled=Active=true;
   if(!continuous){Pause();sampled=Active=true;return;}
   Move.Add(dt);Water.Add(dt);
   // A visible nudge may have been preempted for an entire period.
   // One category must never occupy both the visible and deferred slots.
   if(Showing!=Nudge.None){
    var current=Showing==Nudge.Move?Move:Water;
    if(current.Due){
     if(canPresent)current.Reset();else Dismiss();
    }
   }
   if(Showing!=Nudge.None&&canPresent){
    remaining-=dt;
    if(remaining<=0)Dismiss();
   }
   if(!canPresent||Showing!=Nudge.None)return;
   if(Move.Due)Showing=Nudge.Move;
   else if(Water.Due)Showing=Nudge.Water;
   if(Showing!=Nudge.None){
    (Showing==Nudge.Move?Move:Water).Reset();remaining=ShowMs;
   }
  }
 }

 // Only public Windows presence signals. No keyboard hook, foreground
 // window, process enumeration, screen capture or personal activity log.
 static class Presence {
  [StructLayout(LayoutKind.Sequential)] struct LastInput {internal uint Size,Tick;}
  [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);
  [DllImport("kernel32.dll")] static extern bool QueryUnbiasedInterruptTime(out ulong time);
  [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags,bool inherit,uint access);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetUserObjectInformation(IntPtr handle,int index,StringBuilder value,int bytes,out int needed);
  [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr handle);
  [DllImport("wtsapi32.dll",CharSet=CharSet.Unicode)] static extern bool WTSQuerySessionInformation(IntPtr server,int session,int field,out IntPtr data,out int size);
  [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr data);
  [DllImport("wtsapi32.dll")] internal static extern bool WTSRegisterSessionNotification(IntPtr window,int mode);
  [DllImport("wtsapi32.dll")] internal static extern bool WTSUnRegisterSessionNotification(IntPtr window);
  static bool Unlocked(){
   IntPtr value;int size;
   // WTS_CURRENT_SESSION, WTSConnectState. Do not request user details.
   if(!WTSQuerySessionInformation(IntPtr.Zero,-1,8,out value,out size))return false;
   try{if(size<4||value==IntPtr.Zero||Marshal.ReadInt32(value)!=0)return false;}
   finally{WTSFreeMemory(value);}
   // Exclude a secure/locked input desktop, including startup while
   // already locked. Read only the name of the desktop, never its contents.
   var desk=OpenInputDesktop(0,false,1);
   if(desk==IntPtr.Zero)return false;
   try{
    var name=new StringBuilder(32);
    return GetUserObjectInformation(desk,2,name,64,out size)&&String.Equals(name.ToString(),"Default",StringComparison.OrdinalIgnoreCase);
   }finally{CloseDesktop(desk);}
  }
  internal static bool Read(out uint uptime,out long awake,out uint idle){
   uptime=idle=0;awake=0;
   try{
    ulong time;var info=new LastInput{Size=8};
    if(!Unlocked()||!QueryUnbiasedInterruptTime(out time)||!GetLastInputInfo(ref info))return false;
    uptime=unchecked((uint)Environment.TickCount);idle=unchecked(uptime-info.Tick);
    awake=(long)(time/10000);return true;
   }catch(EntryPointNotFoundException){return false;}catch(DllNotFoundException){return false;}
  }
 }
}
