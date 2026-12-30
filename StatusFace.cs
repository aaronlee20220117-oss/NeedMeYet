using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Diagnostics;

namespace AgentGlance {
 partial class Box {
  internal static readonly Color caseColor=PocketFace.rim,black=PocketFace.ink,cream=PocketFace.paper,
   soft=PocketFace.dim,lilac=PocketFace.violet,amber=PocketFace.orange,pink=PocketFace.pink,
   finish=PocketFace.lime,coral=PocketFace.Hue(Kind.Error),reviewGold=PocketFace.Hue(Kind.Review),unknown=PocketFace.Hue(Kind.Stale);
  internal int Tool=-1,Hidden;
  internal bool Hover,Paused,Partial,Actions;
  internal Stopwatch Motion;
  internal double Frozen;
  double MotionTime(DateTime now){return Motion==null?now.TimeOfDay.TotalSeconds:Paused?Frozen:Motion.Elapsed.TotalSeconds;}
  internal bool UsesCard(DateTime now){
   return !History&&(Task==null?Skin==Scenes.FlowerId:Skin==0||Task.ResultId!=null||Model.Status(Task,now)!="work");
  }
  internal bool HasStar(DateTime now){return !History&&Skin==0&&Task!=null&&Model.IsWorking(Task,now);}
  internal bool HasFlower(DateTime now){return HasStar(now)||!History&&Task==null&&Skin==Scenes.FlowerId;}
  internal Rectangle MotionArea{get{return Task==null?PocketFace.Dirty(Width):PocketFace.KittenArea(Width);}}
  internal static GraphicsPath Round(float x,float y,float w,float h,float r){
   return PocketFace.Round(x,y,w,h,r);
  }
  static void Fill(Graphics g,Color c,GraphicsPath p){using(var b=new SolidBrush(c))g.FillPath(b,p);}
  // Never draw a title supplied by an event. Retain unknown and estimated
  // times verbatim, including the v0.22 freshness and start evidence rules.
  internal Card PocketData(DateTime now){
   var card=new Card{running=TaskCount,alerts=AlertCount,agents=Subagents,hidden=Hidden,
    actions=Actions,preview=Demo,hover=Hover,missing=MissingCount,lastWork=LastWorkLabel};
   if(!History&&!Demo)card.banner=Banner;
   if(Task==null){
    card.kind=Kind.Idle;card.time=now.ToString("HH:mm");
    card.title=AlertCount>0?"提醒已隐藏":MissingCount>0?"正在重新获取状态":"暂时空闲";
    if(MissingCount>0&&AlertCount==0&&Actions)card.hint=LastWorkLabel;
    if(AlertCount>0)card.hint="点击标题可恢复";
    return card;
   }
   card.title=(Demo?Task.Title:LiveTitle)??"";
   card.source=Task.Source=="Codex"?"Codex":Demo&&Task.Source=="Claude"?"Claude":"";
   if(Task.State=="last-confirmed"&&!History&&!Demo){
    card.kind=Kind.Stale;card.lastSeen=true;
    card.time=Task.Last.ToString(Task.Last.Date==now.Date?"HH:mm:ss":"MM-dd HH:mm",System.Globalization.CultureInfo.InvariantCulture);
    card.hint=MissingCount>1?"上次确认 "+MissingCount+" 个进行中 · 等待更新":"上次确认进行中 · 等待更新";
    return card;
   }
   string s=Model.Status(Task,now);
   if(Task.ResultId!=null){
    card.kind=Kind.Result;card.time=Task.Last.ToString("HH:mm:ss");card.read=Task.Read;
    card.hint=Task.Read?"结果已读":"新结果 · 未读";return card;
   }
   string label=LiveElapsed(Task,now,Demo);
   card.time=label.EndsWith("m",StringComparison.Ordinal)&&!Estimated(label)?label.Substring(0,label.Length-1)+" min":label;
   switch(s){
    case "work":card.kind=Kind.Work;break;
    case "approval":
     card.kind=Kind.Permission;
     // Only these fixed labels may reach the display. Never echo the payload.
     switch(Task.Reason){
      case "Command permission":card.hint="命令待批准";break;
      case "File permission":card.hint="文件操作待批准";break;
      case "Tool permission":card.hint="工具调用待批准";break;
      default:card.hint="等待你的批准";break;
     }
     break;
    case "question":card.kind=Kind.Question;card.hint="等待你的回复";break;
    case "review":card.kind=Kind.Review;card.hint="执行结果未确认";break;
    case "error":card.kind=Kind.Error;card.hint="运行失败";break;
    case "ended":card.kind=Kind.Ended;card.hint="回合已结束";break;
    default:card.kind=Kind.Stale;card.hint="状态未知";break;
   }
   return card;
  }
  void PaintFrame(PaintEventArgs e){
   int side=Math.Min(ClientSize.Width,ClientSize.Height);
   var now=DateTime.Now;
   if(HasFlower(now)&&MotionArea.Contains(e.ClipRectangle)){
    using(var b=new SolidBrush(black))e.Graphics.FillRectangle(b,e.ClipRectangle);
    PocketFace.PaintPetals(e.Graphics,side,new Card{kind=Task==null?Kind.Idle:Kind.Work,running=TaskCount},MotionTime(now));
   }else PaintAt(e.Graphics,side,now);
  }
  void DrawTools(Graphics g){
   if(Actions){
    using(var brush=new SolidBrush(black))g.FillRectangle(brush,10,251,284,42);
    using(var pen=new Pen(PocketFace.line,1))g.DrawLine(pen,143,260,143,282);
   }
   if(!Hover)return;
   using(var b=new SolidBrush(black))g.FillRectangle(b,238,6,58,29);
   using(var pen=new Pen(Tool==1?cream:soft,1.6f))g.DrawLine(pen,243,24,254,24);
   using(var pen=new Pen(Tool==2?cream:soft,1.6f)){
    g.DrawLine(pen,272,16,282,26);g.DrawLine(pen,272,26,282,16);
   }
  }
 }
}
