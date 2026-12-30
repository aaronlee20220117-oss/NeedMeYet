using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace AgentGlance {
 // Diagnostic-only projection. No strings supplied by the sources, account
 // data, exception messages, names, IDs or activity history are retained.
 enum FeedIssue { Initial, None, Missing, Invalid, Access, Decrypt, Older, Fault }
 enum FeedPhase { Ready, Catalog, Metadata, Desktop }
 enum SourceTone { Quiet, Good, Partial, Failed }
 sealed class HookEvidence {
  internal DateTime Last;
  internal bool Available,Issue;
  internal void Event(string type,string time,DateTime utc){
   switch(type){
    case "SessionStart":case "SessionEnd":case "UserPromptSubmit":case "PreToolUse":
    case "PostToolUse":case "PostToolUseFailure":case "PermissionRequest":case "Stop":
    case "SubagentStart":case "SubagentStop":case "StopFailure":case "Interrupt":
    case "Elicitation":case "ElicitationResult":break;
    default:return;
   }
   DateTime value;
   if(!DateTime.TryParseExact(time,"o",CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out value)||
      value.Kind==DateTimeKind.Unspecified)return;
   var at=value.ToUniversalTime();
   if(at<=utc&&at>Last)Last=at;
  }
 }
 struct SideFacts {
  internal int Expected,Rows,Docs,Ambiguous;
  internal bool Obscured;
  internal DateTime Last;
  internal void Include(DesktopConversation.View view,bool ambiguous,bool obstructed=false){
   Expected++;
   if(ambiguous){Ambiguous++;return;}
   if(view==null){Obscured|=obstructed;return;}
   if(view.DocumentOnly)Docs++;else Rows++;
  }
 }
 struct ConnectionFacts {
  internal FeedIssue List;
  internal FeedPhase Phase;
  internal DateTime Stamp,LocalRead,SideRead,Started;
  internal bool PreBoot,LocalOK,NoAnchor,LocalKnown,SideKnown,Client,ReadIssue,Interrupted,Unavailable;
  internal SideFacts Local,Cloud;
 }
 sealed class ConnectionProbe {
  readonly object gate=new object();
  ConnectionFacts facts;
  internal ConnectionFacts Snapshot(){lock(gate)return facts;}
  internal void Begin(DateTime utc){
   lock(gate){facts.Started=utc;facts.Phase=FeedPhase.Catalog;}
  }
  internal void Catalog(DesktopCatalog catalog,DateTime boot){
   lock(gate){
    facts.List=catalog.Full?FeedIssue.None:FeedIssue.Missing;
    if(catalog.Full){facts.Stamp=catalog.Stamp;facts.PreBoot=catalog.Stamp<boot;}
    facts.Phase=FeedPhase.Metadata;
   }
  }
  internal void Metadata(bool success,bool noAnchor,DateTime observed){
   lock(gate){
    facts.LocalKnown=true;facts.LocalOK=success;facts.NoAnchor=noAnchor;
    if(success)facts.LocalRead=observed;
    facts.Phase=FeedPhase.Desktop;
   }
  }
  internal void Finish(SideFacts local,SideFacts cloud,bool client,bool readIssue,DateTime observed){
   lock(gate){
    local.Last=local.Rows+local.Docs>0?observed:facts.Local.Last;
    cloud.Last=cloud.Rows+cloud.Docs>0?observed:facts.Cloud.Last;
    facts.Local=local;facts.Cloud=cloud;facts.Client=client;facts.ReadIssue=readIssue;
    facts.SideRead=observed;facts.SideKnown=true;facts.Interrupted=false;
    facts.Phase=FeedPhase.Ready;
   }
  }
  internal void Failure(Exception e,bool older){
   lock(gate){
    if(facts.Phase==FeedPhase.Catalog){
     facts.List=e is FileNotFoundException?FeedIssue.Missing:older?FeedIssue.Older:e is UnauthorizedAccessException?FeedIssue.Access:
      e is CryptographicException?FeedIssue.Decrypt:
      (e is InvalidDataException||e is FormatException||e is DecoderFallbackException)?FeedIssue.Invalid:FeedIssue.Fault;
    }
    if(facts.Phase!=FeedPhase.Desktop){facts.LocalKnown=true;facts.LocalOK=false;facts.NoAnchor=false;}
    facts.Interrupted=true;facts.Phase=FeedPhase.Ready;
   }
  }
 }
 sealed class SourceLine {
  internal readonly string Name,Status,When,Detail;
  internal readonly SourceTone Tone;
  internal SourceLine(string name,SourceTone tone,string status,string label,DateTime when,DateTime now,string detail){
   Name=name;Tone=tone;Status=status;Detail=detail;
   When=label+"   "+(when==DateTime.MinValue||when>now?"—":when.ToLocalTime().ToString("yyyy-MM-dd  HH:mm:ss",CultureInfo.InvariantCulture));
  }
 }
 static class ConnectionReport {
  const string unknown="原因未确认";
  static bool Late(DateTime when,DateTime now){return when!=DateTime.MinValue&&(when>now||now-when>=TimeSpan.FromSeconds(5));}
  static SourceLine List(ConnectionFacts f,DateTime now,bool stalled){
   var label="上次同步采样";
   if(f.Unavailable)return new SourceLine("官方会话名单",SourceTone.Failed,"未连接",label,f.Stamp,now,"桌面采集未启动 · "+unknown);
   string reason=null;
   if(stalled&&f.Phase==FeedPhase.Catalog)reason="名单读取已超过 5 秒";
   else switch(f.List){
    case FeedIssue.Initial:return new SourceLine("官方会话名单",SourceTone.Quiet,"待确认",label,f.Stamp,now,"尚无可信快照 · "+unknown);
    case FeedIssue.Missing:reason="未发现可用快照 · "+unknown;break;
    case FeedIssue.Invalid:reason="快照格式或时间戳无效";break;
    case FeedIssue.Access:reason="读取快照时访问被拒绝";break;
    case FeedIssue.Decrypt:reason="当前用户无法解密该快照";break;
    case FeedIssue.Older:reason="收到更早的快照，已忽略";break;
    case FeedIssue.Fault:reason="读取失败 · "+unknown;break;
   }
   if(reason==null&&(f.Stamp==DateTime.MinValue||f.Stamp>now))reason="快照时间无效";
   bool old=reason==null&&now-f.Stamp>=TimeSpan.FromMinutes(5);
   bool listOnly=f.PreBoot||Late(f.Stamp,now);
   return new SourceLine("官方会话名单",reason!=null?SourceTone.Failed:old?SourceTone.Partial:listOnly?SourceTone.Quiet:SourceTone.Good,
    reason!=null?"不可用":old?"快照过期":listOnly?"仅名单":"新快照",label,f.Stamp,now,
    reason??(old?"超过 5 分钟未见新快照 · "+unknown:"本机与云端 · 每 5 分钟 · 完成时间未提供"));
  }
  static SourceLine Hook(HookEvidence hook,DateTime now){
   bool known=hook.Last!=DateTime.MinValue&&hook.Last<=now;
   return new SourceLine("本机 Hook",!hook.Available?SourceTone.Failed:hook.Issue?SourceTone.Partial:SourceTone.Quiet,
     !hook.Available?"不可用":hook.Issue?"读取不全":known?"有记录":"待确认","最后有效事件",hook.Last,now,
     !hook.Available?"事件目录不可用 · "+unknown:hook.Issue?"部分事件无法读取 · "+unknown:
      known?"仅在事件发生时上报，无法持续确认在线":"暂无有效事件 · "+unknown);
  }
  static SourceLine Metadata(ConnectionFacts f,DateTime now,bool stalled){
   const string label="最近读取成功",name="本机桌面元数据";
   if(f.Unavailable)return new SourceLine(name,SourceTone.Failed,"未连接",label,f.LocalRead,now,"桌面采集未启动 · "+unknown);
   if(stalled&&f.Phase!=FeedPhase.Desktop)
    return new SourceLine(name,SourceTone.Failed,"采集超时",label,f.LocalRead,now,"本轮采集超过 5 秒 · "+unknown);
   if(!f.LocalKnown)return new SourceLine(name,SourceTone.Quiet,"待确认",label,f.LocalRead,now,"暂无读取结果 · "+unknown);
   if(!f.LocalOK)return new SourceLine(name,SourceTone.Failed,"不可用",label,f.LocalRead,now,
    f.List!=FeedIssue.None&&f.List!=FeedIssue.Missing?"名单读取失败，本轮未完成核验":
    f.NoAnchor?"官方名单缺少本机核验项":"未取得本机元数据 · "+unknown);
   if(f.LocalRead>now)return new SourceLine(name,SourceTone.Quiet,"待确认",label,f.LocalRead,now,"本机时间异常 · "+unknown);
   if(Late(f.LocalRead,now))return new SourceLine(name,SourceTone.Partial,"已过期",label,f.LocalRead,now,"超过 5 秒未确认 · "+unknown);
   return new SourceLine(name,SourceTone.Good,"可读取",label,f.LocalRead,now,"已读取本机会话的身份与标题元数据");
  }
  static SourceLine Side(string name,SideFacts s,ConnectionFacts f,DateTime now,bool stalled,bool cloud){
   string label="最后匹配";
   if(f.Unavailable)return new SourceLine(name,SourceTone.Failed,"未连接",label,s.Last,now,"桌面采集未启动 · "+unknown);
   if(f.SideRead>now)return new SourceLine(name,SourceTone.Quiet,"待确认",label,s.Last,now,"本机时间异常 · "+unknown);
   bool timed=stalled||Late(f.SideRead,now);
   if(f.Interrupted||timed){
    return new SourceLine(name,SourceTone.Failed,stalled?"采集超时":f.Interrupted?"中断":"已过期",label,s.Last,now,
     stalled?"本轮采集超过 5 秒 · "+unknown:f.Interrupted?"本轮桌面采集未完成 · "+unknown:"超过 5 秒无新观察 · "+unknown);
   }
   if(!f.SideKnown)return new SourceLine(name,SourceTone.Quiet,"待确认",label,s.Last,now,"暂无可信观察 · "+unknown);
   if(s.Expected==0)return new SourceLine(name,SourceTone.Quiet,"无可核对项",label,s.Last,now,
     cloud&&f.List!=FeedIssue.None?"缺少可用的官方名单":"暂无可核对的命名会话");
   if(s.Rows+s.Docs==0){
    bool lost=s.Last!=DateTime.MinValue;
    string why=s.Ambiguous==s.Expected?"同名会话无法唯一匹配":s.Obscured?"弹窗或控件停用，状态暂不可读":f.ReadIssue?"桌面控件读取不完整 · "+unknown:
     !f.Client?"未检测到可核验的桌面客户端":"侧栏暂不可读，可能被遮挡 · "+unknown;
    return new SourceLine(name,SourceTone.Partial,lost?"已失联":"未确认",label,s.Last,now,why);
   }
   bool partial=s.Rows<s.Expected||f.ReadIssue;
   string detail="匹配 "+s.Rows+" / "+s.Expected+" 项";
   if(s.Docs>0)detail+=" · 另有 "+s.Docs+" 个当前页";
   else if(s.Ambiguous>0)detail+=" · 存在同名项";
   else if(partial&&s.Obscured)detail+=" · 弹窗或控件停用";
   else if(f.ReadIssue)detail+=" · 控件读取不完整";
   else if(partial)detail+=" · 其余"+unknown;
   else detail+=" · 仅反映可见项";
   return new SourceLine(name,partial?SourceTone.Partial:SourceTone.Good,s.Rows==0?"仅当前页":partial?"部分可见":"可读取",label,s.Last,now,detail);
  }
  internal static SourceLine[] Lines(ConnectionFacts f,HookEvidence hook,DateTime now){
   bool stalled=f.Phase!=FeedPhase.Ready&&f.Started<=now&&Late(f.Started,now);
   return new[]{List(f,now,stalled),Hook(hook,now),Metadata(f,now,stalled),
      Side("本机侧栏",f.Local,f,now,stalled,false),Side("云端侧栏",f.Cloud,f,now,stalled,true)};
  }
 }
}
