using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
namespace AgentGlance {
 // Procedural glyphs only. No session text, commands or system data.
 static class CodeFall {
  const string Symbols="0123456789ZHXJMNPRVYF=:<>+-*?/|ｱｲｳｴｵｶｷｸｹｺｻｼｽｾｿﾀﾁﾂﾃﾄﾅﾆﾇﾈﾉﾊﾋﾌﾍﾎﾏﾐﾑﾒﾓﾔﾕﾖﾗﾘﾙﾚﾛﾜﾝ";
  static int Mix(int x){
   unchecked{x^=x>>16;x*=0x45d9f3b;x^=x>>16;x*=0x45d9f3b;x^=x>>16;return x&0x7fffffff;}
  }
  static float Rand(int x){return (Mix(x)&65535)/65535f;}
  static int Floor(double x){return (int)Math.Floor(x);}
  static float Fade(float n){
   n=Math.Max(0,Math.Min(1,n));return n*n*(3-2*n);
  }
  sealed class Glyphs {
   internal readonly int cell,pad;
   internal readonly byte[][] forms;
   internal Glyphs(int cell){
    this.cell=cell;pad=cell/2;
    forms=new byte[Symbols.Length][];
    using(var image=new Bitmap(cell,cell,PixelFormat.Format32bppArgb))
    using(var g=Graphics.FromImage(image))
    using(var latin=new Font("Consolas",15,FontStyle.Regular,GraphicsUnit.Pixel))
    using(var kana=new Font("MS Gothic",15,FontStyle.Regular,GraphicsUnit.Pixel)){
     g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=TextRenderingHint.AntiAlias;
     for(int i=0;i<Symbols.Length;i++){
      char mark=Symbols[i];
      using(var path=new GraphicsPath()){
       Font font=mark<128?latin:kana;
       path.AddString(mark.ToString(),font.FontFamily,(int)font.Style,24,PointF.Empty,StringFormat.GenericTypographic);
       var box=path.GetBounds();float k=Math.Min(cell*.72f/Math.Max(box.Height,14),cell*.58f/Math.Max(8,box.Width));
       g.Clear(Color.Black);var save=g.Save();g.TranslateTransform(cell*.5f,cell*.5f);
       g.ScaleTransform(k,k);g.TranslateTransform(-box.X-box.Width/2,-box.Y-box.Height/2);
       using(var pen=new Pen(Color.White,mark<128?.48f:.45f){LineJoin=LineJoin.Round}){
        g.FillPath(Brushes.White,path);g.DrawPath(pen,path);
       }
       g.Restore(save);g.Flush();
      }
      int[] px=new int[cell*cell];
      var data=image.LockBits(new Rectangle(0,0,cell,cell),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
      Marshal.Copy(data.Scan0,px,0,px.Length);image.UnlockBits(data);
      byte[] glyph= forms[i]=new byte[px.Length];
      for(int p=0;p<px.Length;p++)glyph[p]=(byte)(px[p]&255);
     }
    }
   }
  }
  sealed class Raster:IDisposable {
   internal readonly int size;
   readonly int w,h,top;
   readonly int[] light,tmp,pixels;
   readonly float[] mask;
   readonly Glyphs small,large;
   readonly Bitmap display;
   readonly int[] phosphor=new int[1024];
   internal Raster(int size){
    this.size=size;w=size;h=(int)Math.Round(166*size/240f);top=(int)Math.Round(35*size/240f);
    light=new int[w*h];tmp=new int[w*h];pixels=new int[w*h];mask=new float[w*h];
    display=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
    small=new Glyphs(Math.Max(7,(int)Math.Round(7.6*size/240f)));
    large=new Glyphs(Math.Max(10,(int)Math.Round(10.8*size/240f)));
    for(int y=0;y<h;y++)for(int x=0;x<w;x++){
     float v=y*240f/w,dx=Math.Min(w-1-x,x)*240f/w,dy=Math.Min(y,h-y-1)*240f/w;
     mask[x+y*w]=Fade((dx-6)/15)*Fade((dy-2)/18)*(1-.055f*(y%2));
    }
    for(int i=0;i<phosphor.Length;i++){
     float a=Math.Min(1,i/324f);
     float tip=Fade((i-270)/330f);
     int green=(int)(9+246*Math.Pow(a,.82));
     int red=(int)(3+a*a*32+208*tip);
     int blue=(int)(8+a*106+135*tip);
     phosphor[i]=unchecked((int)0xff000000)|(red<<16)|(green<<8)|blue;
    }
   }
   internal void Compose(double elapsed){
    Array.Clear(light,0,light.Length);
    double t=elapsed%8/8.0;
    // A dim back layer and irregularly spaced, independently phased fronts.
    DrawLayer(small,27,t,true);
    DrawLayer(large,23,t,false);
    int blur=Math.Max(1,(int)Math.Round(size/165f));
    for(int y=0;y<h;y++){
     int o=y*w;
     for(int x=blur;x<w-blur;x++){
      int j=o+x;
      tmp[j]=light[j-blur]+2*light[j]+light[j+blur];
     }
    }
    for(int y=0;y<h;y++)for(int x=0;x<w;x++){
     int j=y*w+x;
     if(x<5*size/240f||x>w-5*size/240f){pixels[j]=0;continue;}
     int bloom=y>=blur&&y<h-blur?((tmp[j-w*blur]+2*tmp[j]+tmp[j+w*blur])>>5):0;
     int value=(int)((light[j]+bloom)*mask[j]);
     pixels[j]=phosphor[Math.Min(1023,value)];
    }
    var data=display.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
    Marshal.Copy(pixels,0,data.Scan0,pixels.Length);display.UnlockBits(data);
   }
   void DrawLayer(Glyphs set,int columns,double t,bool back){
    for(int c=0;c<columns;c++){
     int seed=43+213*c+(back?1513:0);
     int x=(int)Math.Round((c+.5)*w/columns+(Rand(seed+19)-.5)*.12*w/columns);
     int period=(back?33:20)+Mix(seed+1)%(back?13:9);
     int cycles=back?1+Mix(seed+7)%2:2+Mix(seed+7)%3;
     double fall=t*cycles*period+Rand(seed+3)*period;
     int drift=back?2:5+Mix(seed+11)%5;
     int spacing=set.cell;
     int reach=back?10+Mix(seed)%16:10+Mix(seed)%10;
     float power=back?.115f+.08f*Rand(seed+2):.70f+.36f*Rand(seed+8);
     double start=t*drift+Rand(seed+17);
     for(int grid=-1;grid<h/spacing+2;grid++){
      double row=grid+start-Math.Floor(start);
      double d=(fall-row+period*2)%period;
      if(d>period-1)d-=period;
      if(d<-1||d>reach)continue;
      float tip=(float)Math.Exp(-3.15*d*d);
      int ix=grid-Floor(start);
      int key=seed*147+(ix%drift+drift)%drift*41;
      int ticks=back?5:10+Mix(key+9)%12;
      int f=Floor(t*ticks+Rand(key+3))%ticks;
      int pattern=Mix(key*71+f*23);
      float decay=(float)Math.Pow(1-Math.Max(0,d)/reach,1.28);
      float core=decay*(.42f+.52f*Rand(key*31+7))*(.85f+.2f*Rand(pattern+4));
      float energy=(core*279+tip*451)*power;
      if(d<0)energy*=Fade((float)d+1);
      if(energy<2)continue;
      Stamp(x,(float)row*spacing,pattern,energy,set);
     }
    }
   }
   void Stamp(int x,float y,int bits,float energy,Glyphs set){
    int cell=set.cell,offset=Floor(y)-set.pad,origin=x-set.pad;
    if(origin<0||origin+cell>w)return;
    int bottom=(int)(energy*(y-Floor(y))),upper=(int)energy-bottom;
    var glyph=set.forms[bits%set.forms.Length];bool mirror=(bits&256)!=0;
    int first=Math.Max(0,-offset),last=Math.Min(cell,h-1-offset);
    for(int r=first;r<last;r++){
     int pos=(offset+r)*w+origin;int i=r*cell;
     for(int k=0;k<cell;k++){
      int val=glyph[i+(mirror?cell-1-k:k)];
      if(val==0)continue;
      light[pos+k]+=(val*upper)>>8;
      light[pos+k+w]+=(val*bottom)>>8;
     }
    }
   }
   internal void Draw(Graphics g){
    var state=g.Save();g.ResetTransform();
    g.DrawImage(display,new Rectangle(0,top,w,h),0,0,w,h,GraphicsUnit.Pixel);g.Restore(state);
   }
   public void Dispose(){display.Dispose();}
  }
  [ThreadStatic]static Raster buffer;
  internal static void Release(){if(buffer!=null){buffer.Dispose();buffer=null;}}
  internal static void Paint(Graphics g,int size,double t){
   if(buffer==null||buffer.size!=size){
    if(buffer!=null)buffer.Dispose();
    buffer=new Raster(size);
   }
   buffer.Compose(t);buffer.Draw(g);
  }
 }
}
