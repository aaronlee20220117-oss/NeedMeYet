using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace AgentGlance {
 static partial class PocketFace {
  // The contour, nose and question mark use the approved 1024-pixel logo's coordinates.
  static readonly Color honey=C(0xE9B47E), biscuit=C(0xD99761), cocoa=C(0x411D11),
   chestnut=C(0x884B3E), rind=C(0xF96703), gold=C(0xFF9836), sage=C(0x5C805A),
   mitten=C(0xFFF3DA), toffee=C(0xAB6745);
  static float Clamp(float x){return Math.Max(0,Math.Min(1,x));}
  static float Smooth(float x){x=Clamp(x);return x*x*(3-2*x);}
  static float Pulse(double t,float center,float radius){
   return Smooth((float)(1-Math.Abs(t-center)/radius));
  }
  static void Acorn(Graphics g,float sway,float flick){
   var s=At(g,531,371,sway);
   g.TranslateTransform(-531,-371);
   var top=At(g,605,173,flick);g.TranslateTransform(-605,-173);
   Blob(g,sage,621,172,594,188,512,155,497,114,485,80,513,58,553,71,601,84,643,138,621,172);
   g.Restore(top);
   Blob(g,rind,390,384,345,279,399,168,508,187,525,172,550,168,574,188,650,183,709,239,692,315,682,381,645,394,610,407,530,448,433,429,390,384);
   Blob(g,gold,481,371,440,306,440,231,508,187,486,212,449,292,498,370,496,375,487,375,481,371);
   Blob(g,gold,577,370,605,307,628,236,574,188,632,219,645,295,596,382,592,385,581,381,577,370);
   g.Restore(s);
  }
  static void Question(Graphics g){
   Blob(g,cocoa,644,409,
    663,337,757,292,836,308,
    896,320,931,402,914,482,
    900,530,860,557,813,555,
    772,553,744,571,719,601,
    712,611,674,606,669,597,
    659,580,684,537,724,511,
    765,484,822,480,818,436,
    817,411,799,391,771,397,
    746,400,738,417,724,437,
    693,480,634,448,644,409);
  }
  static void BearHead(Graphics g,float x,float y,float width,float roll,float yaw,float nod,float blink,float sway,float leaf){
   var s=At(g,x,y,roll,width/909f);
   g.TranslateTransform(-510,-529);
   Acorn(g,sway,leaf);
   // Ears and cheeks overlap behind the face. A head turn shifts the snout
   // slightly farther than the eyes, keeping the punctuation legible.
   Blob(g,honey,121,594,
    3,509,53,322,175,275,
    264,241,344,274,390,364,
    456,344,535,344,621,368,
    653,282,760,226,852,276,
    991,349,1003,524,886,606,
    953,818,749,991,491,988,
    212,986,39,818,121,594);
   // The eye and the end of the punctuation share a pivot when the bear looks to the right.
   float foreshorten=1-.0021f*yaw;
   Ellipse(g,C(0xD9986C),219,427,86,81);
   var face=At(g,510+yaw,644+nod);
   g.ScaleTransform(foreshorten,1);g.TranslateTransform(-510,-644);
   var q=At(g,674,652);g.ScaleTransform(.92f,.96f);g.TranslateTransform(-674,-652);
   Question(g);g.Restore(q);
   foreach(int d in new[]{-1,1}){
    float cx=d<0?350:674;
    Ellipse(g,C(0xF0947E),510+d*249,738,59,30);
    if(blink<.21f)Bow(g,cocoa,17,cx-31,655,cx-12,668,cx+13,668,cx+31,655);
    else{
     float ey=652+(1-blink)*6;
     Ellipse(g,cocoa,cx,ey,34,35*blink);
     if(blink>.58f)Ellipse(g,mitten,cx-8,ey-9*blink,7,7*blink);
    }
   }
   g.TranslateTransform(.36f*yaw,.26f*nod);
   Ellipse(g,C(0xFFDEAC),505,790,160,111);
   var nose=At(g,505,733);g.ScaleTransform(.625f,.56f);g.TranslateTransform(-505,-757);
   Blob(g,chestnut,386,761,369,679,646,672,625,763,613,812,536,878,494,869,452,865,395,798,386,761);
   g.Restore(nose);
   Stick(g,C(0x844937),13,505,792,505,806);
   Bow(g,C(0x844937),13,448,817,465,842,494,837,505,807);
   Bow(g,C(0x844937),13,505,807,520,838,545,843,565,816);
   g.Restore(face);g.Restore(s);
  }
  static readonly Color pj=C(0xFFF2D9), hem=C(0xE4CBAA), collar=C(0xFFFEF4),seam=C(0xE6C49B),petal=C(0xFFB859),
    paw=C(0xF3BD83),pawShadow=C(0xCF8A55), pad=C(0xBB7254), pjShadow=C(0xF5DEB9);
  static void DaisyPatch(Graphics g,float x,float y,float size){
   var s=At(g,x,y,11,size);
   for(int j=0;j<5;j++){Ellipse(g,petal,0,-1.42f,1.02f,1.24f);g.RotateTransform(72);}
   Ellipse(g,collar,0,0,.79f,.79f);g.Restore(s);
  }
  static void PawPad(Graphics g,float x,float y,float r,float angle){
   var s=At(g,x,y,angle,r/6);
   Ellipse(g,pawShadow,-.4f,.5f,6,6.6f);
   Ellipse(g,honey,0,0,6,6.55f);
   Ellipse(g,pad,0,1.6f,2.86f,2.3f);
   for(int d=-1;d<=1;d++)Ellipse(g,pad,2.65f*d,-3.1f+Math.Abs(d)*1.04f,1.03f,1.21f);
   g.Restore(s);
  }
  static void PawTap(Graphics g,float x,float y,float a,float size,bool far){
   var s=At(g,x,y,a,size);
   Oval(g,far?toffee:pawShadow,0,.52f,5.2f,4.0f,0);
   Ellipse(g,far?biscuit:paw,0,-.27f,5.2f,4.05f);
   g.Restore(s);
  }
  static void Sleeve(Graphics g,float x,float y,float tx,float ty,float r,bool far){
   float angle=(float)(Math.Atan2(ty-y,tx-x)*180/Math.PI);
   float len=(float)Math.Sqrt((tx-x)*(tx-x)+(ty-y)*(ty-y));
   var s=At(g,x,y,angle);
   Bean(g,far?C(0xD9BA94):hem,-r,-r+.48f,len+1.1f*r,r*2,r);
   Bean(g,far?pjShadow:pj,-r,-r,len+1.1f*r,r*2-.55f,r);
   Bean(g,far?C(0xF1D7AA):collar,len-2.4f,-r-.06f,2.83f,r*2-.05f,1.12f);
   g.Restore(s);
  }
  static void LaptopDeck(Graphics g){
   Blob(g,C(0x8475C1),-10,119,-10,119,10,116,10,116,10,116,31.8f,124,31.8f,124,32,125,32.1f,127.5f,30,128.1f,
    30,128.1f,10.8f,131,10.8f,131,8,131.5f,7.5f,131.2f,6,130.6f,6,130.6f,-9.3f,123,-9.3f,123,-11,122,-11,120,-10,119);
   Blob(g,C(0xD5CCF7),-9.2f,118.5f,-9.2f,118.5f,10,115.8f,10,115.8f,10,115.8f,31.5f,124.2f,31.5f,124.2f,
    32.1f,124.7f,31.5f,125.6f,30,125.9f,30,125.9f,10.5f,128.8f,10.5f,128.8f,9,129.1f,7.8f,129.1f,6.3f,128.5f,6.3f,128.5f,-10.1f,120.7f,-10.1f,120.7f,-11,120,-10.6f,118.7f,-9.2f,118.5f);
   for(int row=0;row<3;row++)for(int i=0;i<6;i++){
    float x=-5+i*2.76f+row*3.36f, y=120-i*.42f+row*1.59f;
    Stick(g,C(0x9181C9),1.06f,x,y,x+1.12f,y-.12f);
   }
  }
  static void Lid(Graphics g){
   var s=g.Save();
   using(var m=new Matrix(.93f,-.148f,-.245f,1,15,108.8f))g.MultiplyTransform(m);
   Bean(g,C(0x9381CB),-1,-1,26.5f,21.6f,3.3f);
   Bean(g,C(0xE1DBFE),0,0,26,20.6f,3.12f);
   Heart(g,C(0x8970DC),13,10.3f,8.4f,0);
   g.Restore(s);
  }
  const bool Plush=true; // Approved round B variant. No runtime switch.
  // The chin is anchored to the collar, rather than spinning around the centre of the mark.
  static void HeadAtCollar(Graphics g,float x,float y,float width,float roll,float yaw,float nod,float shut,float sway,float flick){
   float phi=roll*(float)Math.PI/180;
   float h=width*.496f;
   BearHead(g,x+h*Si(phi),y-h*Co(phi),width,roll,yaw,nod,shut,sway,flick);
  }
  static void Button(Graphics g,float x,float y,float size){
   Ellipse(g,C(0xCC9063),x,y,size,size);
   Ellipse(g,C(0xF4C690),x,y-.16f,size*.72f,size*.72f);
   for(int j=-1;j<=1;j+=2)Ellipse(g,C(0xAF724C),x+.32f*size*j,y-.08f,size*.115f,size*.2f);
  }
  static void BearDesk(Graphics g,double seconds,int count){
   float u=W(seconds),look=Pulse(seconds,3.58f,.82f);
   float breath=.55f*Si(2*u-.3),turn=Si(u+.13f);
   float blink=1-Math.Max(Pulse(seconds,1.46f,.123f),Pulse(seconds,4.21f,.121f));
   float drive=1-.94f*Smooth((look-.05f)*1.65f);
   float tempo=10*u+.59f*Si(3*u)+.27f*Si(5*u);
   float far=(1+Si(tempo+.1f))*.5f*drive, near=(1+Si(tempo+Math.PI-.08f))*.5f*drive;
   float yFar=116.15f-3.7f*far, yNear=118.3f-3.82f*near;
   float chin=(Plush?101.5f:97.6f)+breath+.24f*Co(2*tempo)*drive-.65f*look;
   float lean=.65f*turn-.73f*look+.21f*Si(tempo)*drive;
   float tilt=6.8f+1.24f*turn-8.8f*look;
   float top=chin-4.7f;
   Constellation(g,Icons(count),u);
   var group=At(g,182,0);
   Ellipse(g,C(0x29242C),0,135,34,2.6f);
   Bean(g,C(0x64508C),-34,124.6f,52,11,5.5f);
   Bean(g,C(0xAC99DC),-34,123.6f,52,8.7f,4.35f);
   Ellipse(g,C(0x8F79BD),-7,127,23,3.6f);
   // Weight is on the rear of the cushion. The belly rests between the legs.
   Oval(g,pawShadow,-28.7f,119.95f,4.95f,4.24f,-15);
   Oval(g,honey,-29.3f,119.34f,4.35f,3.98f,-15);
   Oval(g,biscuit,-9.5f,118.6f,18.65f,11.5f,0);
   Oval(g,honey,4,125.3f,9.48f,7.1f,14);
   Sleeve(g,-1+lean,chin+6.75f,6.35f,yFar-2.45f,5.34f,true);
   var s=At(g,-11.4f,123,-2+turn*.8f-1.25f*look);
   g.ScaleTransform(Plush?.997f:1.015f,(123-top)/30);
   // Rounded onesie, broad at the hips and gently tapered at the shoulder.
   Blob(g,hem,-17,-1,-19,-12,-14,-26,-7,-29,-2,-32,8,-30,12,-24,17,-18,21,-5,16,.3f,10,5,-15,5,-17,-1);
   Blob(g,pj,-17,-2,-19,-12,-14,-26,-7,-29,-2,-32,8,-30,12,-24,17,-18,21,-6,16,-1,10,3,-13,4,-17,-2);
   Bow(g,seam,.63f,4.9f,-23,6,-18,7.6f,-8,7,-.1f);
   Oval(g,hem,-.75f,-22.3f,6.4f,4.55f,22);Oval(g,collar,-.75f,-23.1f,6.4f,4.55f,22);
   Oval(g,hem,9.92f,-23.1f,4.7f,4.05f,-26);Oval(g,collar,9.92f,-23.85f,4.7f,4.05f,-26);
   for(int j=0;j<2;j++)Button(g,6.18f+j*.65f,-15.4f+j*5.6f,1.27f);
   DaisyPatch(g,-2.1f,-12.7f,.83f);
   g.Restore(s);
   // Bend the thigh at the base, with a distinct planted sole.
   Oval(g,biscuit,-20.6f,123.7f,9.23f,6.83f,28);
   Oval(g,honey,-20.5f,123.2f,8.73f,6.57f,28);
   PawPad(g,-14.72f,128.35f+.16f*Si(4*u),6.7f,13+2.8f*Si(4*u));
   LaptopDeck(g);
   PawTap(g,7.0f-.48f*far,yFar,16,1.05f,true);
   // The tops of the sleeves start below the collar at every point in the cycle.
   float sx=-23.95f+lean*.55f, sy=chin+7.8f;
   Sleeve(g,sx,sy,-12.05f-.25f*near,yNear-2.65f,5.81f,false);
   DaisyPatch(g,sx+1.3f,sy+1.5f,.77f);
   PawTap(g,-7.25f+.85f*near,yNear,20-7*near,1.09f,false);
   Lid(g);
   float ax=-9.7f+.7f*lean;
   Oval(g,Alpha(C(0x9D6342),.23),ax+.26f,chin-1.14f,10.4f,2.46f,3.7f);
   HeadAtCollar(g,ax,chin,Plush?42.7f:37.45f,tilt,72-47*look,24-31*look,blink,1.8f*Si(2*u-.3)+1.7f*Si(3*u),6*Si(4*u-.8f)+2*Si(10*u));
   g.Restore(group);
  }
  // Rounded thigh, short calf and foot: the planted paw moves with the track.
  static void Step(Graphics g,float u,float f,int d,float hipX,float hipY){
   float sole,lift,roll;
   PushFoot(u,f,d,out sole,out lift,out roll);
   bool behind=d<0;
   sole-=5.3f;sole+=d*.9f;
   float ankle=-3.42f-(Plush?3.34f:4.05f)*lift;
   float hip=hipX+1.58f*d;
   float kneeX=(hip+sole)*.5f+1.8f+3.7f*lift;
   float kneeY=hipY*.53f-1.15f-1.7f*lift;
   float r=Plush?7.7f:7.98f;
   Color leg=behind?C(0xC58352):C(0xE6A972);
   Bow(g,leg,r,hip,hipY-1.4f,kneeX-.5f,kneeY-1.67f,kneeX,kneeY+.45f,sole-.51f,ankle-1.52f);
   var foot=At(g,sole+.95f,ankle,roll*.6f);
   Bean(g,behind?C(0xA86941):C(0xCF8956),-5.42f,-3.38f,10.84f,6.77f,3.36f);
   Bean(g,behind?C(0xCD8E59):paw,-5.47f,-4.04f,10.98f,6.76f,3.36f);
   g.Restore(foot);
  }
  static void BearPush(Graphics g,float x,float y,float f,float u,int n){
   var saved=At(g,x,y,0,f);
   float pressure=Co(12*u-.37),swing=Si(6*u),breath=Si(2*u);
   float lean=.52f*pressure+.47f*swing;
   float hh=(Plush?-13.6f:-15.46f)+.62f*pressure;
   float hip=-9.25f+lean*.37f;
   float neckY=hh-(Plush?14.95f:17.81f)+.21f*breath;
   float neckX=(Plush?-5.23f:-3.98f)+lean;
   float edge=n==1?18:n==2?17.5f:18.2f;
   float seconds=u*3/(float)Math.PI;
   float blink=1-Math.Max(Pulse(seconds,2.19f,.108f),Pulse(seconds,5.10f,.105f));
   Ellipse(g,C(0x29242C),-8,0,16,1.34f);
   Step(g,u,f,-1,hip,hh);
   Ellipse(g,biscuit,hip-.45f,hh+.13f,11.34f,6.11f);
   Step(g,u,f,1,hip,hh);
   Oval(g,pawShadow,hip-11.66f,hh-1.5f,3.94f,3.93f,-10);
   Oval(g,honey,hip-11.93f,hh-2,3.76f,3.72f,-10);
   float upper=Plush?-25.42f:-27.85f;
   float lower=Plush?-16.5f:-18.36f;
   if(n==1)upper=Math.Max(-25.8f,upper);
   Sleeve(g,neckX+3.7f,neckY+6.1f,edge-5,upper,4.45f,true);
   var suit=At(g,hip,hh,16.2f+1.5f*swing);
   g.ScaleTransform(Plush?1.095f:1.14f,Plush?.896f:1.00f);
   Blob(g,hem,-11,1,-15,-4,-11,-18,-4,-22,0,-24,6,-22,9,-17,12,-13,15,-3,10.7f,1,6.41f,4.6f,-6,4.1f,-11,1);
   Blob(g,pj,-11,-.28f,-14.5f,-6,-11,-18,-4,-22,0,-24,6,-22,9,-17,12,-13,15,-4,10.7f,-.35f,6,2.92f,-7,2.5f,-11,-.28f);
   DaisyPatch(g,-7.9f,-8.42f,.77f);
   DaisyPatch(g,-2.04f,-2.55f,.58f);
   Oval(g,hem,3.5f,-16.8f,5.9f,3.74f,18);Oval(g,collar,3.5f,-17.6f,5.9f,3.68f,18);
   g.Restore(suit);
   float shoulderX=neckX-.88f;
   float shoulderY=neckY+7.68f;
   // The near sleeve tapers toward its cuff, with the elbow sitting below the line of effort.
   float cuff=edge-6.0f;
   float midX=(cuff+shoulderX)*.5f;
   float midY=(lower+shoulderY)*.5f+.88f+pressure*.56f;
   Bow(g,hem,10.76f,shoulderX,shoulderY+.67f,midX-2,midY+1,midX+2,midY+.5f,cuff-1,lower+.28f);
   Bow(g,pj,10.22f,shoulderX,shoulderY,midX-2,midY+.21f,midX+2,midY-.23f,cuff-1,lower);
   var band=At(g,cuff-1.6f,lower,-6.5f+pressure*2.5f);
   Bean(g,collar,-1.27f,-5.32f,3.45f,10.8f,1.57f);
   g.Restore(band);
   DaisyPatch(g,shoulderX+1.55f,shoulderY+.64f,.78f);
   Parcels(g,n);
   PawTap(g,edge-1.84f,upper,-10,.91f,true);
   PawTap(g,edge-2.23f,lower,4,1.00f,false);
   Oval(g,Alpha(C(0x9D6342),.24),neckX,neckY-.8f,7.22f,1.69f,4);
   HeadAtCollar(g,neckX,neckY,Plush?32.85f:29.05f,7.7f+.85f*pressure+1.05f*breath,95+4*pressure,6+2*breath,blink,1.62f*Si(12*u-.39f),6.35f*Si(12*u-1.1f)+3*swing);
   for(int i=0;i<2;i++){
    float p=Fr(6.0*u/Math.PI-.05+i*.5);
    float fade=Si(Math.PI*p);
    Ellipse(g,Alpha(dim,.30f*fade),-19-5.55f*p,-1.66f-4.7f*p,.8f+1.34f*p,.7f+.85f*p);
   }
   g.Restore(saved);
  }
 }
}
