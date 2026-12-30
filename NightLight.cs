using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace AgentGlance {
 static partial class PocketFace {
  static void Lamp(Graphics g,Box owner,float u){
   Color hot=C(0xFF884C),wax=C(0xFFBA70),glass=C(0xE0B7D1);
   Halo(g,hot,168,118,58,71,.22f);
   Ellipse(g,C(0x462C30),167,180,46,4.5f);
   var state=At(g,167,112);
   using(var p=new GraphicsPath()){
    p.AddBezier(-15,-48,-19,-27,-41,17,-32,33);
    p.AddBezier(-32,33,-26,46,26,46,32,33);
    p.AddBezier(32,33,41,17,19,-27,15,-48);p.CloseFigure();
    using(var lava=new LinearGradientBrush(new Point(0,-47),new Point(0,44),C(0x34243B),C(0x7B3541)))g.FillPath(lava,p);
    var save=g.Save();g.SetClip(p,CombineMode.Intersect);
    float y=1+11*Si(u),x=5*Co(2*u);
    Halo(g,hot,x,y,36,36,.8f);
    float smallY=-30+16*Si(u+1);
    Ellipse(g,C(0xFF7992),-4,smallY,10+2*Si(2*u),10-1.8f*Si(2*u));
    Ellipse(g,hot,14,23+9*Co(2*u),12,15);
    Ellipse(g,hot,0,44,40,15+3*Si(2*u));
    Ellipse(g,hot,-17,23+9*Si(2*u-.7f),9,12);
    Ellipse(g,hot,-13,7+19*Co(u*2),4,4.7f);
    var face=At(g,x,y,-7*Si(2*u));
    Ellipse(g,wax,0,0,18+2*Si(2*u),19-1.9f*Si(2*u));
    Oval(g,Alpha(paper,.65),-5,-13,4.8f,2.1f,-19);
    Smile(g,0,.5f,.96f,u*2,0,Co(u));g.Restore(face);
    for(int i=0;i<4;i++){
     float b=Fr(u/(2*Math.PI)+i*.28);
     Ellipse(g,butter,(-1+2*(i%2))*(16-6*b+4*Si(u+i)),32-68*b,1.7f,1.7f);
    }
    g.Restore(save);
    using(var pen=Stroke(Alpha(glass,.77),1.65f))g.DrawPath(pen,p);
   }
   Stick(g,Alpha(paper,.7),3,-19,-21,-24,-6);
   Stick(g,Alpha(paper,.62),2.2f,-26,1,-27,5);
   Bean(g,C(0x7D6DA8),-18,-59,36,14,5);
   Bean(g,lilacLight,-17,-59,34,9,4);
   Blob(g,C(0x937EC9),-24,41,-18,53,-40,65,-28,68,-17,69,15,69,28,68,40,65,18,53,24,41);
   Bean(g,lilacLight,-30,61,60,7.5f,3.7f);Ellipse(g,butter,0,52,2.6f,2.6f);g.Restore(state);
  }
  internal static void PaintWorld(Graphics g,int size,Card card,Box owner,DateTime now,double seconds){
   float scale=size/240f;
   var save=g.Save();
   try{
    g.Clear(rim);g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(scale,scale);
    using(var frame=Round(4,4,232,232,16))
    using(var pen=new Pen(C(0x404044),.75f)){Fill(g,owner.Task==null&&owner.Skin==Scenes.RainId?Color.FromArgb(3,9,8):ink,frame);g.DrawPath(pen,frame);}
    bool idle=owner.Task==null;int key=owner.Skin;float u=W(seconds%6);

    if(idle&&key==Scenes.ClockId)card.time=now.ToString("MMM d",CultureInfo.InvariantCulture);
    if(idle&&card.alerts==0&&card.missing==0){
     if(key==Scenes.GardenId)card.lastWork="今日结束 "+owner.Stops+" 次";
     if(key==Scenes.LavaId)card.lastWork=owner.LoadLabel;
    }
    HeadBar(g,card,true);
    if(idle){
     switch(key){
      case Scenes.ClockId:Clock(g,u,now);break;
      case Scenes.GardenId:Planter(g,owner,u);break;
      case Scenes.SkyId:Dusk(g,u,now);break;
      case Scenes.LavaId:var lamp=At(g,-47,0);Lamp(g,owner,u);g.Restore(lamp);break;
      case Scenes.RainId:CodeFall.Paint(g,size,seconds);break;
     }
    }else{
     WorkPair(g,owner,u,seconds);
     Title(g,card,scale,owner);
    }
    Foot(g,card);
   }finally{g.Restore(save);}
  }
 }
}


