using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace AgentGlance {
 partial class MainWindow {
  internal ActiveBreaks breaks;
  IntPtr subscribed;
  uint presenceTick;
  bool haveSample,locked,disconnected;

  void RegisterPresence(){
   if(!started||breaks==null||!IsHandleCreated||subscribed!=IntPtr.Zero)return;
   try{if(Presence.WTSRegisterSessionNotification(Handle,0))subscribed=Handle;}
   catch(EntryPointNotFoundException){}catch(DllNotFoundException){}
  }
  void UnregisterPresence(){
   if(subscribed!=IntPtr.Zero){Presence.WTSUnRegisterSessionNotification(subscribed);subscribed=IntPtr.Zero;}
  }
  protected override void OnHandleCreated(EventArgs e){
   base.OnHandleCreated(e);RegisterPresence();
  }
  protected override void OnHandleDestroyed(EventArgs e){
   UnregisterPresence();base.OnHandleDestroyed(e);
  }
  void StopBreaks(){
   UnregisterPresence();
   if(started&&breaks!=null)breaks.Save();
  }
  void PresenceMessage(int message,int code){
   if(breaks==null||!started)return;
   if(message==0x16){if(code!=0)breaks.Save();return;} // WM_ENDSESSION
   if(message==0x02B1){ // WM_WTSSESSION_CHANGE
    if(code==7)locked=true;
    if(code==8)locked=false;
    if(code==2||code==4)disconnected=true;
    if(code==1||code==3)disconnected=false;
   }else if(message!=0x218||(code!=4&&code!=6&&code!=7&&code!=18))return;
   breaks.Pause();haveSample=false;SetBadge(Nudge.None);
  }
  void SetBadge(Nudge value){
   if(box.Banner==value)return;
   box.Banner=value;box.Invalidate();
  }
  internal static bool CanPresentBreak(bool history,bool hover,TaskInfo[] visible){
   return !history&&!hover&&!visible.Any(Model.IsAlert);
  }
  void RefreshBreaks(TaskInfo[] visible){
   if(breaks==null||!started)return;
   if(!breaks.Enabled||locked||disconnected){SetBadge(Nudge.None);return;}
   bool present=Visible&&WindowState!=FormWindowState.Minimized&&!menuOpen&&
     CanPresentBreak(InHistory,box.Hover,visible);
   uint now=unchecked((uint)Environment.TickCount);
   if(!haveSample||unchecked(now-presenceTick)>=950){
    presenceTick=now;haveSample=true;
    uint uptime,idle;long awake;
    bool available=Presence.Read(out uptime,out awake,out idle);
    breaks.Sample(uptime,awake,idle,available,present);
   }
   // An arriving AI card preempts the banner on this very refresh,
   // including between presence samples. Never touch card selection.
   SetBadge(present?breaks.Showing:Nudge.None);
  }

  ToolStripMenuItem BreakList(ContextMenuStrip menu,string label){
   var dropdown=new ToolStripDropDownMenu();
   var topic=new ToolStripMenuItem(label){DropDown=dropdown};
   menu.Disposed+=(s,e)=>dropdown.Dispose();
   return topic;
  }
  void BreakToggle(ToolStripMenuItem list,Nudge type,string label,ActiveBreaks.Cycle cycle){
   var item=new ToolStripMenuItem(label+"  ·  "+cycle.Minutes+" 分钟"){
     Checked=cycle.Enabled,Tag=type,Name="switch"+type,
     AccessibleName=label+"提醒，"+(cycle.Enabled?"已开启":"已关闭")+"，每 "+cycle.Minutes+" 分钟"};
   item.Click+=(s,e)=>{
    breaks.Set(type,!cycle.Enabled,cycle.Minutes);
    if(box.Banner==type)SetBadge(Nudge.None);
   };
   list.DropDownItems.Add(item);
  }
  void BreakChoices(ContextMenuStrip menu,ToolStripMenuItem list,Nudge type,string label,int[] choices,int current){
   var group=BreakList(menu,label);group.Name="period"+type;
   foreach(int choice in choices){
    int value=choice;
    var item=new ToolStripMenuItem(choice+" 分钟"){Checked=choice==current};
    item.Click+=(s,e)=>{
     bool on=type==Nudge.Move?breaks.Move.Enabled:breaks.Water.Enabled;
     breaks.Set(type,on,value);
     if(box.Banner!=breaks.Showing)SetBadge(Nudge.None);
    };
    group.DropDownItems.Add(item);
   }
   list.DropDownItems.Add(group);
   VelvetMenu.Apply((ToolStripDropDownMenu)group.DropDown,layoutDpi);
  }
  void AddBreakMenu(ContextMenuStrip menu){
   var list=BreakList(menu,"生活提醒");
   BreakToggle(list,Nudge.Move,"起来活动",breaks.Move);
   BreakToggle(list,Nudge.Water,"喝点水",breaks.Water);
   list.DropDownItems.Add(new ToolStripSeparator());
   BreakChoices(menu,list,Nudge.Move,"活动间隔",ActiveBreaks.MoveChoices,breaks.Move.Minutes);
   BreakChoices(menu,list,Nudge.Water,"喝水间隔",ActiveBreaks.WaterChoices,breaks.Water.Minutes);
   BreakChoices(menu,list,Nudge.None,"空闲 "+breaks.IdleMinutes+" 分钟后暂停",ActiveBreaks.IdleChoices,breaks.IdleMinutes);
   if(breaks.Showing!=Nudge.None){
    list.DropDownItems.Add(new ToolStripSeparator());
    list.DropDownItems.Add("收起本次提示",null,(s,e)=>{breaks.Dismiss();SetBadge(Nudge.None);});
   }
   if(breaks.SaveFailed)list.DropDownItems.Add(new ToolStripMenuItem("设置未保存，请检查权限"){Enabled=false});
   menu.Items.Add(list);
   VelvetMenu.Apply((ToolStripDropDownMenu)list.DropDown,layoutDpi,184);
  }
 }

 partial class Box {
  internal Nudge Banner;
 }
 static partial class PocketFace {
  internal static void BreakSymbol(Graphics g,Nudge type,float x,float y,float scale){
   var state=At(g,x,y,0,scale);
   g.SmoothingMode=SmoothingMode.AntiAlias;
   if(type==Nudge.Move){
    Badge(g,0,0,1,.88f);
    Spark(g,butter,7,-7,2.7f);
    Stick(g,ink,1.25f,-2,3,0,4);Stick(g,ink,1.25f,0,4,2,3);
   }else{
    using(var p=new GraphicsPath()){
     p.AddBezier(0,-9,-1,-7,-7,-2,-7,1);
     p.AddBezier(-7,1,-7,10,7,10,7,1);
     p.AddBezier(7,1,7,-2,1,-7,0,-9);Fill(g,skyBlue,p);
    }
    Ellipse(g,navy,-2,1,.79f,1.16f);Ellipse(g,navy,2,1,.79f,1.16f);
    Ellipse(g,paper,-1.3f,-3.8f,1.1f,1.3f);
    using(var pen=Stroke(navy,1))g.DrawBezier(pen,-1.4f,3,-.8f,4.8f,.8f,4.8f,1.4f,3);
   }
   g.Restore(state);
  }
  static void BreakBadge(Graphics g,Nudge type){
   bool move=type==Nudge.Move;
   float x=move?129:139;
   using(var pill=Round(x,16,196-x,19,9.5f))Fill(g,move?C(0x312D48):C(0x1E3543),pill);
   BreakSymbol(g,type,x+10,25.5f,.77f);
   Text(g,move?"起来活动":"喝点水",x+19,25.5f,11.8f,move?lilacLight:skyBlue,true,0,196-x-23,"Microsoft YaHei UI");
  }
 }
}
