using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
namespace AgentGlance {
 static partial class PocketFace {
  // Use the original transparent, high-resolution application mark. Decode
  // it once, then draw it directly at the current device-pixel scale.
  static class ClockLogo {
   internal static readonly Bitmap Head=Load();
   static Bitmap Load(){
    // WinForms Icon.ToBitmap does not decode every PNG-backed ICO frame.
    using(var reader=new System.IO.BinaryReader(typeof(Brand).Assembly.GetManifestResourceStream("NeedMeYet.ico"))){
     reader.BaseStream.Position=4;
     int count=reader.ReadUInt16();
     for(int i=0;i<count;i++){
      reader.BaseStream.Position=6+16*i;
      if(reader.ReadUInt16()!=0)continue; // ICO encodes 256 x 256 as two zero bytes.
      reader.BaseStream.Position=14+16*i;
      int length=reader.ReadInt32(),offset=reader.ReadInt32();
      reader.BaseStream.Position=offset;
      using(var bytes=new System.IO.MemoryStream(reader.ReadBytes(length)))
      using(var original=Image.FromStream(bytes))return new Bitmap(original);
     }
    }
    using(var fallback=Brand.AtSize(64))return fallback.ToBitmap();
   }
  }
  static void Clock(Graphics g,float u,DateTime now){
   float y=74+1.85f*Co(2*u);
   var head=At(g,120,y,-2+4*Si(u));
   g.InterpolationMode=InterpolationMode.HighQualityBicubic;
   g.PixelOffsetMode=PixelOffsetMode.Half;
   g.DrawImage(ClockLogo.Head,new RectangleF(-36,-36,72,72),
     new RectangleF(0,0,ClockLogo.Head.Width,ClockLogo.Head.Height),GraphicsUnit.Pixel);
   g.Restore(head);
   for(int j=0;j<2;j++){
    float x=j==0?53:184;
    Shine(g,j==0?lavender:butter,x,70+8*Si(j+2*u),7,3*u+j);

   }
   for(int d=-1;d<=1;d+=2){
    float px=120+d*21,py=y+25.7f+.72f*Si(u*2+d);
    Oval(g,C(0xFFCD96),px,py,8,6,-d*13);
    for(int i=-1;i<=1;i++)Stick(g,C(0xD99878),.95f,px+i*3,py+2,px+i*3,py+4);
   }
   string stamp=now.ToString("HHmm",CultureInfo.InvariantCulture);
   for(int i=0;i<4;i++){
    float left=20+i*44+(i>1?26:0);
    RoundType.Word(g,stamp[i].ToString(),i<2?paper:lavender,left,136,38.7f,48,6.6f);
   }
   float p=.79f+.21f*Si(u*6);
   Ellipse(g,Alpha(pink,p),118,128,4.5f,4.5f);
   Ellipse(g,Alpha(pink,p),118,143,4.5f,4.5f);
   for(int i=0;i<12;i++)Ellipse(g,i<=now.Second/5?lavender:C(0x393747),54+i*12,178,i==now.Second/5?3:1.65f,i==now.Second/5?3:1.65f);
  }
  static void Daisy(Graphics g,float x,float y,float r,float phase,Color petal){
   var s=At(g,x,y,10*Si(phase));
   for(int j=0;j<6;j++){Ellipse(g,petal,0,-.57f*r,.39f*r,.49f*r);g.RotateTransform(60);}
   Ellipse(g,butter,0,0,.37f*r,.37f*r);g.Restore(s);
  }
  static void Planter(Graphics g,Box box,float u){
   int blooms=Math.Min(12,Math.Max(0,box.Stops));
   var pot=At(g,-25,-7);
   Ellipse(g,C(0x2C262B),145,179,66,5);
   for(int j=0;j<9;j++){
    float x=99+j*11;
    Leaf(g,x,132,-57+j*14+5*Si(2*u+j),j==4?53:25+j%4*6,18,j%2==0?C(0x62B48B):C(0x9BE39F));
   }
   var petals=new[]{paper,pink,paper,pink,paper,pink};
   for(int i=0;i<blooms;i++){
    int band=blooms<=5?0:i/6,columns=blooms<=5?blooms:Math.Min(6,blooms-band*6);
    float x=154+((i%6)-(columns-1)*.5f)*(columns<=3?22:16)+2*Si(2*u+i);
    float y=86+band*19+6*Co(i*2.35f)+2*Si(2*u+i);
    if(x<126)y=Math.Max(91+band*17,y);
    float r=blooms<=3?13:blooms<=6?9.8f:8.6f;
    Bow(g,C(0x72B68D),2,143+(x-145)*.5f,132,x-5,122,x+4,y+5,x,y);
    Daisy(g,x,y,r,2*u+i,petals[i%6]);
   }
   if(blooms==0){
    float x=157+4*Si(u*2);
    Bow(g,jade,3,147,125,146,104,x,95,x,80);
    Leaf(g,x,82,50,26,16,jade);Leaf(g,x,82,-50,18,13,lime);
   }
   Blob(g,C(0xED9D86),97,130,98,145,104,170,116,176,130,181,161,181,174,176,187,169,191,150,193,130);
   Bean(g,C(0xFFBEA6),91,122,108,15,7.5f);
   Stick(g,C(0xFFDED1),2.5f,100,126,122,126);
   Smile(g,144,154,1.19f,u*2,0,Si(u));
   var fly=At(g,78+8*Co(u),96+6*Si(2*u),-16);
   for(int d=-1;d<=1;d+=2){
    Oval(g,butter,d*(4.8f+2*Si(u*13)),-2,4+2*Si(u*13),7,d*37);
    Oval(g,peach,d*3,4,3.8f,4.2f,-d*30);
   }
   Stick(g,deep,2,0,-2,0,4);g.Restore(fly);g.Restore(pot);
  }

 }
}

