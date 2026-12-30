using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;

namespace AgentGlance {
 // This path constructs no live window, event reader or title lookup.
 static class ThemePreview {
  static readonly Color label=Color.FromArgb(245,244,227),purple=Color.FromArgb(188,175,255),
    green=Color.FromArgb(166,244,132);
  static void Caption(Graphics g,string name,int size,Color color,int x,int y,int scale){
   using(var f=new Font("Microsoft YaHei UI",size*scale,FontStyle.Bold,GraphicsUnit.Pixel))
   using(var b=new SolidBrush(color))g.DrawString(name,f,b,x*scale,y*scale);
  }
  internal static Bitmap Sheet(int scale,DateTime now){
   var sheet=new Bitmap(1008*scale,1172*scale);
   sheet.SetResolution(96*scale,96*scale);
   using(var g=Graphics.FromImage(sheet)){
    g.Clear(Color.FromArgb(19,23,26));g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
    Caption(g,Brand.Name,27,label,22,18,scale);
    Caption(g,"0.38  /   动画主题",17,purple,221,30,scale);
    Caption(g,"PREVIEW ·    示例数据",16,label,797,31,scale);
    int size=304*scale;
    using(var panel=new Bitmap(size,size))
    using(var layer=Graphics.FromImage(panel))
    using(var box=new Box{Demo=true,Stops=9}){
     for(int i=0;i<9;i++){
      int x=24+i%3*328,y=78+i/3*364;
      bool work=i<3;
      box.Skin=work?i+1:i-3;
      box.Task=work?new TaskInfo{Source="Codex",Title="整理项目资料",Start=now.AddMinutes(-6),Last=now,State="work"}:null;
      box.TaskCount=work?2:0;box.Subagents=i==0?1:0;box.WaitCount=i==2?1:0;
      box.Total=box.TaskCount+box.WaitCount;box.Index=box.WaitCount+1;
      box.PaintAt(layer,size,now);
      g.DrawImage(panel,new Rectangle(x*scale,y*scale,size,size),0,0,size,size,GraphicsUnit.Pixel);
      Caption(g,work?Scenes.Work[box.Skin]:Scenes.Idle[box.Skin],20,label,x-1,y+314,scale);
      Caption(g,work?"工作画面":"待机画面",16,work?purple:green,x+234,y+318,scale);
     }
    }
   }
   return sheet;
  }
  internal static void Export(string destination,bool frames){
   DateTime sample=new DateTime(2026,11,6,9,41,27);
   if(frames)Directory.CreateDirectory(destination);
   for(int i=0;i<(frames?40:1);i++){
    string file=frames?Path.Combine(destination,"theme-"+i.ToString("D2")+".png"):destination;
    using(var sheet=Sheet(frames?1:2,sample.AddMilliseconds(i*100)))
    using(var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write))sheet.Save(stream,ImageFormat.Png);
   }
  }
 }
}
