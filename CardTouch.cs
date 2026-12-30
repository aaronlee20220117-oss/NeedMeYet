using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace AgentGlance {
 // Capture a session and an individual request/receipt, never a list index.
 // A normal tool-progress redraw can replace TaskInfo without switching cards.
 internal sealed class CardTap {
  internal string Key,State,Event,Name;
  internal DateTime Start;
  internal Point Origin;
  internal int Side;
  internal CardRoute Target;
  internal bool Moved(Point point){
   var drag=SystemInformation.DragSize;
   return Math.Abs(point.X-Origin.X)>Math.Max(5,drag.Width/2)||
          Math.Abs(point.Y-Origin.Y)>Math.Max(5,drag.Height/2);
  }
  internal static string Identity(TaskInfo task){
   return task.Unread?task.ResultId:Model.Waiting(task.State)?Model.Key(task):null;
  }
  internal bool Same(Box box){
   var task=box.Task;
   return task!=null&&task.Source=="Codex"&&!box.History&&!box.Demo&&box.Width==Side&&
    task.Id==Key&&State==task.State&&Start==task.Start&&Event==Identity(task)&&
    Name==box.LiveTitle;
  }
 }
 static partial class PocketFace {
  // Click-only feedback over the illustration. Do not cover the status,
  // title, counts or controls, activate a popup or create a hover window.
  internal static void RouteNote(Graphics g,int side,string text){
   string top="暂时无法核实",bottom="未打开会话";
   if(text==CardRoute.CloudStale){top="名单已过期";bottom="同步后再试";}
   else if(text==CardRoute.NoHandler){top="本机链接";bottom="暂不可用";}
   else if(text!=CardRoute.Unavailable){top="未能确认";bottom="是否已打开";}
   var state=g.Save();
   try{
    g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
    g.ScaleTransform(side/240f,side/240f);
    using(var p=Round(142,68,87,46,10))using(var edge=new Pen(line,1)){
     Fill(g,C(0x26252F),p);g.DrawPath(edge,p);
    }
    Text(g,top,185.5f,82,11.6f,paper,true,1,77,"Microsoft YaHei UI");
    Text(g,bottom,185.5f,100,11.3f,paper,false,1,77,"Microsoft YaHei UI");
   }finally{g.Restore(state);}
  }
 }
 partial class Box {
  CardTap noteFor;
  readonly System.Diagnostics.Stopwatch noteClock=new System.Diagnostics.Stopwatch();
  internal string RouteMessage {get;private set;}
  internal void ResetRouteNote(){
   if(noteFor==null)return;
   noteFor=null;RouteMessage=null;noteClock.Reset();Invalidate();
  }
  internal void SetRouteNote(CardTap tap,string message){
   if(String.IsNullOrEmpty(message)||!tap.Same(this))return;
   noteFor=tap;RouteMessage=message;noteClock.Restart();Invalidate();
  }
  internal void CheckRouteNote(){
   if(noteFor!=null&&(!noteFor.Same(this)||noteClock.ElapsedMilliseconds>=3000))ResetRouteNote();
  }
  internal void PaintRouteNote(Graphics g){
   if(noteFor!=null&&noteFor.Same(this))PocketFace.RouteNote(g,Width,RouteMessage);
  }
  // Never route a tap using a model that advanced before its WM_PAINT.
  // Repainting just the animated illustration cannot replace the title.
  string paintedId,paintedName,paintedState,paintedResult;
  DateTime paintedStart;
  int paintedSide;
  internal void RememberCard(Rectangle clip){
   if(!clip.Contains(new Rectangle(Width/10,Height*5/8,Width*8/10,Height/6)))return;
   paintedId=Task==null||History||Demo?null:Task.Id;
   if(paintedId==null)return;
   paintedSide=Width;paintedName=LiveTitle;paintedState=Task.State;
   paintedStart=Task.Start;paintedResult=CardTap.Identity(Task);
  }
  internal bool PaintedCard(){
   return Task!=null&&paintedId!=null&&Task.Id==paintedId&&LiveTitle==paintedName&&
    paintedSide==Width&&paintedState==Task.State&&paintedStart==Task.Start&&paintedResult==CardTap.Identity(Task);
  }
 }
 partial class MainWindow {
  const int CardContent=6;
  readonly PanelButton fold=new PanelButton();
  CardTap down;
  int epoch,foldEpoch=-1;
  int sending;

  Func<string,CardRoute> routeFor;
  CardDispatch dispatch;
  internal void SetupCardNavigation(string directory,string index){
   if(linked==null||directory==null||index==null)return;
   var home=Path.GetDirectoryName(index);
   routeFor=key=>linked.CurrentRoute(key,DateTime.Now);
   dispatch=new CardDispatch{Validate=(target,name)=>target.Verify(directory,home,name)};
  }
  void SetupFold(){
   AddButton(fold,"返回",()=>{
    bool allow=foldEpoch<0||foldEpoch==epoch;foldEpoch=-1;
    if(allow&&!InHistory&&expanded){CancelCardTap();expanded=false;RefreshBox();}
   });
   fold.Name="foldActions";fold.AccessibleName="收起操作栏，返回当前任务";
   fold.MouseDown+=(s,e)=>{CancelCardTap();foldEpoch=epoch;};
   fold.KeyDown+=(s,e)=>foldEpoch=epoch;

   Deactivate+=(s,e)=>CancelCardTap();
   box.MouseCaptureChanged+=(s,e)=>{
    if(!box.Capture&&pressed==CardContent){pressed=-1;down=null;}
   };
  }
  void ArrangeActions(int n){
   // The old child count occupied x=155..209. No part of that target may
   // turn into NEXT or MARK READ on the second tap. History keeps its BACK.
   bool two=InHistory;
   int y=n*(two?199:197)/240,h=n*(two?30:34)/240;
   foreach(var c in new Control[]{local,history})c.SetBounds(n*(two?12:7)/240,y,n*(two?95:69)/240,h);
   foreach(var c in new Control[]{mark,next})c.SetBounds(n*(two?123:80)/240,y,n*(two?99:70)/240,h);
   fold.SetBounds(n*154/240,y,n*78/240,h);
  }
  void CancelCardTap(){
   epoch++;down=null;
   if(pressed==CardContent||pressed==3)pressed=-1;
   if(!IsDisposed&&!Disposing)box.ResetRouteNote();
  }
  void TrackCard(Point p){
   if(pressed!=CardContent||down==null||!down.Moved(p))return;
   CancelCardTap();
   // Preserve window dragging from the large text. Once moved, returning
   // to the original pixel can never turn that drag into a click.
   if(Visible&&(Control.MouseButtons&MouseButtons.Left)!=0){
    ReleaseCapture();SendMessage(Handle,0xa1,(IntPtr)2,IntPtr.Zero);
   }
  }
  void PressCard(MouseEventArgs e){
   var t=box.Task;
   if(e.Clicks!=1||demo||offlinePreview||InHistory||box.History||box.Demo||
    t==null||t.Source!="Codex"||model.IsHidden(t)||menuOpen)return;
   pressed=CardContent;
   down=new CardTap{Key=t.Id,State=t.State,Event=CardTap.Identity(t),Start=t.Start,
    Name=box.LiveTitle,Origin=e.Location,Side=box.Width,
    Target=routeFor==null||!box.PaintedCard()?null:routeFor(t.Id)};
  }
  bool StillHere(CardTap tap,int generation){
   return !IsDisposed&&!Disposing&&generation==epoch&&!InHistory&&!menuOpen&&
    !demo&&!offlinePreview&&tap.Same(box)&&!model.IsHidden(box.Task);
  }
  bool Current(CardTap tap,int generation){
   return StillHere(tap,generation)&&box.PaintedCard()&&tap.Target!=null&&tap.Key==tap.Target.Key&&
    (Model.IsWorking(box.Task,DateTime.Now)||Model.IsAlert(box.Task))&&
    routeFor!=null&&tap.Target.Same(routeFor(tap.Key));
  }
  async void ReleaseCard(Point p){
   var tap=down;down=null;
   int generation=epoch;
   if(tap==null||tap.Moved(p)||!StillHere(tap,generation)||sending!=0)return;
   try{
    sending=1;
    string message=dispatch==null||!Current(tap,generation)?CardRoute.Unavailable:
      await dispatch.TryOpen(tap.Target,tap.Name,()=>Current(tap,generation));
    if(StillHere(tap,generation))box.SetRouteNote(tap,message);
   }catch(Exception){
    if(StillHere(tap,generation))box.SetRouteNote(tap,CardRoute.NoHandler);
   }
   finally{sending=0;}
  }
 }
}
