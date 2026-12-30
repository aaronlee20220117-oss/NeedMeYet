using System;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AgentGlance {
 partial class MainWindow {
  [DllImport("user32.dll")] static extern bool ReleaseCapture();
  [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
  [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int value,int size);
  FrameClock frames;
  bool compact=true,expanded,readButton,started,wasHistory,menuOpen;
  int frequency=60,scheduled,pressed=-1,pocketSize=320;
  string displayedRead,pressedLocal,failedRead;
  internal bool CompactView {get{return compact;}}
  internal int PocketSize {get{return pocketSize;}}
  internal void SetPocketSize(int side){
   if(side!=240&&side!=320)throw new ArgumentOutOfRangeException("side");
   pocketSize=side;
   if(WindowState!=FormWindowState.Minimized){ApplyDpi(layoutDpi);ClampSquare();}
  }
  void ClampSquare(){
   if(!started||WindowState!=FormWindowState.Normal)return;
   var area=Screen.FromHandle(Handle).WorkingArea;
   Location=new Point(Math.Max(area.Left,Math.Min(Left,area.Right-Width)),Math.Max(area.Top,Math.Min(Top,area.Bottom-Height)));
  }
  void LayoutSquare(int n){
   if(WindowState!=FormWindowState.Minimized)ClientSize=new Size(n,n);
   box.SetBounds(0,0,n,n);
   // Share the bottom strip with counts, never grow the square for actions.
   ArrangeActions(n);
   // Legacy automation names stay available. Theme and Pin live in the menu.
   theme.SetBounds(0,0,1,1);pin.SetBounds(0,0,1,1);info.SetBounds(0,0,1,1);
  }
  Nudge pressedBreak;
  int ToolAt(Point pt){
   if(!box.ClientRectangle.Contains(pt))return -1;
   bool card=!InHistory;
   int x=pt.X*240/Math.Max(1,box.Width),y=pt.Y*240/Math.Max(1,box.Height);
   if(card){
    // A click on a reminder must never reach Minimize / Close, even
    // if the banner expires or is preempted before the button is released.
    if(y<46&&x>=128&&x<198&&(box.Banner!=Nudge.None||pressed==5))return 5;
    if(y<46&&x>=141)return x>=198?0:x>=170?2:1;
    if(y>=195)return 3;
    if(y>=46&&y<145&&x>=142)return 4;
    if(y>=46&&x>=7&&x<233&&box.Task!=null&&!demo&&!offlinePreview)return CardContent;
    if(y>=145)return 3;
   }else{
    if(y<30&&x>=187)return x>=208?2:1;
    if(y>=170)return 3;
   }
   return -1;
  }
  string LocalKey(){
   if(!showLocal)return null;
   return !InHistory&&Model.CanHide(box.Task,DateTime.Now)?"hide:"+Model.Key(box.Task):"restore";
  }
  void LocalButton(){
   var target=pressedLocal;pressedLocal=null;
   if(target==null||target==LocalKey())LocalAction();
  }
  void WireDisplay(){
   SetupFold();
   DoubleBuffered=true;box.SendToBack();
   theme.Visible=pin.Visible=info.Visible=false;
   local.MouseDown+=(s,e)=>pressedLocal=LocalKey();
   local.KeyDown+=(s,e)=>pressedLocal=LocalKey();
   foreach(var button in new Button[]{mark,local,next,history})button.MouseDown+=(s,e)=>CancelCardTap();
   foreach(var button in new Button[]{mark,local,next,history,fold})button.MouseUp+=(s,e)=>{
    if(e.Button==MouseButtons.Right)ShowOptions(PointToClient(Cursor.Position),false);
   };
   box.MouseMove+=(s,e)=>{
    TrackCard(e.Location);
    int at=ToolAt(e.Location);
    bool tools=at>=0&&at<=2&&box.Banner==Nudge.None;
    if(box.Hover!=tools||box.Tool!=at){
     box.Hover=tools;box.Tool=at;
     box.Cursor=at<0?Cursors.Default:Cursors.Hand;
     box.Invalidate();
    }
   };
   box.MouseLeave+=(s,e)=>{box.Hover=false;box.Tool=-1;box.Invalidate();};
   box.MouseDown+=(s,e)=>{
    CancelCardTap();
    if(e.Button!=MouseButtons.Left)return;
    pressed=ToolAt(e.Location);pressedBreak=box.Banner;
    if(pressed==CardContent){PressCard(e);return;}
    if(pressed==3&&e.Clicks>1){pressed=-1;return;}
    if(pressed<0){ReleaseCapture();SendMessage(Handle,0xa1,(IntPtr)2,IntPtr.Zero);}
   };
   box.MouseUp+=(s,e)=>{
    int at=pressed;pressed=-1;
    if(e.Button==MouseButtons.Right){ShowOptions(PointToClient(Cursor.Position),false);return;}
    if(e.Button!=MouseButtons.Left||at<0||at!=ToolAt(e.Location))return;
    if(at==0)ShowOptions(PointToClient(Cursor.Position),false);
    if(at==1)WindowState=FormWindowState.Minimized;
    if(at==2)Close();
    if(at==CardContent){ReleaseCard(e.Location);return;}
    if(at==3)ToggleBar();
    if(at==4)Advance();
    if(at==5&&pressedBreak!=Nudge.None&&box.Banner==pressedBreak&&breaks!=null&&breaks.Showing==pressedBreak){
     breaks.Dismiss();SetBadge(Nudge.None);
    }
   };
   Resize+=(s,e)=>SyncFrames();VisibleChanged+=(s,e)=>SyncFrames();
  }
  void StartDisplay(){
   if(offlinePreview)return;
   try{int radius=2;DwmSetWindowAttribute(Handle,33,ref radius,4);}catch(EntryPointNotFoundException){}catch(DllNotFoundException){}
   box.Motion=Stopwatch.StartNew();started=true;RegisterPresence();SyncFrames();
  }
  // An updater can hand off just the window preferences to the new LIVE
  // process. Nothing is persisted or selected and no menu needs to open.
  const string HandoffKey="AGENTGLANCE_RESUME_VIEW";
  static bool ValidHandoff(string text){
   return !String.IsNullOrEmpty(text)&&System.Text.RegularExpressions.Regex.IsMatch(text,@"\A-?[0-9]{1,6},-?[0-9]{1,6},(320|240),[0-3],[0-5],(0|30|60),[01],[01]\z");
  }
  // ShowWithoutActivation is queried before OnLoad restores the window.
  bool handoff=ValidHandoff(Environment.GetEnvironmentVariable(HandoffKey));
  [DllImport("user32.dll")]
  static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int cx,int cy,uint flags);
  // Form.TopMost invokes SetWindowPos without SWP_NOACTIVATE. Only a
  // restored pin needs this native path, until the first explicit unpin.
  bool restoredPin;
  bool WindowPinned {get{return restoredPin||TopMost;}}
  void SetRestoredPin(bool value){
   const uint keep=0x0001|0x0002|0x0010|0x0200; // no size, move, activation or owner reorder
   if(!SetWindowPos(Handle,new IntPtr(value?-1:-2),0,0,0,0,keep))return;
   restoredPin=value;
   pin.Text=value?"UNPIN":"PIN";
  }
  protected override bool ShowWithoutActivation {get{return handoff;}}
  protected override void OnShown(EventArgs e){handoff=false;base.OnShown(e);}
  void RestoreWindow(){
   if(offlinePreview)return;
   string text=Environment.GetEnvironmentVariable(HandoffKey);
   if(String.IsNullOrEmpty(text))return;
   Environment.SetEnvironmentVariable(HandoffKey,null,EnvironmentVariableTarget.Process);
   if(!ValidHandoff(text))return;
   int[] v=Array.ConvertAll(text.Split(','),s=>int.Parse(s,System.Globalization.CultureInfo.InvariantCulture));
   Location=new Point(v[0],v[1]);SetPocketSize(v[2]);
   workSkin=v[3];skin=v[4];SetAnimation(v[5]);
   if(v[6]==1)SetRestoredPin(true);
   if(!readButton&&!showLocal&&!InHistory)expanded=v[7]==1;
   RefreshBox();
  }
  void StopDisplay(){
   StopBreaks();started=false;
   if(frames!=null){frames.Dispose();frames=null;}
   CodeFall.Release();
  }
  void SyncFrames(){
   if(!started||IsDisposed||Disposing)return;
   bool active=Visible&&WindowState!=FormWindowState.Minimized&&!InHistory;
   var now=DateTime.Now;
   bool moving=box.Task==null||Model.IsWorking(box.Task,now);
   bool rain=box.Task==null&&box.Skin==Scenes.RainId;
   int target=box.HasStar(now)||rain?frequency:Math.Min(30,frequency);
   if(!active||!moving||target==0){if(frames!=null)frames.Active=false;return;}
   if(scheduled!=target||frames==null){
    if(frames!=null)frames.Dispose();
    scheduled=target;
    frames=new FrameClock(this,()=>{
     if(box.HasFlower(DateTime.Now))box.Invalidate(box.MotionArea);
     else box.Invalidate();
    },target);
   }
   frames.Active=true;
  }
  internal void SetAnimation(int value){
   if(value!=60&&value!=30&&value!=0)throw new ArgumentOutOfRangeException("value");
   if(value==0&&frequency!=0&&box.Motion!=null)box.Motion.Stop();
   if(value>0&&box.Motion!=null)box.Motion.Start();
   box.Frozen=box.Motion==null?0:box.Motion.Elapsed.TotalSeconds;
   box.Paused=value==0;
   frequency=value;SyncFrames();box.Invalidate();
  }
  internal ContextMenuStrip OptionsMenu(){
   var menu=new ContextMenuStrip{ShowCheckMargin=true,ShowImageMargin=false,ShowItemToolTips=false};
   foreach(int side in new[]{320,240}){
    int value=side;
    menu.Items.Add(new ToolStripMenuItem(side+" × "+side+" px",null,(s,e)=>SetPocketSize(value)){Checked=pocketSize==side});
   }
   menu.Items.Add(new ToolStripSeparator());
   // A generated submenu inherits the parent renderer in WinForms. Give
   // the theme list an explicit dropdown so it can own its dark palette.
   var themeList=new ToolStripDropDownMenu();
   var themes=new ToolStripMenuItem("主题"){DropDown=themeList};
   using(var choices=ThemeMenu()){
    while(choices.Items.Count>0){
     var item=choices.Items[0];choices.Items.RemoveAt(0);themes.DropDownItems.Add(item);
    }
   }
   menu.Items.Add(themes);
   VelvetMenu.Apply(themeList,layoutDpi);
   menu.Disposed+=(s,e)=>themeList.Dispose();
   var motion=new ToolStripMenuItem("动画");
   foreach(int hz in new[]{60,30,0}){
    int value=hz;
    motion.DropDownItems.Add(new ToolStripMenuItem(hz==0?"暂停动画":hz==60?"60 fps · 状态文字 / 代码雨":"30 fps",null,(s,e)=>SetAnimation(value)){Checked=frequency==value});
   }
   menu.Items.Add(motion);
   if(breaks!=null)AddBreakMenu(menu);
   if(!offlinePreview)menu.Items.Add(new ToolStripMenuItem("连接状态诊断",null,(s,e)=>ShowConnections()){Name="connections"});
   menu.Items.Add(new ToolStripMenuItem("显示操作栏   Enter",null,(s,e)=>ToggleBar()){Checked=expanded});
   menu.Items.Add(new ToolStripSeparator());
   if(readButton){
    var captured=box.Task.ResultId;
    menu.Items.Add(mark.Text=="RETRY READ"?"重试标为已读":"标为已读",null,(s,e)=>MarkRead(captured));
   }
   string key=LocalKey();
   if(key!=null&&key!="restore")menu.Items.Add("仅在本机隐藏",null,(s,e)=>{if(key==LocalKey())LocalAction();});
   if(box.Hidden>0)menu.Items.Add("恢复隐藏 ("+box.Hidden+")",null,(s,e)=>{model.Restore();ResetView(false);});
   menu.Items.Add(WindowPinned?"取消置顶   P":"置顶   P",null,(s,e)=>TogglePin());
   menu.Items.Add(InHistory?"返回实时   H":"历史记录   H",null,(s,e)=>ToggleHistory());
   menu.Items.Add("下一张   →",null,(s,e)=>Advance());
   if(box.MissingCount>0)menu.Items.Add(new ToolStripMenuItem(box.LastWorkLabel){Enabled=false});
   if(partialCoverage)menu.Items.Add(new ToolStripMenuItem("桌面会话覆盖不完整"){Enabled=false});
   menu.Items.Add("关闭   Alt+F4",null,(s,e)=>Close());
   return menu;
  }
  void ShowOptions(Point pos,bool above){
   if(menuOpen)return;
   CancelCardTap();
   var menu=OptionsMenu();menuOpen=true;
   menu.Closed+=(s,e)=>{menuOpen=false;if(IsHandleCreated&&!Disposing)BeginInvoke((Action)menu.Dispose);else menu.Dispose();};
   menu.Show(this,pos,above?ToolStripDropDownDirection.AboveRight:ToolStripDropDownDirection.BelowRight);
  }
  void TogglePin(){if(restoredPin){SetRestoredPin(false);return;}TopMost=!TopMost;pin.Text=TopMost?"UNPIN":"PIN";}
  internal void ToggleBar(){
   CancelCardTap();expanded=!expanded;RefreshBox();
  }
  protected override bool ProcessCmdKey(ref Message msg,Keys key){
   switch(key){
    case Keys.S:SetPocketSize(pocketSize==320?240:320);return true;
    case Keys.M:ShowOptions(new Point(18,36),false);return true;
    case Keys.P:TogglePin();return true;
    case Keys.H:ToggleHistory();return true;
    case Keys.Enter:ToggleBar();return true;
    case Keys.Space:
    case Keys.Right:Advance();return true;
    case Keys.Escape:Close();return true;
   }
   return base.ProcessCmdKey(ref msg,key);
  }
  void UpdateDisplay(bool canRead,int hidden,bool arrived){
   box.CheckRouteNote();
   string receipt=canRead?box.Task.ResultId:null;
   if(displayedRead!=receipt||InHistory!=wasHistory||arrived){
    CancelCardTap();
    if(InHistory!=wasHistory)ArrangeActions(box.Width);
    expanded=InHistory||canRead;
    if(displayedRead!=receipt){mark.Text="MARK READ";failedRead=null;}
   }
   if(receipt!=null&&receipt==failedRead)expanded=true;
   wasHistory=InHistory;displayedRead=receipt;readButton=canRead;
   compact=offlinePreview||!expanded;
   box.Hidden=hidden;box.Partial=partialCoverage;
   if(box.Actions==compact){box.Actions=!compact;box.Invalidate();}
   if(partialCoverage)info.Text=hidden>0?hidden+" hidden here":"";
   else if(canRead)info.Text=InHistory?"HISTORY":"LIVE";
   else if(InHistory)info.Text=demo?"Sample history  •  BACK to preview":hidden>0?"History · "+hidden+" hidden":"Past turns  •  BACK to LIVE";
   else if(demo)info.Text="Simulated  ·  offline preview";
   else if(hidden>0)info.Text=hidden+" hidden here";
   else if(showLocal)info.Text="Local display only";
   else if(box.Task==null)info.Text="Standby  ·  listening";
   else info.Text=box.Total>1?"NEXT to browse cards":"Live local events";
   bool leftLocal=showLocal&&!InHistory;
   local.Visible=!compact&&leftLocal;
   history.Visible=!compact&&!leftLocal;
   mark.Visible=!compact&&canRead;
   next.Visible=!compact&&!canRead;
   fold.Visible=!compact&&!InHistory;
   SyncFrames();
  }
 }
}

