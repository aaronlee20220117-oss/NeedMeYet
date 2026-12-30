using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace AgentGlance {
 internal sealed class ReliabilityCheck {
  internal int Total,Verified,FalsePositive,FalseNegative,Positive,Negative;
 }
 internal sealed class ReliabilityLag {
  internal int Count,Median,P95,Max,Unknown;
 }
 internal sealed class ReliabilityReport {
  internal bool Enabled,Fault,Loading,ReadOnly,ResetRequired,Unsaved;
  internal int Hours,Samples,Lost,Partial,Stale,NewListings,UnknownListings,Skipped;
  internal long AgeSeconds=-1;
  internal ReliabilityCheck Work=new ReliabilityCheck(),Wait=new ReliabilityCheck(),Results=new ReliabilityCheck();
  internal ReliabilityLag Update=new ReliabilityLag(),Alert=new ReliabilityLag(),Discovery=new ReliabilityLag();
  internal ReliabilityReport Copy(){return (ReliabilityReport)MemberwiseClone();}
 }

 // Only the worker owns a book. Keys are UTC five-minute buckets; nothing in
 // this type accepts a conversation identifier, title, path or event string.
 internal sealed class ReliabilityBook {
  const long Width=TimeSpan.TicksPerMinute*5;
  const int Limit=2016,MaxCount=100000,MaxDelays=32768,MaxPerBin=512;
  // 0..6 coverage, 7..21 three sets of total/positive/negative/FP/FN,
  // 22..24 censored or unmeasurable latency observations.
  sealed class Bin {
   internal readonly int[] Values=new int[25];
   internal readonly List<int>[] Lags={new List<int>(),new List<int>(),new List<int>()};
   internal int Size {get{return Lags[0].Count+Lags[1].Count+Lags[2].Count;}}
  }
  readonly SortedDictionary<long,Bin> bins=new SortedDictionary<long,Bin>();
  int lagCount;
  internal bool Enabled=true;
  internal bool Dirty;
  internal long Revision;
  static long Key(DateTime utc){return utc.Ticks/Width;}
  internal int Size {get{return bins.Count;}}
  internal void Trim(DateTime utc){
   long n=Key(utc);
   if(bins.Count==0)return;
   if(bins.First().Key>n-Limit&&bins.Last().Key<=n)return;
   foreach(long k in bins.Keys.Where(t=>t<=n-Limit||t>n).ToArray()){
    lagCount-=bins[k].Size;bins.Remove(k);Dirty=true;
   }
  }
  long newest=-1;
  Bin At(DateTime utc){
   long n=Key(utc);Bin b;
   if(n!=newest){Trim(utc);newest=n;}
   if(!bins.TryGetValue(n,out b))bins[n]=b=new Bin();
   Dirty=true;Revision++;return b;
  }
  static void Inc(Bin b,int i,int count=1){b.Values[i]=(int)Math.Min(MaxCount,(long)b.Values[i]+count);}
  internal void Skip(DateTime at,int count=1){if(Enabled&&count>0)Inc(At(at),6,count);}
  internal void Coverage(DateTime at,bool lost,bool partial,bool stale){
   if(!Enabled)return;
   var b=At(at);Inc(b,0);if(lost)Inc(b,1);if(partial)Inc(b,2);if(stale)Inc(b,3);
  }
  internal void Listing(DateTime at,int? elapsed){
   if(!Enabled)return;
   var b=At(at);Inc(b,4);if(!elapsed.HasValue)Inc(b,5);
   Delay(at,2,elapsed);
  }
  internal void Check(DateTime at,int channel,bool? actual,bool? expected,bool independent){
   if(!Enabled||channel<0||channel>2)return;
   int i=7+5*channel;var b=At(at);
   if(b.Values[i]>=MaxCount){Inc(b,6);return;}
   Inc(b,i);
   if(!independent||!actual.HasValue||!expected.HasValue)return;
   Inc(b,i+(expected.Value?1:2));
   if(actual.Value!=expected.Value)Inc(b,i+(actual.Value?3:4));
  }
  internal void Delay(DateTime at,int channel,int? ms){
   if(!Enabled||channel<0||channel>2)return;
   var b=At(at);
   if(!ms.HasValue||ms<0||ms>120000){Inc(b,22+channel);return;}
   if(lagCount>=MaxDelays||b.Size>=MaxPerBin){Inc(b,22+channel);Inc(b,6);return;}
   b.Lags[channel].Add(ms.Value);lagCount++;
  }
  static ReliabilityLag Percentiles(List<int> sorted,int unknown){
   var r=new ReliabilityLag{Unknown=unknown,Count=sorted.Count};
   int n=r.Count;
   if(n>0){
    sorted.Sort();r.Max=sorted[n-1];r.P95=sorted[(95*n+99)/100-1];
    r.Median=(sorted[(n-1)/2]+sorted[n/2]+1)/2;
   }
   return r;
  }
  static ReliabilityCheck Group(int[] a,int i){
   return new ReliabilityCheck{Total=a[i],Positive=a[i+1],Negative=a[i+2],
    Verified=a[i+1]+a[i+2],FalsePositive=a[i+3],FalseNegative=a[i+4]};
  }
  internal ReliabilityReport Report(DateTime utc,int hours){
   if(hours!=24&&hours!=168)throw new ArgumentException("window");
   Trim(utc);
   int[] a=new int[25];var lags=new[]{new List<int>(),new List<int>(),new List<int>()};
   foreach(var pair in bins){
    if(pair.Key<=Key(utc)-hours*12)continue;
    var b=pair.Value;
    for(int i=0;i<a.Length;i++)a[i]+=b.Values[i];
    for(int i=0;i<3;i++)lags[i].AddRange(b.Lags[i]);
   }
   return new ReliabilityReport{Enabled=Enabled,Hours=hours,Samples=a[0],Lost=a[1],Partial=a[2],Stale=a[3],
    NewListings=a[4],UnknownListings=a[5],Skipped=a[6],Work=Group(a,7),Wait=Group(a,12),Results=Group(a,17),
    Update=Percentiles(lags[0],a[22]),Alert=Percentiles(lags[1],a[23]),Discovery=Percentiles(lags[2],a[24])};
  }

  const int Magic=0x31524741; // AGR1
  internal const int MaxBytes=512*1024;
  // Reserve room for both sides of an atomic replacement. The maximum
  // count-only file (all 25 counters present in 2,016 bins) is 237,929
  // bytes. Under pressure censor entire oldest distributions, retaining
  // the opportunity counts and making every discarded value explicit.
  internal const int StoredLimit=MaxBytes/2;
  static int Length(Bin bin){
   return 18+4*(bin.Values.Count(x=>x!=0)+bin.Size);
  }
  internal void Reserve(){
   int bytes=41+bins.Values.Sum(b=>Length(b));
   if(bytes<=StoredLimit)return;
   foreach(var b in bins.Values){
    int n=b.Size;if(n==0)continue;
    bytes-=Length(b);
    for(int k=0;k<3;k++){
     Inc(b,22+k,b.Lags[k].Count);b.Lags[k].Clear();
    }
    lagCount-=n;Inc(b,6,n);bytes+=Length(b);
    Dirty=true;Revision++;
    if(bytes<=StoredLimit)return;
   }
   throw new InvalidDataException();
  }
  internal byte[] Encode(){
   Reserve();
   using(var ms=new MemoryStream())using(var w=new BinaryWriter(ms)){
    w.Write(Magic);w.Write(Enabled);w.Write(bins.Count);
    foreach(var pair in bins){
     w.Write(pair.Key);
     int mask=0;
     for(int i=0;i<pair.Value.Values.Length;i++)if(pair.Value.Values[i]!=0)mask|=1<<i;
     w.Write(mask);
     foreach(int n in pair.Value.Values)if(n!=0)w.Write(n);
     foreach(var list in pair.Value.Lags){
      // Drop the event order within every distribution on disk.
      w.Write((ushort)list.Count);foreach(int n in list.OrderBy(x=>x))w.Write(n);
     }
    }
    w.Flush();
    using(var sha=SHA256.Create())w.Write(sha.ComputeHash(ms.ToArray()));
    w.Flush();if(ms.Length>StoredLimit)throw new InvalidDataException();
    return ms.ToArray();
   }
  }
  internal static ReliabilityBook Decode(byte[] data,DateTime utc){
   if(data.Length>MaxBytes||data.Length<41)throw new InvalidDataException();
   int end=data.Length-32;
   using(var sha=SHA256.Create())if(!sha.ComputeHash(data,0,end).SequenceEqual(data.Skip(end)))throw new InvalidDataException();
   var book=new ReliabilityBook();
   using(var ms=new MemoryStream(data,0,end,false))using(var r=new BinaryReader(ms)){
    if(r.ReadInt32()!=Magic||data[4]>1)throw new InvalidDataException();
    book.Enabled=r.ReadBoolean();int count=r.ReadInt32();
    if(count<0||count>Limit)throw new InvalidDataException();
    long prev=-1;
    for(int j=0;j<count;j++){
     long k=r.ReadInt64();if(k<=prev||k>DateTime.MaxValue.Ticks/Width)throw new InvalidDataException();
     prev=k;var b=new Bin();book.bins.Add(k,b);
     int[] a=b.Values;int mask=r.ReadInt32();
     if(mask<0||mask>=1<<a.Length)throw new InvalidDataException();
     for(int i=0;i<a.Length;i++){
      if((mask&(1<<i))==0)continue;
      a[i]=r.ReadInt32();if(a[i]<0||a[i]>MaxCount)throw new InvalidDataException();
     }
     if(a[1]>a[0]||a[2]>a[0]||a[3]>a[0]||a[5]>a[4])throw new InvalidDataException();
     for(int i=7;i<=17;i+=5)
      if(a[i+1]+a[i+2]>a[i]||a[i+3]>a[i+2]||a[i+4]>a[i+1])throw new InvalidDataException();
     foreach(var list in b.Lags){
      int n=r.ReadUInt16();
      if(n<0||n>MaxPerBin-b.Size||book.lagCount+n>MaxDelays)throw new InvalidDataException();
      for(int i=0;i<n;i++){
       int value=r.ReadInt32();if(value<0||value>120000)throw new InvalidDataException();
       list.Add(value);
      }
      book.lagCount+=n;
     }
    }
    if(ms.Position!=end)throw new InvalidDataException();
   }
   book.Trim(utc);return book;
  }
 }
}
