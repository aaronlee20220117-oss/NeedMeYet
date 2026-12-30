using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Collections.Generic;

namespace AgentGlance {
 enum Kind {Work,Permission,Question,Result,Idle,Error,Review,Ended,Stale}
 sealed class Card {
  internal Kind kind;
  internal Nudge banner;
  internal string title="",time="",hint="",source="Codex";
  internal int running,alerts,agents,hidden,missing;
  internal string lastWork;
  internal bool preview,read,actions,hover,lastSeen;
  internal bool Request{get{return kind==Kind.Permission||kind==Kind.Question;}}
  internal bool Moving{get{return kind==Kind.Work||kind==Kind.Idle;}}
 }
 static partial class PocketFace {
  static Color C(int rgb){return Color.FromArgb((rgb>>16)&255,(rgb>>8)&255,rgb&255);}
  internal static readonly Color ink=C(0x111114),paper=C(0xFCF8E9),dim=C(0xAAA8B0),violet=C(0xA99AFF),
    rim=C(0x26262A),line=C(0x303035),orange=C(0xFF941D),lime=C(0xAEF785),pink=C(0xFFB4DE);
  static readonly Color[] hues={violet,orange,pink,lime,C(0xABBDDF),C(0xFF785A),C(0xFFD16F),dim,C(0xE8E6D4)};
  static readonly string[] a={"at","your","your","all","quiet","check","review","turn","still"};
  static readonly string[] b={"work","call","take","set","now","in","this","over","there"};
  internal static Color Hue(Kind k){return hues[(int)k];}
  internal static GraphicsPath Round(float x,float y,float w,float h,float r){
   var p=new GraphicsPath();p.AddArc(x,y,2*r,2*r,180,90);p.AddArc(x+w-2*r,y,2*r,2*r,270,90);
   p.AddArc(x+w-2*r,y+h-2*r,2*r,2*r,0,90);p.AddArc(x,y+h-2*r,2*r,2*r,90,90);p.CloseFigure();return p;
  }
  static void Fill(Graphics g,Color color,GraphicsPath p){using(var brush=new SolidBrush(color))g.FillPath(brush,p);}
  static void Ellipse(Graphics g,Color c,float x,float y,float rx,float ry){
   using(var brush=new SolidBrush(c))g.FillEllipse(brush,x-rx,y-ry,rx*2,ry*2);
  }
  static Pen Stroke(Color c,float w){return new Pen(c,w){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};}
  // Letter-spacing is set from visible outlines, independent of Windows DPI.
  static FontFamily DisplayFont(string family){try{return new FontFamily(family);}catch(ArgumentException){return new FontFamily("Segoe UI");}}
  static GraphicsPath Word(string s,float size,float gap,string family="Century Gothic",bool bold=true){
   var result=new GraphicsPath(FillMode.Winding);
   using(var font=DisplayFont(family)){
    float x=0;
    foreach(char c in s){
     using(var letter=new GraphicsPath()){
      letter.AddString(c.ToString(),font,bold?1:0,size,PointF.Empty,StringFormat.GenericTypographic);
      var bounds=letter.GetBounds();
      using(var m=new Matrix()){m.Translate(x-bounds.Left,0);letter.Transform(m);}
      result.AddPath(letter,false);x+=bounds.Width+gap;
     }
    }
   }
   return result;
  }
  static void Headline(Graphics g,Kind k,bool missingWork){
   int index=(int)k;
   using(var top=Word(missingWork?"last":a[index],56,3.2f))
   using(var bottom=Word((missingWork?"seen":b[index])+(k==Kind.Question||k==Kind.Stale?"?":"."),56,3.2f)){
    var first=top.GetBounds();var second=bottom.GetBounds();
    float gap=k==Kind.Permission||k==Kind.Question?4:6.5f;
    float combined=first.Height+second.Height+gap;
    float f=Math.Min(1.14f,Math.Min(88/combined,121/Math.Max(first.Width,second.Width)));
    float start=96-combined*f/2;
    DrawWord(g,top,17.5f,start,f,paper);
    DrawWord(g,bottom,17.5f,start+(first.Height+gap)*f,f,Hue(k));
   }
  }
  static void DrawWord(Graphics g,GraphicsPath path,float x,float y,float f,Color color){
   var state=g.Save();var box=path.GetBounds();
   g.TranslateTransform(x,y);g.ScaleTransform(f,f);g.TranslateTransform(-box.Left,-box.Top);
   Fill(g,color,path);
   using(var p=Stroke(color,1.3f))g.DrawPath(p,path);
   g.Restore(state);
  }
  static readonly string SoftTime=TimeFont();
  static string TimeFont(){try{using(var f=new FontFamily("Arial Rounded MT Bold"))return f.Name;}catch(ArgumentException){return "Segoe UI";}}
  static float Text(Graphics g,string str,float x,float cy,float size,Color color,bool bold=false,int align=0,float limit=205,string fontName="Segoe UI"){
   if(String.IsNullOrEmpty(str))return 0;
   using(var path=new GraphicsPath())
   using(var font=new FontFamily(fontName)){
    path.AddString(str,font,bold?1:0,size,PointF.Empty,StringFormat.GenericTypographic);
    var box=path.GetBounds();if(box.Width==0)return 0;
    float f=Math.Min(1,limit/box.Width);var state=g.Save();
    g.TranslateTransform(x-align*box.Width*f/2,cy);g.ScaleTransform(f,f);g.TranslateTransform(-box.Left,-box.Top-box.Height/2);
    Fill(g,color,path);g.Restore(state);return box.Width*f;
   }
  }
  static void Spark(Graphics g,Color color,float x,float y,float r){
   var state=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(r,r);
   using(var p=new GraphicsPath()){
    p.AddBezier(0,-1,.13f,-.2f,.18f,-.16f,.84f,0);
    p.AddBezier(.84f,0,.18f,.16f,.13f,.2f,0,1);
    p.AddBezier(0,1,-.13f,.2f,-.18f,.16f,-.84f,0);
    p.AddBezier(-.84f,0,-.18f,-.16f,-.13f,-.2f,0,-1);p.CloseFigure();Fill(g,color,p);
   }
   g.Restore(state);
  }
  static void Eyes(Graphics g,float x,float open,Kind kind){
   if(kind==Kind.Result||kind==Kind.Idle||kind==Kind.Ended){
    int d=kind==Kind.Result?-1:1;
    using(var pen=Stroke(ink,2.4f))g.DrawBezier(pen,x-3,-1,x-2,-1+d*4,x+2,-1+d*4,x+3,-1);
   }else if(open<.28f){
    using(var pen=Stroke(ink,1.9f))g.DrawLine(pen,x-2,-1.5f,x+2,-1.5f);
   }else{
    Ellipse(g,ink,x,-1.5f,2.35f,3.6f*open);
    if(open>.86f)Ellipse(g,paper,x+.58f,-2.75f,.62f,.62f);
   }
  }
  static void Blossom(Graphics g,Kind k,double seconds){
   var hue=Hue(k);
   double phase=seconds*Math.PI*.5;
   float bounce=(float)Math.Sin(phase*2);
   float blink=(float)Math.Min(1,Math.Abs(seconds%4-2.2)*12);
   float drift=(float)Math.Sin(phase);
   Spark(g,Color.FromArgb(225,paper),211,61,5.8f+1.3f*drift);
   Spark(g,hue,151,125,4.2f-bounce*.8f);
   Ellipse(g,hue,218,71,1.4f,1.4f);
   var state=g.Save();
   g.TranslateTransform(184,95+1.7f*bounce);
   g.ScaleTransform(1+.012f*drift,1+.016f*bounce);
   // The petals rotate behind the face. Overlap hides the inner petal seams.
   var petals=g.Save();g.RotateTransform((float)(seconds*22.5%360)+12);
   for(int i=0;i<8;i++){
    Ellipse(g,hue,0,-20.6f,10.1f,13.2f);g.RotateTransform(45);
   }
   Ellipse(g,hue,0,0,21.5f,21.5f);
   g.Restore(petals);
   g.RotateTransform((k==Kind.Question?-12:k==Kind.Permission?5:-4)+3*drift);
   g.TranslateTransform(-1.3f+drift,-.5f+.7f*bounce);
   Eyes(g,-7,blink,k);Eyes(g,7,blink,k);
   Color blush=Color.FromArgb(160,k==Kind.Question?C(0xF480A8):C(0xFFAB9E));
   Ellipse(g,blush,-12,3.6f,3.1f,1.65f);Ellipse(g,blush,12,3.6f,3.1f,1.65f);
   using(var pen=Stroke(ink,1.9f)){
    if(k==Kind.Permission||k==Kind.Question)Ellipse(g,ink,0,5,2.1f,2.55f);
    else if(k==Kind.Error||k==Kind.Review)g.DrawBezier(pen,-3,6,-2,3,2,3,3,6);
    else if(k==Kind.Idle||k==Kind.Ended)g.DrawLine(pen,-2,5,2,5);
    else g.DrawBezier(pen,-3.6f,3.5f,-2.2f,7.7f,2.2f,7.7f,3.6f,3.5f);
   }
   g.Restore(state);
  }
  internal static Rectangle Dirty(int size){
   float f=size/240f;return Rectangle.FromLTRB((int)(143*f),(int)(49*f),(int)Math.Ceiling(225*f),(int)Math.Ceiling(136*f));
  }
  internal static void PaintPetals(Graphics g,int size,Card v,double t){
   var state=g.Save();g.SmoothingMode=SmoothingMode.AntiAlias;
   g.ScaleTransform(size/240f,size/240f);
   if(v.kind==Kind.Idle)Blossom(g,v.kind,v.Moving?t*.4:0);else Kitten(g,v.kind,v.Moving?t%6:0,v.running);
   g.Restore(state);
  }
  static void Title(Graphics g,Card card,float scale,Box owner){
   bool note=!String.IsNullOrEmpty(card.hint);
   int left=(int)Math.Round(16.3f*scale);
   if(card.kind!=Kind.Idle){
    var area=Rectangle.FromLTRB(left,(int)Math.Round((note?143:146)*scale),
      left+(int)(205*scale),(int)Math.Round((note?177:194)*scale));
    owner.PaintName(g,area,17*scale,12.5f*scale,(note?161.5f:170)*scale);
   }
   if(card.kind!=Kind.Idle&&!note)return;
   var state=g.Save();
   try{
    g.ResetTransform();g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
    using(var format=TitleLayout.Format()){
     if(card.kind==Kind.Idle){
      using(var big=TitleLayout.FontAt(17*scale))
      using(var brush=new SolidBrush(paper))g.DrawString(card.title,big,brush,left,(float)Math.Round((note?161.5f:170)*scale-big.GetHeight(g)/2),format);
     }
     if(note){
      using(var hint=new Font("Microsoft YaHei UI",11.8f*scale,FontStyle.Regular,GraphicsUnit.Pixel))
      using(var minor=new SolidBrush(card.Request?Hue(card.kind):dim)){
       float y=owner.NameLayout!=null&&owner.NameLayout.Second.Length>0?185f:181.5f;
       g.DrawString(card.hint,hint,minor,left,(float)Math.Round(y*scale-hint.GetHeight(g)/2),format);
      }
     }
    }
   }finally{g.Restore(state);}
  }
  static void Counter(Graphics g,Color col,string value,float x,float maxWidth){
   Ellipse(g,col,x+2.8f,214,2.8f,2.8f);
   Text(g,value,x+11,214,12.3f,paper,false,0,maxWidth,"Microsoft YaHei UI");
  }
  internal static void Foot(Graphics g,Card v){
   using(var pen=new Pen(line,.85f))g.DrawLine(pen,17,195.5f,223,195.5f);
   if(v.actions){
    // Leave the previous subagent hit target for the fold button.
    using(var pen=new Pen(line,1)){
     g.DrawLine(pen,78,206,78,222);g.DrawLine(pen,152,206,152,222);
    }
   }else{
    if(v.running>0)Counter(g,violet,v.running+" 进行中",17,59);
    if(v.alerts>0)Counter(g,orange,v.alerts+" 提醒",v.running>0?97:17,51);
    if(v.agents>0)Text(g,v.agents+" 子代理",209,214,11.5f,dim,false,2,54,"Microsoft YaHei UI");
    if(v.kind==Kind.Idle&&v.running+v.alerts==0)Text(g,v.missing>0||!String.IsNullOrEmpty(v.lastWork)?v.lastWork:"等待新任务",17,214,12,dim,false,0,193,"Microsoft YaHei UI");
    using(var pen=Stroke(dim,1.5f))g.DrawLines(pen,new[]{new PointF(218,210.5f),new PointF(221.5f,214),new PointF(218,217.5f)});
   }
  }
  internal static Rectangle KittenArea(int size){float k=size/240f;return Rectangle.FromLTRB((int)(139*k),(int)(41*k),(int)Math.Ceiling(228*k),(int)Math.Ceiling(143*k));}
  static void HeadBar(Graphics g,Card v,bool softType){
    Text(g,v.source,17,26,11,paper,true,0,34);
    float tx=56;
    float tw=Text(g,v.time,tx,26,14.2f,paper,!softType,0,79,softType?SoftTime:"Segoe UI");
    if(v.kind==Kind.Result)Text(g,"收到",tx+tw+6,26,10.7f,dim,false,0,24,"Microsoft YaHei UI");
    if(v.hover){
     using(var p=Stroke(dim,1.5f)){
      g.DrawLine(p,151,29,160,29);g.DrawLine(p,179,21,188,30);g.DrawLine(p,188,21,179,30);
     }
    }else if(v.banner!=Nudge.None&&v.Moving&&!v.preview){
     BreakBadge(g,v.banner);
    }else{
     if(v.lastSeen)Text(g,"上次确认",192,26,10,dim,false,2,62,"Microsoft YaHei UI");
     else if(v.missing>0&&v.running+v.alerts>0)
      Text(g,"另 "+v.missing+" 个待确认",192,26,9.3f,dim,false,2,62,"Microsoft YaHei UI");
     else Text(g,v.preview?"PREVIEW":"LIVE",192,26,9.3f,dim,true,2);
    }
    for(int n=0;n<3;n++)Ellipse(g,paper,204+n*7,26,1.6f,1.6f);
  }
  internal static void PaintLayer(Graphics g,int size,Card v,Box owner){
   float scale=size/240f;
   var saved=g.Save();
   try{
    g.Clear(rim);g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(scale,scale);
    using(var p=Round(4,4,232,232,16))
    using(var edge=new Pen(C(0x404044),.75f)){Fill(g,ink,p);g.DrawPath(edge,p);}
    HeadBar(g,v,v.kind!=Kind.Idle);
    if(v.lastSeen)Headline(g,Kind.Idle,true);
    else if(v.kind==Kind.Idle)Headline(g,v.kind,v.missing>0&&v.alerts==0);else RoundHeading(g,v.kind);
    Title(g,v,scale,owner);Foot(g,v);
   }finally{g.Restore(saved);}
  }
 }
}

