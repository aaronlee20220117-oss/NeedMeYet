using System;
using System.Drawing;
using System.Drawing.Drawing2D;
namespace AgentGlance {
 static partial class PocketFace {
  static void Drop(Graphics g,float x,float y,float size,Color c){
   var s=At(g,x,y,8,size);
   Blob(g,c,0,-5,-2,-2,-3.3f,0,-3.3f,1.8f,-3.3f,6,3.3f,6,3.3f,1.8f,3.3f,0,2,-2,0,-5);
   g.Restore(s);
  }
  static void Puff(Graphics g,float x,float y,float f,Color c){
   var s=At(g,x,y,0,f);
   Bean(g,c,-36,-6,72,26,13);
   Ellipse(g,c,-18,-1,15,15);
   Ellipse(g,c,1,-7,19,19);Ellipse(g,c,19,0,14,15);
   g.Restore(s);
  }
  static void Drizzle(Graphics g,Box box,float u){
   // Rain belongs to this animation, never to an external weather service.
   float x=168+3*Si(u),y=78+2.7f*Si(2*u);
   Ellipse(g,C(0x222939),168,137,37,3);
   Shower(g,Icons(box.TaskCount),x,y,u);
   var state=At(g,x,y,3*Si(u));
   Puff(g,0,3,1.08f,C(0x99C6F7));
   Puff(g,0,0,1.08f,C(0xD7EDF9));
   Smile(g,0,3,1.04f,2*u,0,Si(u));
   Oval(g,paper,-10,-15,6,2.5f,-33);
   Bow(g,lavender,4.6f,-33,2,-36,-36,28,-49,34,2);
   for(int i=-1;i<=1;i+=2){
    Oval(g,C(0x7060BC),i*34,4,6.2f,10,-i*12);
    Oval(g,lavender,i*36,3,6.2f,10,-i*12);
    Stick(g,lilacLight,1.9f,i*37,0,i*37,4);
   }
   g.Restore(state);
   var note=At(g,204,55+3*Si(u*3),13);
   Ellipse(g,pink,-2,4,3,2.2f);Stick(g,pink,1.95f,0,4,0,-5);Stick(g,pink,1.95f,0,-5,4,-4);g.Restore(note);
  }
  static void Bun(Graphics g,float x,float y,float f,float u,int count){
   BearPush(g,x,y,f,u,count);
  }
 }
}
