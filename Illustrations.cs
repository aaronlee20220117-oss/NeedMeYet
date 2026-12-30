using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace AgentGlance {
 static partial class PocketFace {
  static readonly Color butter=C(0xFFE296),blush=C(0xFF948C),lilacLight=C(0xD7CEFF),pool=C(0x7BE8DA),skyBlue=C(0xA0D9FF),
    navy=C(0x232B49),jade=C(0x84D5AE),peach=C(0xFFAC80),deep=C(0x252336),lavender=C(0xB5ABFF);
  static float Si(double a){return (float)Math.Sin(a);}
  static float Co(double a){return (float)Math.Cos(a);}
  static float Fr(double a){return (float)(a-Math.Floor(a));}
  static float W(double seconds){return (float)(seconds*(Math.PI/3));}
  static Color Alpha(Color c,double opacity){return Color.FromArgb(Math.Min(255,Math.Max(0,(int)(255*opacity))),c);}
  static Color MixC(Color a,Color b,double t){
   t=Math.Max(0,Math.Min(1,t));
   return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));
  }
  static GraphicsState At(Graphics g,float x,float y,float angle=0,float scale=1){
   var state=g.Save();g.TranslateTransform(x,y);if(angle!=0)g.RotateTransform(angle);
   if(scale!=1)g.ScaleTransform(scale,scale);return state;
  }
  static void Oval(Graphics g,Color c,float x,float y,float rx,float ry,float degrees){
   var save=At(g,x,y,degrees);Ellipse(g,c,0,0,rx,ry);g.Restore(save);
  }
  static void Bean(Graphics g,Color c,float x,float y,float w,float h,float r){
   using(var path=Round(x,y,w,h,Math.Min(r,Math.Min(w,h)*.5f)))Fill(g,c,path);
  }
  static void Stick(Graphics g,Color c,float d,float x,float y,float x1,float y1){
   using(var p=Stroke(c,d))g.DrawLine(p,x,y,x1,y1);
  }
  static void Bow(Graphics g,Color c,float d,float x,float y,float x1,float y1,float x2,float y2,float x3,float y3){
   using(var p=Stroke(c,d))g.DrawBezier(p,x,y,x1,y1,x2,y2,x3,y3);
  }
  static void Blob(Graphics g,Color c,params float[] points){
   using(var path=new GraphicsPath()){
    for(int i=0;i+7<points.Length;i+=6)path.AddBezier(points[i],points[i+1],points[i+2],points[i+3],points[i+4],points[i+5],points[i+6],points[i+7]);
    path.CloseFigure();Fill(g,c,path);
   }
  }
  static void Ring(Graphics g,Color c,float x,float y,float w,float h,float pen){
   using(var p=Stroke(c,pen))g.DrawEllipse(p,x-w,y-h,2*w,2*h);
  }
  static void Halo(Graphics g,Color c,float x,float y,float rx,float ry,float strength){
   using(var circle=new GraphicsPath()){
    circle.AddEllipse(x-rx,y-ry,rx*2,ry*2);
    using(var brush=new PathGradientBrush(circle)){
     brush.CenterPoint=new PointF(x,y);brush.CenterColor=Alpha(c,strength);
     brush.SurroundColors=new[]{Alpha(c,0)};brush.SetSigmaBellShape(1);g.FillPath(brush,circle);
    }
   }
  }
  static void Heart(Graphics g,Color c,float x,float y,float size,float tilt=0){
   var state=At(g,x,y,tilt,size/10f);
   Blob(g,c,0,-2,-4,-8,-10,-1,0,4.7f,10,-1,4,-8,0,-2);g.Restore(state);
  }
  static void Shine(Graphics g,Color c,float x,float y,float r,float t){
   Spark(g,c,x,y,r*(.82f+.18f*Si(t)));
  }
  // Face geometry stays upright while ears, wings, tails and feet articulate.
  static void Smile(Graphics g,float x,float y,float f,float phase,int mood=0,float look=0){
   var s=At(g,x,y,0,f);
   float open=(float)Math.Min(1,Math.Abs(Fr(phase/(Math.PI*2))-.725f)*31);
   if(mood==3)open=0;
   for(int side=-1;side<=1;side+=2){
    float ex=side*7+look;
    if(mood==1)Bow(g,deep,2.15f,ex-2.6f,0,ex-1,-3.6f,ex+1,-3.6f,ex+2.6f,0);
    else if(open<.25f)Bow(g,deep,1.85f,ex-2.6f,-.5f,ex-1,1.5f,ex+1,1.5f,ex+2.6f,-.5f);
    else{
     Ellipse(g,deep,ex,-.65f,2.25f,3.55f*open);
     if(open>.79f)Ellipse(g,paper,ex+.65f,-1.95f,.65f,.65f);
    }
    Ellipse(g,Alpha(C(0xFF817F),.73),side*12,4,3.05f,1.65f);
   }
   if(mood==2)Ellipse(g,deep,0,4.5f,2.05f,2.45f);
   else if(mood==4)Bow(g,deep,1.8f,-3,5.5f,-2,3,2,3,3,5.5f);
   else if(mood==3)Stick(g,deep,1.6f,-1.6f,4.8f,1.6f,4.8f);
   else if(mood==5){
    Bow(g,deep,1.6f,-4,3.4f,-3,6,-1,6,0,3.8f);
    Bow(g,deep,1.6f,0,3.8f,1,6,3,6,4,3.4f);
   }else Bow(g,deep,1.85f,-3.1f,3.2f,-1.8f,6.4f,1.8f,6.4f,3.1f,3.2f);
   g.Restore(s);
  }
  static void Leaf(Graphics g,float x,float y,float angle,float length,float width,Color c){
   var s=At(g,x,y,angle);g.ScaleTransform(width/10,length/20);
   Blob(g,c,0,0,-6,-4,-7,-14,0,-20,7,-14,6,-4,0,0);g.Restore(s);
  }
  static void RoundHeading(Graphics g,Kind k){
   float size=k==Kind.Question?39:40;
   int index=(int)k;
   string top=a[index],bottom=b[index]+(k==Kind.Question||k==Kind.Stale?"?":".");
   float width=k==Kind.Work?60:k==Kind.Result?65:119;
   RoundType.Word(g,top,paper,17,72,width,size);
   RoundType.Word(g,bottom,Hue(k),17,117,119,39);
  }
  // A full gait takes one second. The floor travels 71 units in three
  // seconds. Compensate for the size of the character, not its stride time.
  internal static void PushFoot(float u,float scale,int leg,out float x,out float lift,out float angle){
   const float contact=.54f;
   float phase=Fr(3.0*u/Math.PI+(leg<0?.5:0));
   float velocity=(71f/3f)/scale;
   float swing=Math.Max(0,(phase-contact)/(1-contact));
   // Stance: match the floor exactly. Swing: a cubic forward step, with
   // matching foot velocity at both ends so that touchdown has no snap.
   x=-5+velocity*(contact*.5f-phase+swing*swing*(3-2*swing));
   float knee=Si(swing*Math.PI);
   lift=knee*knee;
   angle=22*Si(2*swing*Math.PI)*knee;
  }
  // The shared card still uses the original non-working character.
  static void Kitten(Graphics g,Kind k,double seconds,int running){
   if(k==Kind.Work){BearDesk(g,seconds,running);return;}
   float u=W(seconds),hop=Si(2*u);
   bool read=k==Kind.Result;
   Color coat=Hue(k),baseTone=MixC(coat,deep,.21);
   Shine(g,butter,151,69,5.5f,u*3);

   var s=At(g,182,93+1.2f*hop);
   Bow(g,baseTone,6.8f,10,31,34,36,39+Si(u*2)*3,20,32+Si(u*3)*2,12);
   Ellipse(g,coat,32+Si(u*3)*2,12,3.45f,3.45f);
   Bean(g,coat,-18,6,39,30,14);
   var head=At(g,0,-3+1.15f*Si(3*u),k==Kind.Question?-11:3.5f*Si(u)-3);
   foreach(int d in new[]{-1,1}){
    var ear=At(g,d*15,-12,d*(9+4*Si(2*u+d)));
    Blob(g,coat,-11,3,-9,-8,-5,-16,0,-16,5,-16,10,-6,11,4);
    Blob(g,pink,-6,1,-4,-5,-2,-10,0,-10,3,-10,5,-4,6,1);
    g.Restore(ear);
   }
   Bean(g,coat,-26,-17,52,38,18);
   for(int j=-1;j<=1;j++)Stick(g,baseTone,2.8f,j*5,-15.5f,j*4.4f,-12.6f+(j==0?2:0));
   Smile(g,-1.4f,1,1.1f,u*2,read?1:k==Kind.Permission||k==Kind.Question?2:4,.8f*Si(u));
   g.Restore(head);
   if(read){
    Bean(g,paper,-20,15,39,22,4);
    Stick(g,C(0x86BA79),1.6f,-17,18,0,29);Stick(g,C(0x86BA79),1.6f,16,18,0,29);
    Heart(g,C(0xF18394),0,27,9);
    Heart(g,pink,22,-25,10,14);
    foreach(int d in new[]{-1,1})Ellipse(g,coat,d*18,27,4.8f,4.3f);
   }else{
    foreach(int d in new[]{-1,1})Oval(g,baseTone,d*8,24,5,7,d*26);
    var bubble=At(g,22,-26,10);
    Ellipse(g,paper,0,0,12,12);
    RoundType.Word(g,k==Kind.Permission?"!":"?",deep,k==Kind.Permission?-1.9f:-4.6f,0,10,14,8);
    g.Restore(bubble);
   }
   g.Restore(s);
  }
 }
}
