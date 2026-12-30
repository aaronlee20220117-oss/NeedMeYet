using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Globalization;
using System.Text.RegularExpressions;

namespace AgentGlance {
 // All geometry is in target pixels. Only the output of the existing title
 // resolver (or explicit offline samples) enters this presentation layer.
 sealed class TitleLayout {
  internal readonly string Full;
  internal readonly string First,Second;
  internal readonly float Em;
  internal readonly bool Omitted;
  internal readonly Rectangle Area;
  internal readonly int Step;
  readonly float max,min,center;
  readonly bool history;
  internal static Font FontAt(float pixels){return new Font("Microsoft YaHei UI",pixels,FontStyle.Bold,GraphicsUnit.Pixel);}
  internal static StringFormat Format(){
   var f=(StringFormat)StringFormat.GenericTypographic.Clone();
   f.FormatFlags|=StringFormatFlags.NoWrap|StringFormatFlags.MeasureTrailingSpaces;
   return f;
  }
  internal static float Width(Graphics g,Font font,StringFormat f,string s){
   return s.Length==0?0:g.MeasureString(s,font,PointF.Empty,f).Width;
  }
  static bool ClusterBoundary(string s,int i){
   if(i==0||i==s.Length)return true;
   int n=Char.ConvertToUtf32(s,i);
   if(s[i-1]=='\u200D'||n==0x200D||n>=0x1F3FB&&n<=0x1F3FF||
      n>=0xE0020&&n<=0xE007F||n>=0xFE00&&n<=0xFE0F)return false;
   if(n>=0x1F1E6&&n<=0x1F1FF){
    int count=0;
    for(int k=i-2;k>=0&&Char.IsSurrogatePair(s,k);k-=2){
     int cp=Char.ConvertToUtf32(s,k);
     if(cp<0x1F1E6||cp>0x1F1FF)break;
     count++;
    }
    if(count%2!=0)return false;
   }
   return true;
  }
  internal static int[] Boundaries(string s){
   var list=new List<int>();
   var e=StringInfo.GetTextElementEnumerator(s);
   while(e.MoveNext())if(ClusterBoundary(s,e.ElementIndex))list.Add(e.ElementIndex);
   list.Add(s.Length);return list.ToArray();
  }
  static bool Ideograph(int cp){
   return cp>=0x2E80&&cp<=0x9fff||cp>=0xAC00&&cp<=0xD7AF||cp>=0xF900&&cp<=0xFAFF||
    cp>=0xff01&&cp<=0xff65||cp>=0x1f000;
  }
  static bool Natural(string s,int i){
   if(i==0||i==s.Length)return true;
   char l=s[i-1],r=s[i];
   if("（【「『〈《“‘([{".IndexOf(l)>=0||"、。，；：？！…）】」』〉》”’.,;:!?)]}".IndexOf(r)>=0)return false;
   if(Char.IsWhiteSpace(l)||Char.IsWhiteSpace(r)||l=='/'||l=='\\'||l=='-'||l=='—')return true;
   int prev=Char.ConvertToUtf32(s,i-(Char.IsLowSurrogate(l)?2:1));
   return Ideograph(prev)||Ideograph(Char.ConvertToUtf32(s,i));
  }
  sealed class LineMeasure {
   readonly string s;readonly int[] stops;
   readonly Graphics g;readonly Font font;readonly StringFormat format;readonly float limit;
   internal LineMeasure(Graphics g,Font font,StringFormat format,string s,int[] stops,float limit){
    this.g=g;this.font=font;this.format=format;this.s=s;this.stops=stops;this.limit=limit;
   }
   internal int Last{get{return stops.Length-1;}}
   internal string Slice(int start,int end){return s.Substring(stops[start],stops[end]-stops[start]);}
   internal int Skip(int index){while(index<Last&&Char.IsWhiteSpace(s,stops[index]))index++;return index;}
   internal float Measure(string part){return Width(g,font,format,part);}
   internal bool Good(int i){return Natural(s,stops[i]);}
   // First grow a small prefix and then binary search. A long identifier
   // never causes thousands of increasingly expensive substring measures.
   internal int MaxEnd(int start,string suffix){
    int lo=start,hi=Math.Min(Last,start+16);
    while(hi<Last&&Measure(Slice(start,hi)+suffix)<=limit){
     lo=hi;hi=Math.Min(Last,start+2*(hi-start));
    }
    while(lo<hi){
     int mid=(lo+hi+1)/2;
     if(Measure(Slice(start,mid)+suffix)<=limit)lo=mid;else hi=mid-1;
    }
    return lo;
   }
   internal int LastWord(int start,int end){
    for(int i=end;i>start;i--)if(Good(i))return i;
    return start;
   }
   internal bool Split(bool lastSize,out string a,out string b,out bool cut){
    a=b="";cut=false;
    int end=MaxEnd(0,"");
    if(end==Last){a=s;return true;}
    int first=LastWord(0,end);
    if(first==0&&!lastSize)return false;
    if(first==0)first=end;
    if(first==0){a="…";cut=true;return true;}
    int second=Skip(first);
    if(MaxEnd(second,"")==Last){
     // Prefer reasonably balanced lines and avoid a dangling last glyph.
     double score=Double.MaxValue;
     int previous=-1;
     for(int i=first;i>0;i--){
      if(i!=first&&!Good(i))continue;
      int next=Skip(i);if(next==previous)continue;previous=next;
      string lower=Slice(next,Last);
      float w2=Measure(lower);
      if(w2>limit)break;
      string upper=Slice(0,i).TrimEnd();
      float w1=Measure(upper);
      double cost=Math.Abs(w1-w2)+(w1<w2?limit*.09:0);
      if(cost<score){score=cost;a=upper;b=lower;}
     }
     return true;
    }
    if(!lastSize)return false;
    // Split a token only if that token cannot fit on a whole line by itself.
    // In that case reclaim free space on line one before trying an ellipsis.
    int lowerCapacity=MaxEnd(second,"");
    if(LastWord(second,lowerCapacity)==second&&end>first){
     first=end;second=Skip(first);
     if(MaxEnd(second,"")==Last){a=Slice(0,first).TrimEnd();b=Slice(second,Last);return true;}
    }
    a=Slice(0,first).TrimEnd();
    int fit=MaxEnd(second,"…"),word=LastWord(second,fit);
    int stop=word>second?word:fit;
    b=Slice(second,stop).TrimEnd()+"…";cut=true;return true;
   }
  }
  // A projection for LIVE drawing only. Every word comes from the verified
  // title. A repeated short label is deliberately never used as a key.
  static readonly Regex Courtesy=new Regex(
   @"^(?:(?:你好|您好|请问|麻烦你|麻烦|可以请你|可以帮我|请你|请帮我|帮我|能不能帮我|能否帮我|我想请你|我想知道|我想要|我想|你知道|我需要)[，, ]*){1,3}"+
   @"|^(?:(?:could|can|would) you (?:please )?(?:help me (?:to )?)?|please (?:help me )?|help me (?:to )?)",
   RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  // Only accept an explicitly
  // named object and action. Reject ambiguous and negated constructions.
  const string ObjectPart=@"(?<obj>[\p{L}\p{Nd}._+ #\-]{2,32}?)";
  const string ActionPart=@"(?<op>移植|迁移|同步|导入|导出|修复|备份|还原|安装|卸载|部署|转换|适配|更新|配置|整理|优化|下载|提取|合并|恢复|调试|编译|翻译|压缩|排版|对齐)(?=$|[到至在进向为成，,。？！?…、. ])";
  static readonly Regex Topic=new Regex(
   @"^(?:(?:如何|怎么|怎样)?(?:把|将) *"+ObjectPart+@" *|"+ObjectPart+
   @"[，,。？?：: ]*(?:请问|我想知道|我想|应该|要)?(?:怎么才能|怎样才能|如何|怎么|怎样)(?:把它|将它|才能|才可以|能)? *)"+ActionPart);
  static readonly Regex Introduced=new Regex(@"[上里中]面?有(?:一?[个款套张种份本项])? *");
  static readonly Regex Caution=new Regex(
   @"[不没未勿禁否莫]|别(?!的|处|人|名)|无[法需效意]|避免|停止|取消|防止|拒绝|阻止|还是|或者|但是|取代|替代|失败|风险|报错|错误|为什么|同时|以及|然后|并且|如果|假如|除了|"+
   @"\b(?:not|no|never|without|avoid|prevent|stop|cancel|except|instead|don't|cannot|can't|should|whether)\b",
   RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  static readonly Regex Section=new Regex(@"(?:[｜|»›]| +(?:—|–|-|·|/|::) +|[:：](?![/\\])|^【[^】]{1,80}】|^\[[^\]]{1,80}\]) *");
  static readonly Regex ProjectTail=new Regex(@"^[A-Z][A-Za-z0-9 ._+\-]{7,96} +(?<task>[\u3400-\u9fff]{2,12}(?:去重|补漏|修复|优化|改进|升级|更新|适配|排版|整理|同步|测试|导出))$");
  static readonly Regex Vague=new Regex(@"^(?:这|那|该|它|上面|之前的)?[个份张款项本套]?(?:这个|那个|它们|东西|文件|内容|代码|问题|部分|图片|项目|文档|任务|这件事|上述内容|以下内容)$|[的把将]$|^(?:帮我|怎么|如何)");
  static readonly Regex WeakEnding=new Regex(@"(?:\s(?:a|an|the|and|with|for|from|of|on|to|after|before|in|or|at|&)|[，,、。;；：:·—…（【“(｜|])+$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
  static int Units(string s,int[] stops,int budget){
   int i=0;
   for(;i+1<stops.Length;i++){
    budget-=s[stops[i]]<128?1:2;
    if(budget<0)break;
   }
   return i;
  }
  static bool Fits(string s,LineMeasure m,int[] ends){
   // Keep 14 ideographs, or a comparable pixel width of proportional type.
   return s.Length<=96&&Units(s,ends,Regex.IsMatch(s,@"[A-Za-z]")?30:28)==ends.Length-1&&m.MaxEnd(0,"")==m.Last;
  }
  static string Extract(string title,out bool fragment){
   fragment=false;
   string text=Courtesy.Replace(title,"",1).Trim();
   if(text.Length<3)text=title;
   bool guarded=Caution.IsMatch(title);
   var about=Regex.Match(text,@"^with (?:the |an? )?(?:issue|problem|question|task)\b.{0,50}? (?:about|regarding|with) (.+)$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
   if(!guarded&&about.Success&&about.Groups[1].Length>=5){
    fragment=true;return about.Groups[1].Value;
   }
   if(!guarded){
    var introduced=Introduced.Match(text);
    string source=introduced.Success?text.Substring(introduced.Index+introduced.Length):text;
    var match=Topic.Match(source);
    if(match.Success){
     string obj=match.Groups["obj"].Value.Trim(),op=match.Groups["op"].Value;
     if(obj.Length>=2&&!Vague.IsMatch(obj)&&!obj.EndsWith(op,StringComparison.Ordinal)){
      var label=obj+op;
      int[] ends=Boundaries(label);
      if(Units(label,ends,28)==ends.Length-1)return label;
     }
    }
   }
   // For "project | task", prefer the explicit task field to a shared prefix.
   // Do not discard a qualifier in the project field or use a bare version.
   var section=Section.Match(text);
   if(section.Success&&!Caution.IsMatch(text.Substring(0,section.Index))){
    string task=text.Substring(section.Index+section.Length).Trim();
    if(task.Length>=4&&!Vague.IsMatch(task)&&Regex.IsMatch(task,@"[\p{L}]{2}")){
     return task;
    }
   }
   var tail=ProjectTail.Match(text);
   if(!guarded&&tail.Success&&!Vague.IsMatch(tail.Groups["task"].Value))return tail.Groups["task"].Value;
   text=Regex.Replace(text,@"^(检查|设置|调整|修复|优化|整理|导出|配置)一下","$1");
   fragment=text.Length<title.Length&&guarded;
   return text;
  }
  static string Brief(Graphics g,string title,Rectangle area,float largest,float smallest,out float em,out bool clipped){
   float minimum=Math.Max(smallest,largest*.78f);
   string label=title;
   clipped=false;
   using(var fmt=Format()){
    using(var f=FontAt(minimum)){
     int[] ends=Boundaries(label);
     var m=new LineMeasure(g,f,fmt,label,ends,area.Width-2);
     if(!Fits(label,m,ends)){
      bool fragment;
      string text=Extract(title,out fragment);
      ends=Boundaries(text);
      m=new LineMeasure(g,f,fmt,text,ends,area.Width-2);
      if(!fragment&&Fits(text,m,ends))label=text;
      else{
       clipped=true;
       int cap=Math.Min(Units(text,ends,26),m.MaxEnd(0,"…"));
       int stop=m.LastWord(0,cap);
       if(stop<=0)stop=cap;
       string core=m.Slice(0,stop).TrimEnd();
       string cleaned=WeakEnding.Replace(core,"").TrimEnd();
       if(cleaned.Length>=4)core=cleaned;
       label=core.TrimEnd('…')+"…";
      }
     }
    }
    em=largest;
    while(em>minimum){
     using(var font=FontAt(em))if(Width(g,font,fmt,label)<=area.Width-2)break;
     em=Math.Max(minimum,em-.5f);
    }
   }
   return label;
  }
  internal TitleLayout(Graphics g,string full,Rectangle area,float max,float min,float center,bool history){
   Full=full;Area=area;this.max=max;this.min=min;this.center=center;
   this.history=history;
   if(!history){
    First=Brief(g,full,area,max,min,out Em,out Omitted);Second="";Step=0;return;
   }
   int[] stops=Boundaries(full);string first="",second="";bool cut=false;
   using(var fmt=Format()){
    float em=max;
    // Preserve the original single-line style for short names. Beyond that,
    // take the largest readable two-line size with natural word boundaries.
    float step=Math.Max(.5f,(max-min)/10);
    while(true){
     bool smallest=em<=min+.001f;
     using(var f=FontAt(em)){
      var measure=new LineMeasure(g,f,fmt,full,stops,area.Width-2);
      bool single=measure.MaxEnd(0,"")==measure.Last;
      if(single){first=full;second="";cut=false;break;}
      if(em*2.24f<=area.Height+.5f||smallest){
       if(measure.Split(smallest,out first,out second,out cut))break;
      }
     }
     em=Math.Max(min,em-step);
    }
    Em=em;
   }
   First=first;Second=second;Omitted=cut;
   Step=Second.Length==0?0:Math.Min(area.Height/2,(int)Math.Round(Em*1.22f));
  }
  internal bool Matches(string name,Rectangle area,float maximum,float minimum,float cy,bool inHistory){
   return history==inHistory&&Full==name&&Area==area&&max==maximum&&min==minimum&&center==cy;
  }
  internal void Paint(Graphics g,Color color){
   using(var f=FontAt(Em))
   using(var b=new SolidBrush(color))
   using(var fmt=Format()){
    float origin=Step==0?center:Area.Top+(Area.Height-Step)*.5f;
    float top=(float)Math.Round(origin-f.GetHeight(g)*.5f);
    var saved=g.Save();
    try{
     g.SetClip(Area,System.Drawing.Drawing2D.CombineMode.Intersect);
     if(!history)RoundType.Caption(g,First,Em,Area,origin,color);
     else g.DrawString(First,f,b,Area.X,top,fmt);
     if(Step!=0)g.DrawString(Second,f,b,Area.X,top+Step,fmt);
    }finally{g.Restore(saved);}
   }
  }
 }

 partial class Box {
  internal TitleLayout NameLayout {get;private set;}
  internal string DisplayName {get{return Task==null?null:Demo?Task.Title:LiveTitle;}}
  internal void ForgetLayout(){NameLayout=null;}
  internal void PaintName(Graphics g,Rectangle rect,float maximum,float minimum,float center){
   string name=DisplayName;
   if(String.IsNullOrEmpty(name)){NameLayout=null;return;}
   var save=g.Save();
   try{
    g.ResetTransform();g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
    if(NameLayout==null||!NameLayout.Matches(name,rect,maximum,minimum,center,History))
     NameLayout=new TitleLayout(g,name,rect,maximum,minimum,center,History);
    NameLayout.Paint(g,ink);
   }finally{g.Restore(save);}
  }
  void DrawTitle(Graphics g,int size,int x,int y,int height){
   // History and alternate work themes share the same renderer. Reserve
   // the header, illustration, rule, elapsed label and counters as before.
   float top=History?64:234, bottom=History?108:273;
   float min=Math.Max(11.5f,13.5f*scale);
   PaintName(g,Rectangle.FromLTRB(Pixel(x+2),Pixel(top),Pixel(290),Pixel(bottom)),
             Math.Max(min,size*scale),min,(top+bottom)*scale*.5f);
  }
 }
}

