using System;
using System.Drawing;
namespace AgentGlance {
 static partial class PocketFace {
  // TaskCount is a deduplicated count of current parent conversations.
  // Cap the drawing only. Neither session accounting nor the footer is capped.
  internal const int DisplayLimit=5;
  internal static int Icons(int working){return Math.Min(DisplayLimit,Math.Max(0,working));}
  static readonly Color[] moteColors={C(0xB1A2FF),C(0xFFBE5A),C(0xA6F484),C(0x8CDEFF),C(0xFFAADD)};
  static readonly PointF[][] locations={
   new PointF[0],
   new[]{new PointF(0,8)},
   new[]{new PointF(-11,-1),new PointF(12,21)},
   new[]{new PointF(-14,0),new PointF(15,6),new PointF(-4,27)},
   new[]{new PointF(-14,-3),new PointF(14,-3),new PointF(-14,23),new PointF(14,23)},
   new[]{new PointF(-16,-6),new PointF(16,-6),new PointF(-16,26),new PointF(16,26),new PointF(0,10)}
  };
  internal static PointF Flight(int n,int i,double u){
   PointF p=locations[n][i];
   double phase=i*2.43;
   float rx=n==1?11:n==2?5.8f:n==3?4.5f:2.9f;
   float ry=n==1?11:n==2?6:n==3?4:3.2f;
   return new PointF(p.X+rx*Si(u+phase),p.Y-ry*Co(u+phase));
  }
  static void Lanterns(Graphics g,Box box,double seconds){
   int n=Icons(box.TaskCount);
   double u=(seconds%8)*Math.PI/4;
   for(int i=0;i<n;i++){
    PointF p=Flight(n,i,u);
    double phase=i*2.43;
    float r=n==1?8.2f:n==2?6.45f:n==3?5.65f:n==4?5.35f:4.95f;
    Color hue=moteColors[i];
    double pulse=.65+.35*Si(4*u+phase);
    float halo=r*(2.0f+(float)pulse);
    Ellipse(g,Alpha(hue,.045+pulse*.10),p.X,p.Y,halo,halo);
    Ellipse(g,Alpha(hue,.10+pulse*.12),p.X,p.Y,r*1.5f,r*1.5f);
    var wing=MixC(ink,paper,.7);
    float span=r*(.52f+.22f*Si(16*u+phase));
    Ellipse(g,wing,p.X-span,p.Y-r*1.1f,r*.5f,r*.5f);
    Ellipse(g,wing,p.X+span,p.Y-r*1.1f,r*.5f,r*.5f);
    Ellipse(g,MixC(ink,hue,.5+pulse*.5),p.X,p.Y,r,r);
    Ellipse(g,paper,p.X,p.Y,r*.44f,r*.44f);
   }
  }
  static void Constellation(Graphics g,int n,float u){
   for(int i=0;i<n;i++){
    float a=(i-(n-1)*.5f);
    float dx=a*14.2f-4,dy=50.4f+a*a*2.2f+1.1f*Si(u*2+1.3f*i);
    float r=3.75f+.54f*Co(2*u-1.2f*i);
    var s=At(g,182+dx,dy,6*a+6*Si(u+i));
    Spark(g,MixC(butter,paper,.22f+.22f*Si(2*u+i)),0,0,r);
    g.Restore(s);
   }
  }
  // All drops remain fully visible throughout the cycle. Stagger the motion
  // instead of spawning extras or removing a drop when it reaches the water.
  static void Shower(Graphics g,int n,float x,float y,float u){
   float pitch=n<3?18:n<5?15:13;
   for(int i=0;i<n;i++){
    float px=x+(i-(n-1)*.5f)*pitch;
    float fall=(1+Si(u*2+2*Math.PI*i/n))*.5f;
    float py=y+28+(132-y-28)*fall;
    float radius=n<=2?1.14f:n==5?.90f:1;
    var state=At(g,px,py,0,radius);
    g.ScaleTransform(1+.07f*fall,1-.08f*fall);
    Drop(g,0,0,1,i%2==0?skyBlue:pool);
    g.Restore(state);
    if(fall>.8f){
     float p=(fall-.8f)*5;
     Ring(g,Alpha(skyBlue,p*.58f),px,138,2.2f+p*3.3f,1.2f,.9f);
    }
   }
  }
  static void Package(Graphics g,float x,float ground,float size,int index){
   float h=size*.5f;
   var save=At(g,x,ground-h,0,size/32f);
   Color body=index%2==0?C(0xFFC182):C(0xFFAE86);
   Bean(g,C(0xD5865A),-16,-16,32,32,4);
   Bean(g,body,-16,-16,32,29,4);
   Bean(g,butter,-4,-16,8,11,1.5f);
   Heart(g,C(0xB65154),0,4,10);
   g.Restore(save);
  }
  static void Parcels(Graphics g,int n){
   if(n<=0)return;
   if(n==1){Package(g,34,0,32,0);return;}
   if(n==2){
    Package(g,30,-.03f,25,0);Package(g,30,-24.98f,25,1);return;
   }
   const float side=20,step=20f;
   for(int i=0;i<n;i++){
    bool top=(i==n-1&&n%2==1);
    float x=top?39:i%2==0?28.2f:49.9f;
    Package(g,x,-.01f-(i/2)*step,side,i/2+i%2);
   }
  }
  static void Delivery(Graphics g,int n,float u){
   if(n==0)return;
   float f=n==1?1:n==2?.96f:.89f;
   float ground=n<5?121:126;
   Stick(g,C(0x393537),1.8f,146,ground+1,223,ground+1);
   for(int j=0;j<5;j++){
    float z=Fr(j/5f-u/(2*Math.PI)*2);
    float dot=147+z*71;
    Stick(g,Alpha(peach,.51*Si(z*Math.PI)),1.55f,dot,ground+1,dot+3,ground+1);
   }
   Bun(g,n==1?169:166,ground,f,u,n);
  }
 }
}
