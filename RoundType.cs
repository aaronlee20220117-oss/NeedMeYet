using System;
using System.Drawing;
using System.Drawing.Drawing2D;
namespace AgentGlance {
 // Hand-drawn, single-storey letters on a common 18 unit x-height.
 // Stroke width is part of the type design, including the punctuation.
 static class RoundType {
  static string BodyName(){
   try{using(var f=new FontFamily("HarmonyOS Sans SC"))return f.Name;}catch(ArgumentException){return "Microsoft YaHei UI";}
  }
  static readonly string face=BodyName();
  internal static void Caption(Graphics g,string text,float size,Rectangle bounds,float cy,Color fill,float weight=.048f){
   if(String.IsNullOrEmpty(text))return;
   using(var font=new FontFamily(face))
   using(var path=new GraphicsPath())
   using(var brush=new SolidBrush(fill))
   using(var p=new Pen(fill,size*weight){LineJoin=LineJoin.Round,StartCap=LineCap.Round,EndCap=LineCap.Round}){
    path.AddString(text,font,0,size,PointF.Empty,StringFormat.GenericTypographic);
    var r=path.GetBounds();if(r.Width<=0)return;
    float k=Math.Min(1,(bounds.Width-2)/(r.Width+size*.06f));
    var state=g.Save();g.SmoothingMode=SmoothingMode.AntiAlias;
    g.TranslateTransform(bounds.Left+1,cy);g.ScaleTransform(k,k);g.TranslateTransform(-r.Left,-r.Y-r.Height/2);
    g.FillPath(brush,path);g.DrawPath(p,path);g.Restore(state);
   }
  }
  static void Line(GraphicsPath p,float x,float y,float x1,float y1){p.StartFigure();p.AddLine(x,y,x1,y1);}
  static void Curve(GraphicsPath p,params float[] a){
   p.StartFigure();
   for(int i=0;i+7<a.Length;i+=6)p.AddBezier(a[i],a[i+1],a[i+2],a[i+3],a[i+4],a[i+5],a[i+6],a[i+7]);
  }
  static void Dot(GraphicsPath p,float x,float y){p.AddEllipse(x-.42f,y-.42f,.84f,.84f);}
  static int Glyph(GraphicsPath p,char c){
   switch(c){
    case 'a':p.AddEllipse(0,0,17,18);Line(p,17,.4f,17,18);return 17;
    case 'b':p.AddEllipse(0,0,17.5f,18);Line(p,0,-8,0,18);return 18;
    case 'c':Curve(p,14,1.7f,8,-2.7f,0,1,0,9,0,16,7,21,14,16);return 14;
    case 'd':p.AddEllipse(0,0,17.5f,18);Line(p,17.5f,-8,17.5f,18);return 18;
    case 'e':Curve(p,14.7f,16,8,20.7f,0,17.7f,0,9,0,-3.5f,17.6f,-3.5f,17.6f,9);p.AddLine(17.6f,9,1,9);return 18;
    case 'f':Curve(p,4,18,4,12,4,6,4,0,4,-6,7,-9,12,-8);Line(p,0,2,11,2);return 12;
    case 'g':p.AddEllipse(0,0,17,17);Curve(p,17,.5f,17,6,17,12,17,17,17,26,9,29,2.5f,24);return 17;
    case 'h':Line(p,0,-8,0,18);Curve(p,0,8,0,-2,15.5f,-3.5f,15.5f,7);p.AddLine(15.5f,7,15.5f,18);return 16;
    case 'i':Line(p,0,.8f,0,18);Dot(p,0,-8.5f);return 0;
    case 'j':Curve(p,4,1,4,6,4,11,4,17,4,23,3,25,-1,26);Dot(p,4,-8.5f);return 4;
    case 'k':Line(p,0,-8,0,18);Line(p,1,11,14,0);Line(p,6,7,15,18);return 15;
    case 'l':Line(p,0,-8,0,18);return 0;
    case 'm':Line(p,0,0,0,18);Curve(p,0,8,0,-2.6f,13,-2.6f,13,7.5f);p.AddLine(13,7.5f,13,18);
     Curve(p,13,8,13,-2.6f,26,-2.6f,26,7.5f);p.AddLine(26,7.5f,26,18);return 26;
    case 'n':Line(p,0,0,0,18);Curve(p,0,8,0,-2.7f,16,-3.2f,16,7.5f);p.AddLine(16,7.5f,16,18);return 16;
    case 'o':p.AddEllipse(0,0,18,18);return 18;
    case 'p':p.AddEllipse(0,0,17,18);Line(p,0,.5f,0,26);return 17;
    case 'q':p.AddEllipse(0,0,17,18);Line(p,17,0,17,26);return 17;
    case 'r':Line(p,0,0,0,18);Curve(p,0,10,0,4,4,0,10,0);return 10;
    case 's':Curve(p,13,1.4f,8,-1.2f,0,-.4f,.6f,5,.9f,10,14,7.6f,14,13.2f,14,18.8f,5,19.2f,0,16.7f);return 14;
    case 't':Line(p,4,-6,4,11);Curve(p,4,11,4,16,6,18,11,17.6f);Line(p,0,.8f,11,.8f);return 11;
    case 'u':Line(p,16,0,16,18);Curve(p,0,0,0,3,0,7,0,10,0,21,16,20.8f,16,10);return 16;
    case 'v':Line(p,0,0,8,18);p.AddLine(8,18,16,0);return 16;
    case 'w':p.StartFigure();p.AddLines(new[]{new PointF(0,0),new PointF(5.4f,18),new PointF(12.8f,1.5f),new PointF(20,18),new PointF(25.5f,0)});return 26;
    case 'x':Line(p,0,0,15,18);Line(p,0,18,15,0);return 15;
    case 'y':Curve(p,0,0,0,3,0,6,0,9,0,19,16,20,16,9);Curve(p,16,0,16,5,16,12,16,17,16,26,8,28,2,24.8f);return 16;
    case 'z':Line(p,0,.5f,14,.5f);p.AddLine(14,.5f,0,17.5f);p.AddLine(0,17.5f,14,17.5f);return 14;
    case '.':Dot(p,0,18);return 0;
    case '?':Curve(p,0,-2,3,-11,16,-9,16,-1,16,5,8,4,8,9);Dot(p,8,18);return 16;
    case '!':Line(p,0,-7,0,8);Dot(p,0,18);return 0;
    case '0':Curve(p,9,-9,2,-9,0,-3,0,4.5f,0,12,2,18,9,18,16,18,18,12,18,4.5f,18,-3,16,-9,9,-9);p.CloseFigure();return 18;
    case '1':Line(p,4,-4,11,-9);p.AddLine(11,-9,11,18);return 18;
    case '2':Curve(p,0,-3,3,-12,17,-11,17,-2,17,6,2,10,.4f,18);p.AddLine(.4f,18,17,18);return 18;
    case '3':Curve(p,1,-5,5,-12,17,-10,17,-2,17,2,13,4,8,4);Curve(p,8,4,22,4,20,18,9,18,5,18,2,16,0,14);return 18;
    case '4':Line(p,11,-9,0,8);p.AddLine(0,8,19,8);Line(p,15,0,15,18);return 19;
    case '5':Line(p,16,-8.5f,2,-8.5f);p.AddLine(2,-8.5f,1,3);Curve(p,1,3,8,-1,18,1,18,9.5f,18,18,7,21,0,15);return 18;
    case '6':p.AddEllipse(0,1.5f,17.5f,16.5f);Curve(p,0,9,0,-2,6,-11,15,-8);return 18;
    case '7':Line(p,0,-8.5f,18,-8.5f);p.AddLine(18,-8.5f,6,18);return 18;
    case '8':p.AddEllipse(1,-9,16,13);p.AddEllipse(0,4,18,14);return 18;
    case '9':p.AddEllipse(.5f,-9,17.5f,16.5f);Curve(p,18,-1,18,10,13,20,3,17.5f);return 18;
    case ':':Dot(p,0,-1);Dot(p,0,11);return 0;
    default:return 6;
   }
  }
  // The vocabulary here is fixed by the app, never a private session name.
  static readonly System.Collections.Generic.Dictionary<string,GraphicsPath> words=new System.Collections.Generic.Dictionary<string,GraphicsPath>();
  static readonly System.Collections.Generic.Dictionary<string,PointF[]> dots=new System.Collections.Generic.Dictionary<string,PointF[]>();
  static GraphicsPath Shape(string text){
   GraphicsPath path;
   if(words.TryGetValue(text,out path))return path;
   path=new GraphicsPath();float x=0;char last=' ';
   var marks=new System.Collections.Generic.List<PointF>();
   foreach(char c in text){
    if(c=='.'&&"owvr".IndexOf(last)>=0)x-=2;
    if(c=='o'&&"wr".IndexOf(last)>=0)x-=1.9f;
    using(var one=new GraphicsPath())
    using(var mat=new Matrix()){
     int w=Glyph(one,c);
     if(c=='.'||c=='!'||c=='?')marks.Add(new PointF(x+(c=='?'?8:0),18));
     if(c=='i'||c=='j')marks.Add(new PointF(x+(c=='j'?4:0),-8.5f));
     mat.Translate(x,0);one.Transform(mat);if(one.PointCount>0)path.AddPath(one,false);
     x+=w+9.5f;
    }
    last=c;
   }
   dots.Add(text,marks.ToArray());words.Add(text,path);return path;
  }
  internal static void Word(Graphics g,string s,Color color,float left,float cy,float maxWidth,float maxHeight,float weight=6.45f){
   using(var p=new Pen(color,weight){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
    var path=Shape(s);var r=path.GetBounds();
    if(s.Length==1&&Char.IsDigit(s[0]))r=new RectangleF(0,-9,18,27);
    float factor=Math.Min(maxWidth/(r.Width+weight),maxHeight/(r.Height+weight));
    var saved=g.Save();g.TranslateTransform(left,cy);g.ScaleTransform(factor,factor);
    g.TranslateTransform(-r.Left+weight/2,-r.Top-r.Height/2);g.DrawPath(p,path);
    if(dots[s].Length>0)using(var brush=new SolidBrush(color)){
     foreach(var z in dots[s])g.FillEllipse(brush,z.X-weight/2,z.Y-weight/2,weight,weight);
    }
    g.Restore(saved);
   }
  }
 }
}
