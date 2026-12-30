using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AgentGlance {
 // A snapshot viewer. No background sampling, filesystem or monitor access.
 internal sealed class ReliabilityPage : Form {
  const int W=806, H=668;
  static Color C(int rgb){return Color.FromArgb(255,(rgb>>16)&255,(rgb>>8)&255,rgb&255);}
  static readonly Color Ink=C(0xF5F2EB), Muted=C(0xB4B2C2), Lilac=C(0xC7BAFF),
   Orange=C(0xFFBD90), Ground=C(0x18181D), Sheet=C(0x222229), Line=C(0x38373F);
  [DllImport("user32.dll")]static extern uint GetDpiForWindow(IntPtr hwnd);
  readonly Func<int,ReliabilityReport> read;
  readonly Action<bool> enable;
  readonly Action clear;
  readonly Surface sheet=new Surface();
  readonly Timer retry=new Timer{Interval=450};
  readonly Option day,week,refresh,toggle,remove;
  int hours=24,remaining;
  float scale=1;
  bool confirm,failed;
  // Used only by the offline audit harness; there is no LIVE switch to this view.
  internal bool Replay {get;set;}
  ReliabilityReport report;

  sealed class Surface : Panel {
   public Surface(){DoubleBuffered=true;AccessibleRole=AccessibleRole.Pane;}
  }
  sealed class Option : Button {
   internal bool Selected,Warn;
   internal float ScaleFactor;
   internal readonly Rectangle Area;
   internal Option(string id,int x,int y,int width){
    Name=id;DoubleBuffered=true;Cursor=Cursors.Hand;BackColor=Ground;
    Area=new Rectangle(x,y,width,35);FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
   }
   internal void Caption(string s,bool selected,bool warn){
    Text=s;Selected=selected;Warn=warn;
    AccessibleName=selected?s+"，已选择":s;Invalidate();
   }
   protected override void OnPaint(PaintEventArgs e){
    var g=e.Graphics;g.Clear(Ground);
    bool over=Enabled&&ClientRectangle.Contains(PointToClient(MousePosition));
    Color bg=Selected?C(0x463D65):Warn?C(0x452F2E):C(0x2C2C35);
    if(over)bg=ControlPaint.Light(bg,.09f);
    Rounded(g,ClientRectangle,8*ScaleFactor,bg);
    Write(g,Text,ClientRectangle,13*ScaleFactor,!Enabled?Muted:Warn?Orange:Selected?Lilac:Ink,true,Selected);
    if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-4,-4),Ink,bg);
   }
  }

  internal ReliabilityPage(Func<int,ReliabilityReport> read,Action<bool> enable,Action clear){
   this.read=read;this.enable=enable;this.clear=clear;
   AutoScaleMode=AutoScaleMode.None;AutoScroll=true;BackColor=Ground;Text="稳定性 · "+Brand.Name;
   StartPosition=FormStartPosition.CenterScreen;ShowIcon=false;MaximizeBox=false;
   FormBorderStyle=FormBorderStyle.FixedSingle;MinimizeBox=false;ShowInTaskbar=false;
   Controls.Add(sheet);sheet.Paint+=(s,e)=>DrawReport(e.Graphics);
   day=Add("metrics24",525,20,97,()=>SetHours(24));
   week=Add("metrics168",628,20,80,()=>SetHours(168));
   refresh=Add("metricsReload",714,20,70,Reload);
   toggle=Add("metricsEnable",570,614,104,()=>Change(confirm));
   remove=Add("metricsClear",680,614,104,()=>{confirm=!confirm;Present();});
   retry.Tick+=(s,e)=>{retry.Stop();if(Visible&&remaining>0){remaining--;Read();}};
   ApplyDpi(96);Reload();
  }
  Option Add(string name,int x,int y,int width,Action click){
   var b=new Option(name,x,y,width);
   b.Click+=(s,e)=>click();sheet.Controls.Add(b);return b;
  }
  protected override void OnHandleCreated(EventArgs e){
   base.OnHandleCreated(e);
   int dpi=0;
   try{dpi=(int)GetDpiForWindow(Handle);}catch(EntryPointNotFoundException){}
   if(dpi<=0)using(var g=CreateGraphics())dpi=(int)Math.Round(g.DpiX);
   ApplyDpi(dpi);
  }
  protected override void OnShown(EventArgs e){
   base.OnShown(e);if(report!=null&&report.Loading)Reload();
  }
  protected override void WndProc(ref Message m){
   base.WndProc(ref m);
   if(m.Msg==0x02E0&&day!=null)ApplyDpi((int)(m.WParam.ToInt64()&65535));
  }
  int Px(int units){return (int)Math.Round(units*scale);}
  Rectangle BoxAt(int x,int y,int w,int h){return new Rectangle(Px(x),Px(y),Px(w),Px(h));}
  internal void ApplyDpi(int dpi){
   scale=Math.Max(1,dpi/96f);
   var work=(IsHandleCreated?Screen.FromHandle(Handle):Screen.PrimaryScreen).WorkingArea;
   SuspendLayout();sheet.SuspendLayout();
   AutoScrollPosition=Point.Empty;
   sheet.Size=new Size(Px(W),Px(H));sheet.Location=Point.Empty;
   int sx=work.Width-Width+ClientSize.Width-8,sy=work.Height-Height+ClientSize.Height-8;
   bool scrollY=sheet.Height>sy,scrollX=sheet.Width+(scrollY?SystemInformation.VerticalScrollBarWidth:0)>sx;
   ClientSize=new Size(Math.Min(sx,sheet.Width+(scrollY?SystemInformation.VerticalScrollBarWidth:0)),
    Math.Min(sy,sheet.Height+(scrollX?SystemInformation.HorizontalScrollBarHeight:0)));
   foreach(Option b in sheet.Controls){
    var a=b.Area;b.ScaleFactor=scale;b.Bounds=BoxAt(a.X,a.Y,a.Width,a.Height);b.Invalidate();
   }
   sheet.ResumeLayout();ResumeLayout(true);sheet.Invalidate();
  }
  protected override bool ProcessCmdKey(ref Message msg,Keys key){
   if(key==Keys.Escape){if(confirm){confirm=false;Present();}else Close();return true;}
   if(key==Keys.F5){Reload();return true;}
   return base.ProcessCmdKey(ref msg,key);
  }
  protected override void Dispose(bool disposing){if(disposing)retry.Dispose();base.Dispose(disposing);}
  internal void SetHours(int value){
   if(value!=24&&value!=168)throw new ArgumentOutOfRangeException("value");
   hours=value;Reload();
  }
  internal void Reload(){confirm=failed=false;remaining=6;Read();}
  void Read(){
   retry.Stop();
   try{report=read(hours);if(report==null)failed=true;}
   catch{report=null;failed=true;}
   Present();
   if(Visible&&!failed&&report.Loading&&remaining>0)retry.Start();
  }
  void Change(bool erase){
   if(Replay||report==null||report.Loading)return;
   try{if(erase)clear();else enable(!report.Enabled);}
   catch{confirm=false;failed=true;Present();return;}
   Reload();
  }
  void Present(){
   day.Enabled=week.Enabled=refresh.Enabled=!Replay;
   day.Caption(Replay?"回放 1 小时":"近 24 小时",Replay||hours==24,false);week.Caption("近 7 天",!Replay&&hours==168,false);
   refresh.Caption("刷新",false,false);
   remove.Enabled=!Replay&&report!=null&&!report.Loading&&!report.ReadOnly;
   toggle.Enabled=remove.Enabled&&(confirm||!report.ResetRequired);
   toggle.Caption(Replay?"只读回放":confirm?"确认清空":report==null||report.ReadOnly?"统计不可用":report.ResetRequired?"需先清空":report.Enabled?"关闭统计":"开启统计",false,confirm);
   remove.Caption(confirm?"取消":"清空统计",false,false);
   sheet.Invalidate();
  }
  static string N(int value){return value.ToString("N0",CultureInfo.InvariantCulture);}
  static string Age(long sec){
   return sec<60?sec+" 秒":sec<3600?(sec/60)+" 分 "+(sec%60)+" 秒":
    sec<86400?(sec/3600)+" 小时 "+(sec/60%60)+" 分":(sec/86400)+" 天";
  }
  static string TimeValue(int ms){
   if(ms<0)return "—";
   if(ms<1000)return ms+" ms";
   return (ms/1000.0).ToString("0.###",CultureInfo.InvariantCulture)+" s";
  }
  static string Sample(int n){return N(n)+(n>0&&n<20?" *":"");}
  static string Fraction(int error,int basis){
   return basis<=0?"—":N(error)+" / "+Sample(basis);
  }
  static string Coverage(int verified,int total){
   if(total<=0)return "—";
   if(verified>0&&verified*1000L<total)return "<0.1%";
   return (Math.Floor(1000.0*verified/total)/10.0).ToString("0.#",CultureInfo.InvariantCulture)+"%";
  }
  static void Rounded(Graphics g,Rectangle r,float d,Color c){
   var smooth=g.SmoothingMode;g.SmoothingMode=SmoothingMode.AntiAlias;
   using(var path=new GraphicsPath())using(var brush=new SolidBrush(c)){
    d*=2;path.AddArc(r.X,r.Y,d,d,180,90);path.AddArc(r.Right-d,r.Y,d,d,270,90);
    path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);path.AddArc(r.X,r.Bottom-d,d,d,90,90);
    path.CloseFigure();g.FillPath(brush,path);
   }
   g.SmoothingMode=smooth;
  }
  static void Write(Graphics g,string text,Rectangle r,float size,Color color,bool center,bool bold){
   var flags=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|
    TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|
    (center?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left);
   using(var font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel)){
    TextRenderer.DrawText(g,text,font,r,color,flags);
   }
  }
  void Label(Graphics g,string value,int x,int y,int width,int size,Color color,bool middle=false,bool bold=false){
   int h=size+14;Write(g,value,BoxAt(x,y-h/2,width,h),size*scale,color,middle,bold);
  }
  void Divider(Graphics g,int y){
   using(var pen=new Pen(Line,scale))g.DrawLine(pen,Px(42),Px(y),Px(764),Px(y));
  }
  static readonly int[] Columns={42,171,305,404,513,638,764};
  void Row(Graphics g,int y,string[] cells,bool header,bool badLeft,bool badRight){
   for(int k=0;k<cells.Length;k++){
    Color color=header||cells[k]=="—"?Muted:(k==4&&badLeft||k==5&&badRight)?Orange:Ink;
    bool strong=!header&&color==Orange;
    Label(g,cells[k],Columns[k],y,Columns[k+1]-Columns[k],header?12:14,color,k!=0,strong);
   }
  }
  string Check(Graphics g,int y,string name,ReliabilityCheck v){
   bool show=!Object.ReferenceEquals(v,null)&&report!=null&&!report.Loading;
   string[] cells={name,"—","—","—","—","—"};
   if(show&&v.Total>0){
    cells[1]=Sample(v.Verified)+" / "+N(v.Total);cells[2]=Coverage(v.Verified,v.Total);
    cells[3]=N(v.Total-v.Verified);
    cells[4]=Fraction(v.FalsePositive,v.Negative);cells[5]=Fraction(v.FalseNegative,v.Positive);
   }
   Row(g,y,cells,false,show&&v.FalsePositive>0,show&&v.FalseNegative>0);
   return String.Join("，",cells)+"。";
  }
  string Lag(Graphics g,int y,string name,ReliabilityLag v){
   string[] cells={name,"—","—","—","—","—"};
   if(!Object.ReferenceEquals(v,null)&&report!=null&&!report.Loading&&(v.Count>0||v.Unknown>0)){
    cells[1]=Sample(v.Count);cells[2]=N(v.Unknown);
    if(v.Count>0){cells[3]=TimeValue(v.Median);cells[4]=TimeValue(v.P95);cells[5]=TimeValue(v.Max);}
   }
   Row(g,y,cells,false,false,false);return String.Join("，",cells)+"。";
  }
  void DrawReport(Graphics g){
   var r=report??new ReliabilityReport();
   bool loading=report!=null&&r.Loading,ok=report!=null&&!loading;
   string state=failed?"读取或操作失败，请刷新":r.ReadOnly?"统计文件不可用，已停止统计":
    r.Unsaved?"写入失败，更改尚未保存":r.ResetRequired?"统计文件异常，需确认清空后重建":r.Fault?"统计异常，数据可能不完整":
    loading?"正在更新统计…":r.Enabled?"本机统计已开启":"本机统计已关闭";
   if(Replay)state="离线回放 · 仅供核查";
   g.Clear(Ground);
   Rounded(g,BoxAt(22,20,35,35),11*scale,C(0x403957));
   using(var p=new Pen(Lilac,2*scale){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round}){
    g.SmoothingMode=SmoothingMode.AntiAlias;
    g.DrawLines(p,new[]{new Point(Px(29),Px(38)),new Point(Px(34),Px(38)),new Point(Px(37),Px(30)),
     new Point(Px(42),Px(45)),new Point(Px(45),Px(38)),new Point(Px(50),Px(38))});
   }
   Label(g,"稳定性",69,37,82,22,Ink,false,true);
   Label(g,state,160,39,350,13,Replay?Lilac:failed||r.Fault?Orange:ok&&r.Enabled?Lilac:Muted);
   Rounded(g,BoxAt(22,72,762,198),15*scale,Sheet);
   Label(g,"状态核验",42,96,113,16,Ink,false,true);
   Label(g,Replay?"历史记录只含面板总数，不能逐个核对会话。下表按采样时点统计。":"逐会话核对独立快照。名单不含结果已读状态，未读结果暂无法核验。",155,97,607,12,Muted);
   string[] checks={"会话状态","可核验 / 总数","核验率","无法核验","误报 / 实际无","漏报 / 实际有"};
   Row(g,125,checks,true,false,false);Divider(g,139);
   string desc=state+"。"+String.Join("，",checks)+"。";
   desc+=Check(g,157,"进行中",r.Work);
   desc+=Check(g,188,"审批或提问",r.Wait);
   desc+=Check(g,219,"未读结果",r.Results);
   Label(g,"—  表示没有对应样本。带 * 的样本量不足 20，仅供参考。",42,249,721,12,Muted);
   Rounded(g,BoxAt(22,281,762,170),15*scale,Sheet);
   Label(g,"状态延迟",42,305,113,16,Ink,false,true);
   Label(g,Replay?"从事件记录到首次采到同类画面的估计值。面板每 2 秒采样一次。":"从本机事件到小屏显示。名单缺少创建时间，首次发现暂无法计时。",155,306,607,12,Muted);
   string[] times={"变化类型","可计时","无法计时","中位数","P95","最长"};
   Row(g,334,times,true,false,false);Divider(g,348);
   desc+=String.Join("，",times)+"。";
   desc+=Lag(g,366,"工作开始",r.Update);
   desc+=Lag(g,397,"提醒出现",r.Alert);
   desc+=Lag(g,428,"首次发现",r.Discovery);
   Rounded(g,BoxAt(22,462,762,135),15*scale,Sheet);
   Label(g,"来源覆盖",42,486,113,16,Ink,false,true);
   string scope=ok?"约每分钟采样一次，共 "+N(r.Samples)+" 次。各项可能重叠。":"暂时无法读取";
   if(ok&&r.Samples==0)scope=Replay?"历史记录未包含侧栏状态或会话创建时间。":"本时段暂无覆盖样本。";
   Label(g,scope,155,487,607,12,Muted);
   desc+=scope;
   string[] titles={"侧栏无状态","覆盖不全","名单超 10 分钟或未知","丢弃的统计样本"};
   int[] values={r.Lost,r.Partial,r.Stale,r.Skipped};
   for(int i=0;i<4;i++){
    int x=42+i*181;
    string number=Replay||!ok||(i!=3&&r.Samples==0)?"—":N(values[i]);
    Label(g,number,x,522,175,19,Ink,false,true);
    Label(g,titles[i],x,545,175,12,Muted);
    desc+=titles[i]+number+"。";
   }
   string catalog=ok?(r.AgeSeconds<0?"名单采样时间未知":"刷新时距名单采样 "+Age(r.AgeSeconds)):"";
   if(ok&&r.Samples>0)catalog+="    ·    新见 "+N(r.NewListings)+" 个会话，"+N(r.UnknownListings)+" 个创建时间未知";
   if(Replay)catalog="无法测量首次发现延迟，亦无法推断侧栏连接情况。";
   Label(g,catalog,42,574,724,13,!Replay&&ok&&(r.AgeSeconds<0||r.AgeSeconds>600)?Orange:Muted);
   string note=Replay?"本次回放不写入本机统计。":confirm?"清空本机全部统计？此操作无法撤销。":"本机仅保留近 7 天统计，不保存标题或聊天内容。";
   Label(g,note,25,622,530,13,confirm?Orange:Ink);
   Label(g,Replay?"仅显示历史样本，不代表当前监控状态。":"关闭或清空统计不会改变会话监控和已读状态。",25,644,530,12,Muted);
   string text=desc+catalog+"。"+note;
   if(sheet.AccessibleName!=text)sheet.AccessibleName=text;
  }
 }
}
