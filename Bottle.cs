using System;
using System.Drawing;
using System.Drawing.Drawing2D;
namespace AgentGlance {
 static partial class PocketFace {
  static GraphicsPath BottleOutline(){
   var p=new GraphicsPath();
   p.AddLine(-14,-40,-14,-33);
   p.AddBezier(-14,-33,-14,-27,-37,-28,-37,-7);
   p.AddBezier(-37,-7,-37,4,-37,14,-37,24);
   p.AddBezier(-37,24,-37,40,-29,47,-16,47);
   p.AddLine(-16,47,16,47);
   p.AddBezier(16,47,29,47,37,40,37,24);
   p.AddBezier(37,24,37,14,37,4,37,-7);
   p.AddBezier(37,-7,37,-28,14,-27,14,-33);
   p.AddLine(14,-33,14,-40);p.CloseFigure();
   return p;
  }
  static void Cork(Graphics g){
   // The stopper is visible through the neck of the bottle.
   Blob(g,C(0xA2745D),-13,-52,-14,-57,14,-57,13,-52,12,-46,11,-39,10,-34,8,-32,-8,-32,-10,-34,-11,-39,-12,-46,-13,-52);
   Bean(g,C(0xDFAB77),-13,-55,26,14,3);
   Bean(g,C(0xF7D7A3),-12,-55,24,4,2);
   Stick(g,C(0xB58362),1.7f,-7,-48,-6,-48);Stick(g,C(0xB58362),1.5f,1,-45,2.5f,-45);
   Ellipse(g,C(0xB58362),7,-49,.8f,.85f);
  }
  static void Jar(Graphics g,Box box,double t){
   double u=(t%8)*Math.PI/4;
   var state=At(g,183,96,5+1.1f*Si(u));
   Cork(g);
   using(var jar=BottleOutline()){
    var nested=g.Save();g.SetClip(jar,CombineMode.Intersect);
    using(var grad=new LinearGradientBrush(new Point(-15,-39),new Point(18,49),C(0x303348),C(0x191A2D))){
     grad.InterpolationColors=new ColorBlend{
      Colors=new[]{C(0x363850),C(0x191C30),C(0x19182A),C(0x33334C)},
      Positions=new[]{0f,.32f,.7f,1f}};
     g.FillPath(grad,jar);
    }
    Bean(g,Alpha(C(0xBA8F75),.62f),-10,-40,20,7,2);
    for(int j=0;j<13;j++){
     float x=-29+(j*17)%59, y=-15+(j*37)%54;
     float r=j%3==0?.88f:.58f;
     Ellipse(g,Alpha(paper,.23f+.14*Si(2*u+j)),x,y,r,r);
    }
    Lanterns(g,box,t);
    using(var inner=Stroke(Alpha(C(0xAFAFFB),.1),7.5f))g.DrawPath(inner,jar);
    g.Restore(nested);
    using(var edge=Stroke(C(0xA6ACD7),1.75f))g.DrawPath(edge,jar);
   }
   Bean(g,C(0x777C9E),-19,-45,38,9,4.5f);
   Bean(g,C(0xBBC3E7),-19,-45,38,6.9f,3.45f);
   Stick(g,C(0xF2F1FF),2.25f,-14,-42.1f,-2,-42.1f);
   Stick(g,C(0xEFEFFF),2.1f,12,-42,13,-42);
   Bow(g,Alpha(C(0xE4E6FF),.89),2.9f,-31,-6,-31,-14,-26,-19,-19,-21.5f);
   Stick(g,Alpha(C(0xE4E6FF),.7f),2.8f,-31,1,-31,4);
   Bow(g,Alpha(C(0xD2CFFF),.49f),2.55f,31,23,31,34,27,40,17,41);
   Stick(g,Alpha(lilacLight,.36f),1.95f,-13,41.5f,6,41.5f);
   g.Restore(state);
  }
 }
}
