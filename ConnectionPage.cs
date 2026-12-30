using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace AgentGlance {
 partial class MainWindow {
  readonly HookEvidence hookFacts=new HookEvidence();
  ConnectionPage page;
  internal SourceLine[] ConnectionLines(){
   return ConnectionReport.Lines(linked==null?new ConnectionFacts{Unavailable=true}:linked.Probe.Snapshot(),hookFacts,DateTime.UtcNow);
  }
  void RefreshConnections(){
   if(page!=null&&!page.IsDisposed&&page.Visible)page.SetRows(ConnectionLines());
  }
  internal ConnectionPage CreateConnectionPage(){
   return new ConnectionPage(ConnectionLines(),Bounds,layoutDpi,metrics==null?null:(Action)ShowReliability);
  }
  void ShowConnections(){
   if(page!=null&&!page.IsDisposed){RefreshConnections();page.Activate();return;}
   var next=CreateConnectionPage();
   page=next;
   next.FormClosed+=(s,e)=>{if(page==next)page=null;};
   next.Show(this);
  }
 }
 sealed class ConnectionPage:Form {
  const int W=390,H=544;
  static readonly Color bg=Color.FromArgb(19,19,24),surface=Color.FromArgb(31,31,38),
   fg=Color.FromArgb(248,246,238),dim=Color.FromArgb(183,181,197),
   rule=Color.FromArgb(56,55,68),lav=Color.FromArgb(188,177,255);
  static readonly Color[] tones={Color.FromArgb(194,194,213),Color.FromArgb(128,221,190),
    Color.FromArgb(255,194,120),Color.FromArgb(255,152,150)};
  readonly Button close=new Button();
  SourceLine[] rows;
  string label;
  float k;
  Point drag;
  readonly Button stats=new Button();
  Font closeFont,statsFont;
  internal ConnectionPage(SourceLine[] data,Rectangle owner,int dpi,Action openStats=null){
   Text="连接状态诊断";AccessibleName=Text;ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;
   DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;BackColor=bg;StartPosition=FormStartPosition.Manual;
   close.Text="×";close.AccessibleName="关闭诊断";close.ForeColor=dim;close.BackColor=surface;
   close.FlatStyle=FlatStyle.Flat;close.FlatAppearance.BorderSize=0;close.Cursor=Cursors.Hand;
   close.Click+=(s,e)=>Close();Controls.Add(close);CancelButton=close;
   if(openStats!=null){
    stats.Name="reliability";stats.Text=stats.AccessibleName="稳定性统计";
    stats.FlatStyle=FlatStyle.Flat;stats.FlatAppearance.BorderSize=0;
    stats.BackColor=Color.FromArgb(46,41,70);stats.ForeColor=lav;stats.Cursor=Cursors.Hand;
    stats.Click+=(s,e)=>openStats();Controls.Add(stats);
   }else stats.Dispose();
   var area=Screen.FromRectangle(owner).WorkingArea;
   Fit(dpi,area);
   int x=owner.Right+S(9);
   if(x+Width>area.Right)x=owner.Left-Width-S(9);
   if(x<area.Left)x=owner.Left+(owner.Width-Width)/2;
   Locate(x,owner.Top,area);
   SetRows(data);
  }
  int S(float n){return (int)Math.Round(k*n);}
  void Locate(int x,int y,Rectangle a){
   Location=new Point(Math.Max(a.Left,Math.Min(a.Right-Width,x)),Math.Max(a.Top,Math.Min(a.Bottom-Height,y)));
  }
  void Fit(int dpi,Rectangle a){
   k=Math.Min(Math.Max(1,dpi/96f),Math.Min((a.Width-12)/(float)W,(a.Height-12)/(float)H));
   k=Math.Max(.5f,k);ClientSize=new Size(S(W),S(H));
   close.SetBounds(S(341),S(20),S(30),S(30));var previous=closeFont;
   close.Font=closeFont=new Font("Segoe UI",17*k,FontStyle.Regular,GraphicsUnit.Pixel);
   if(previous!=null)previous.Dispose();
   if(!stats.IsDisposed){
    stats.SetBounds(S(240),S(20),S(93),S(30));previous=statsFont;
    stats.Font=statsFont=new Font("Microsoft YaHei UI",12*k,FontStyle.Bold,GraphicsUnit.Pixel);
    if(previous!=null)previous.Dispose();
   }
   Invalidate();
  }
  protected override void Dispose(bool disposing){
   base.Dispose(disposing);
   if(disposing&&statsFont!=null){statsFont.Dispose();statsFont=null;}
   if(disposing&&closeFont!=null){closeFont.Dispose();closeFont=null;}
  }
  protected override void WndProc(ref Message m){
   if(m.Msg==0x02e0&&k>0&&m.LParam!=IntPtr.Zero){
    var pt=new Point(Marshal.ReadInt32(m.LParam),Marshal.ReadInt32(m.LParam,4));
    var a=Screen.FromPoint(pt).WorkingArea;Fit((int)(m.WParam.ToInt64()&65535),a);
    Locate(pt.X,pt.Y,a);m.Result=IntPtr.Zero;return;
   }
   base.WndProc(ref m);
  }
  protected override void OnMouseDown(MouseEventArgs e){
   base.OnMouseDown(e);
   if(e.Button==MouseButtons.Left&&e.Y<S(69)){drag=e.Location;Capture=true;}else drag=Point.Empty;
  }
  protected override void OnMouseMove(MouseEventArgs e){
   base.OnMouseMove(e);
   if(Capture&&!drag.IsEmpty&&e.Button==MouseButtons.Left)Location=new Point(Left+e.X-drag.X,Top+e.Y-drag.Y);
  }
  protected override void OnMouseUp(MouseEventArgs e){
   drag=Point.Empty;base.OnMouseUp(e);
  }
  internal void SetRows(SourceLine[] next){
   string value=String.Join("\n",next.Select(r=>r.Name+" "+r.Status+" "+r.When+" "+r.Detail).ToArray());
   if(value==label)return;
   label=AccessibleDescription=value;rows=next;Invalidate();
  }
  static void Panel(Graphics g,Color c,float x,float y,float w,float h,float r){
   using(var path=Box.Round(x,y,w,h,r))using(var b=new SolidBrush(c))g.FillPath(b,path);
  }
  internal static float Caption(Graphics g,string text,float x,float y,float size,Color color,bool bold=false){
   using(var face=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
   using(var b=new SolidBrush(color))
   using(var format=(StringFormat)StringFormat.GenericTypographic.Clone()){
    format.FormatFlags|=StringFormatFlags.NoWrap;
    g.DrawString(text,face,b,new PointF(x,y),format);
    return g.MeasureString(text,face,1024,format).Width;
   }
  }
  internal static void PaintPage(Graphics g,SourceLine[] data,float scale){
   var state=g.Save();
   try{
    g.Clear(bg);g.ScaleTransform(scale,scale);g.SmoothingMode=SmoothingMode.AntiAlias;
    g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
    using(var p=new Pen(rule,1))g.DrawRectangle(p,.5f,.5f,W-1,H-1);
    Panel(g,Color.FromArgb(46,41,70),18,18,36,36,11);
    using(var p=new Pen(lav,2.6f)){
     p.StartCap=p.EndCap=LineCap.Round;
     g.DrawLine(p,28,39,28,43);g.DrawLine(p,33,34,33,43);
     g.DrawLine(p,38,29,38,43);g.DrawLine(p,43,35,43,43);
    }
    Caption(g,"连接状态",65,11,19,fg,true);
    Caption(g,"Codex    /    本地时间",66,39,11.5f,dim);
    int y=69;
    foreach(var row in data){
     var accent=tones[(int)row.Tone];
     Panel(g,surface,14,y,362,82,12);
     Caption(g,row.Name,28,y+8,14.6f,fg,true);
     float width=28+row.Status.Length*12.4f;
     Panel(g,Color.FromArgb(26,accent),362-width,y+9,width,21,10.5f);
     using(var dot=new SolidBrush(accent))g.FillEllipse(dot,371-width,y+17,5,5);
     Caption(g,row.Status,380-width,y+11,11.7f,accent,true);
     Caption(g,row.When,28,y+32,13.1f,Color.FromArgb(218,215,232));
     Caption(g,row.Detail,28,y+54,12,dim);
     y+=88;
    }
    Caption(g,"状态采样有效期 5 秒，历史时间不代表当前在线。",19,514,11.7f,dim);
   }finally{g.Restore(state);}
  }
  protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);PaintPage(e.Graphics,rows,k);}
 }
}
