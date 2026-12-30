using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
namespace AgentGlance {
 static partial class PocketFace {
  // Small badges use the same palette as the card art.
  internal static void Badge(Graphics g,int index,float x,float y,float factor){
   var state=At(g,x,y,0,factor);g.SmoothingMode=SmoothingMode.AntiAlias;
   switch(index){
    case 0:
     Blob(g,violet,-8,1,-8,-10,-7,-11,-3,-6,-1,-7,1,-7,3,-6,7,-11,8,-10,8,1);
     Bean(g,violet,-8,-5,16,12,5);break;
    case 1:
     Bean(g,C(0xB8BEED),-6,-4,12,13,4);Bean(g,C(0x37354E),-5,-3,10,11,3);
     Bean(g,C(0xDAB57E),-3,-9,6,4,1);Stick(g,lilacLight,2,-3,-5,3,-5);
     Ellipse(g,lilacLight,-1.7f,.3f,1.8f,1.8f);Ellipse(g,butter,2,4,1.55f,1.55f);break;
    case 2:Puff(g,0,-1,.256f,skyBlue);Stick(g,violet,1.4f,-4,6,-5,8);Stick(g,pool,1.4f,3,6,2,8);break;
    case 3:Bean(g,peach,-7,-7,14,14,2);Bean(g,butter,-2,-7,4,6,1);Heart(g,C(0xBB525E),0,2,6);break;
    case 4:
     Ellipse(g,peach,-6,-6,3,3);Ellipse(g,peach,6,-6,3,3);Ellipse(g,butter,0,0,8,8);
     Stick(g,deep,1.65f,0,-5,0,0);Stick(g,deep,1.65f,0,0,4,2);break;
    case 5:Daisy(g,0,0,8,0,pink);break;
    case 6:Ellipse(g,butter,0,0,8,8);Ellipse(g,C(0x333348),3,-3,6,6);Spark(g,lavender,6,-4,3.6f);break;
    case 7:Bean(g,C(0x953F54),-5,-8,10,16,5);Ellipse(g,peach,0,-2.5f,3.3f,3.3f);Ellipse(g,blush,1,4,3.5f,3.6f);Stick(g,lilacLight,2,-4.5f,8,4.5f,8);break;
    case 8:for(int i=-1;i<=1;i++){float top=i==0?-8:-5;Stick(g,C(0x21864E),1.8f,i*5,top,i*5,top+6);Stick(g,C(0x6BFFAA),2,i*5,top+8,i*5,top+10);}break;
    case 9:
     for(int k=0;k<8;k++){Ellipse(g,Hue(Kind.Idle),0,-5,2.8f,3.6f);g.RotateTransform(45);}
     Ellipse(g,Hue(Kind.Idle),0,0,5,5);break;
   }
   if(index==0||index==2||index==9){
    Ellipse(g,ink,-2.4f,.15f,.84f,1.18f);Ellipse(g,ink,2.4f,.15f,.84f,1.18f);
   }
   g.Restore(state);
  }
 }
 sealed class VelvetMenu:ToolStripProfessionalRenderer {
  static readonly Color bg=Color.FromArgb(30,30,36),bright=Color.FromArgb(243,240,233);
  readonly float scale;
  internal VelvetMenu(float k){scale=k;RoundedEdges=false;}
  internal static void Apply(ToolStripDropDownMenu m,int dpi,int width=174){
   float ratio=Math.Max(1,dpi/96f);
   m.Renderer=new VelvetMenu(ratio);m.ShowImageMargin=m.ShowCheckMargin=false;m.ShowItemToolTips=false;
   m.BackColor=bg;m.Padding=new Padding(4,(int)(6*ratio),4,(int)(6*ratio));
   int height=m.Padding.Vertical+2;
   foreach(ToolStripItem item in m.Items){
    item.ForeColor=item.Enabled?bright:Color.FromArgb(157,155,172);
    item.AutoSize=false;
    item.Size=new Size((int)(width*ratio),(int)(ratio*(item is ToolStripSeparator?9:item.Enabled?30:24)));
    item.Margin=Padding.Empty;item.Padding=Padding.Empty;
    height+=item.Height;
   }
   m.AutoSize=false;m.Size=new Size((int)(width*ratio)+m.Padding.Horizontal+2,height);
  }
  protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){e.Graphics.Clear(bg);}
  protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){
   using(var pen=new Pen(Color.FromArgb(66,65,75)))e.Graphics.DrawRectangle(pen,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
  }
  protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e){}
  protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
   using(var p=new Pen(Color.FromArgb(59,59,68)))e.Graphics.DrawLine(p,9*scale,e.Item.Height*.5f,e.Item.Width-9*scale,e.Item.Height*.5f);
  }
  protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
   var item=e.Item as ToolStripMenuItem;if(item==null)return;
   bool active=item.Checked;
   if(item.Enabled&&(active||item.Selected)){
    e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
    using(var path=Box.Round(2,1,item.Width-5,item.Height-2,7*scale))
    using(var b=new SolidBrush(item.Selected?Color.FromArgb(62,59,82):Color.FromArgb(46,43,62)))e.Graphics.FillPath(b,path);
   }
  }
  protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e){
   float x=e.Item.Width-18*scale,y=e.Item.Height*.5f,d=3.2f*scale;
   var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
   using(var pen=new Pen(PocketFace.dim,1.45f*scale){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
    g.DrawLines(pen,new[]{new PointF(x-d*.5f,y-d),new PointF(x+d*.5f,y),new PointF(x-d*.5f,y+d)});
  }
  protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
   var item=e.Item as ToolStripMenuItem;if(item==null)return;
   var g=e.Graphics;float mid=item.Height*.5f;
   bool badge=item.Tag is int||item.Tag is Nudge;
   if(item.Tag is Nudge)PocketFace.BreakSymbol(g,(Nudge)item.Tag,20*scale,mid,.95f*scale);
   else if(badge)PocketFace.Badge(g,(int)item.Tag,20*scale,mid,.95f*scale);
   var rect=new Rectangle((int)((badge?37:10)*scale),0,item.Width-(int)((badge?62:37)*scale),item.Height);
   Color color=!item.Enabled?Color.FromArgb(157,155,172):item.Checked?PocketFace.violet:bright;
   RoundType.Caption(g,item.Text,scale*(item.Enabled?13.1f:10.8f),rect,mid,color,.031f);
   if(item.Checked){
    var pen=new Pen(PocketFace.violet,1.75f*scale){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
    float x=item.Width-18*scale;g.SmoothingMode=SmoothingMode.AntiAlias;
    using(pen)g.DrawLines(pen,new[]{new PointF(x-4*scale,mid),new PointF(x-1*scale,mid+3*scale),new PointF(x+5*scale,mid-3*scale)});
   }
  }
 }
}

