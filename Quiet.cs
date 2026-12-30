using System;
using System.Drawing;
using System.Drawing.Drawing2D;
namespace AgentGlance {
 static partial class PocketFace {
  // One side of each work card carries the status. The other holds the
  // animation. Task names, elapsed time and alerts keep fixed positions.
  static void WorkPair(Graphics g,Box box,float u,double seconds){
   int skin=box.Skin;
   RoundType.Word(g,"at",paper,17,72,60,40);
   RoundType.Word(g,"work.",violet,17,117,119,39);
   if(skin==1){Jar(g,box,seconds);
   }else if(skin==2){
    var s=At(g,184,85,.9f*Si(u),.88f);g.TranslateTransform(-168,-85);
    Drizzle(g,box,u);g.Restore(s);
   }else{
    Delivery(g,Icons(box.TaskCount),u);
   }
  }
  static void Dusk(Graphics g,float u,DateTime now){
   float day=(float)Box.Daylight(now);
   double arc=((now.TimeOfDay.TotalHours+18)%12)/12;
   float x=103+(float)arc*35,y=116-Si(arc*Math.PI)*13+1.4f*Si(2*u);
   var field=At(g,x,y);
   Halo(g,day>.5f?butter:lilacLight,0,0,78,76,.105f);
   if(day>.5f){
    var rays=At(g,0,0,u*18f/(float)Math.PI);
    for(int j=0;j<10;j++){Stick(g,butter,5,0,-41,0,-48);g.RotateTransform(36);}
    g.Restore(rays);Ellipse(g,C(0xFFDB7E),0,0,34,34);
    Smile(g,0,-1,1.34f,2*u,1);
   }else{
    var moon=At(g,0,0,-16+3*Si(u),1.54f);
    Blob(g,C(0xFFE4A6),7,-25,-5,-30,-28,-21,-28,2,-28,33,12,40,25,12,27,8,25,7,22,8,1,16,-10,-8,6,-20,9,-22,9,-24,7,-25);
    Smile(g,-12,9,.88f,u,3);
    Shine(g,butter,12,-8,7,u);g.Restore(moon);
    Shine(g,lilacLight,-56,-27,5,2*u);Shine(g,paper,50,-16,3.5f,2*u+1);
   }
   Puff(g,33+6*Si(u),36,.69f,day>.5f?paper:lilacLight);
   g.Restore(field);
  }
 }
}

