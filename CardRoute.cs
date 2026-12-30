using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.System;

namespace AgentGlance {
 // Local follows the public deep-link reference. The exact durable form was
 // emitted by Codex for Windows via Copy chat deep link (Ctrl+Alt+L).
 // No external command line, browser fallback, title search or guessed host.
 internal sealed class CardRoute {
  internal const string Family="OpenAI.Codex_2p2nqsd0c76g0";
  internal const string Unavailable="暂时无法核实此会话，未打开。";
  internal const string CloudStale="云端名单已过期，请等同步后再试。";
  internal const string NoHandler="无法使用本机 Codex 的会话链接。";
  internal readonly string Id,Key;
  internal readonly bool Local;
  internal readonly DateTime DirectoryStamp;
  internal CardRoute(string key,string id,bool local,DateTime stamp){
   Key=key;Id=id;Local=local;DirectoryStamp=stamp;
  }
  internal bool Same(CardRoute other){
   return other!=null&&Local==other.Local&&Id==other.Id&&Key==other.Key&&DirectoryStamp==other.DirectoryStamp;
  }
  internal Uri Link(){
   Guid id;
   if(String.IsNullOrEmpty(Key)||!Guid.TryParseExact(Id,"D",out id)||id==Guid.Empty||id.ToString("D")!=Id)return null;
   using(var sha=SHA256.Create())if(SessionTitles.Key(sha,Id)!=Key)return null;
   return new Uri("codex://threads/"+Id+(Local?"":"?hostId=durable"),UriKind.Absolute);
  }
  internal static bool Fresh(DateTime stamp,DateTime utc){
   return stamp!=DateTime.MinValue&&stamp<=utc&&utc-stamp<TimeSpan.FromMinutes(5);
  }
  internal bool Match(DesktopCatalog catalog,DateTime utc){
   if(catalog==null||!catalog.Full||catalog.Stamp==DateTime.MinValue||
      catalog.Stamp!=DirectoryStamp||catalog.Stamp>utc||Link()==null)return false;
   if(!Local&&!Fresh(catalog.Stamp,utc))return false;
   DesktopEntry entry;
   return catalog.Items.TryGetValue(Id,out entry)&&entry.Id==Id&&entry.Key==Key&&entry.Local==Local&&
    !entry.MixedHost&&!entry.Blocked&&entry.Name!=null&&
    (entry.State=="idle"||entry.State=="work"||Model.Waiting(entry.State))&&
    !catalog.Items.Values.Any(x=>x.Id!=Id&&x.Key==Key);
  }
  // Read on the click only. The latest committed lifecycle and a matching
  // full owner are required even if the panel retained a cached name.
  internal bool Verify(string folder,string home,string label){
   try{
    if(String.IsNullOrEmpty(folder)||String.IsNullOrEmpty(home)||String.IsNullOrEmpty(label))return false;
    var catalog=DesktopCatalog.Load(folder,DateTime.UtcNow);
    if(!Match(catalog,DateTime.UtcNow))return false;
    if(!Local){
     // Never infer a cloud host from a missing local row. The explicit,
     // current durable listing is authoritative. Any native conflict vetoes it.
     if(catalog.Items[Id].Name!=label)return false;
     var seen=new Dictionary<string,string>();
     if(!DesktopMetadata.Read(Path.Combine(home,"state_5.sqlite"),new HashSet<string>{Key},
       seen,new Dictionary<string,string>())||seen.ContainsKey(Key))return false;
     var latest=DesktopCatalog.Load(folder,DateTime.UtcNow);
     return latest.Stamp==catalog.Stamp&&Match(latest,DateTime.UtcNow)&&latest.Items[Id].Name==label;
    }
    var active=DesktopMetadata.Discover(home,catalog);
    if(active==null)return false;
    var row=active.SingleOrDefault(x=>x.Key==Key);
    if(row==null||!row.Local||row.Id!=Id||row.Blocked)return false;
    var owners=new Dictionary<string,string>();var names=new Dictionary<string,string>();
    var admitted=new HashSet<string>();var native=new HashSet<string>();
    var origins=new HashSet<string>();if(row.ListedOrigin)origins.Add(Id);
    if(!DesktopMetadata.Read(Path.Combine(home,"state_5.sqlite"),new HashSet<string>{Key},
       owners,names,admitted,native,origins))return false;
    string id,name;
    // Equality is only a stale-paint veto. An ID is never derived from text.
    return admitted.Contains(Key)&&native.Contains(Key)&&owners.TryGetValue(Key,out id)&&id==Id&&
     names.TryGetValue(Key,out name)&&name==label&&row.Name==label&&
     // A newly published directory invalidates an in-flight tap. Check
     // again after SQLite, even if the periodic worker has not seen it.
     Match(DesktopCatalog.Load(folder,DateTime.UtcNow),DateTime.UtcNow);
   }catch(Exception){return false;}
  }

  static Task<T> Wait<T>(IAsyncOperation<T> operation){
   var done=new TaskCompletionSource<T>();
   operation.Completed=(op,status)=>{
    try{
     if(status==AsyncStatus.Completed)done.TrySetResult(op.GetResults());
     else done.TrySetCanceled();
    }catch{done.TrySetCanceled();}
   };
   return done.Task;
  }
  internal static async Task<bool> Supported(){
   var task=Wait(Launcher.QueryUriSupportAsync(new Uri("codex://threads/"),LaunchQuerySupportType.Uri,Family));
   return await Task.WhenAny(task,Task.Delay(1800))==task&&await task==LaunchQuerySupportStatus.Available;
  }
  internal static Task<bool> Open(Uri target){
   var options=new LauncherOptions{TargetApplicationPackageFamilyName=Family,DisplayApplicationPicker=false};
   return Wait(Launcher.LaunchUriAsync(target,options));
  }
 }
 sealed partial class DesktopDirectory {
  internal CardRoute CurrentRoute(string key,DateTime now){
   if(String.IsNullOrEmpty(key))return null;
   lock(gate){
    if(closed||!full||sampled>now||now-sampled>=TimeSpan.FromSeconds(5)||blocked.Contains(key))return null;
    string id,hosted;
    bool local=nativeOwners.TryGetValue(key,out id),cloud=remote.TryGetValue(key,out hosted);
    if(local==cloud)return null;
    // The catalog/tracker pair is pinned before any click is dispatched.
    return new CardRoute(key,local?id:hosted,local,routeStamp);
   }
  }
  DateTime routeStamp;
 }

 internal sealed class CardDispatch {
  internal Func<Task<bool>> Support=CardRoute.Supported;
  internal Func<Uri,Task<bool>> Send=CardRoute.Open;
  internal Func<CardRoute,string,bool> Validate;
  internal async Task<string> TryOpen(CardRoute target,string label,Func<bool> stillCurrent){
   if(target==null)return CardRoute.Unavailable;
   if(!target.Local&&!CardRoute.Fresh(target.DirectoryStamp,DateTime.UtcNow))return CardRoute.CloudStale;
   var link=target.Link();
   if(link==null||String.IsNullOrEmpty(label))return CardRoute.Unavailable;
   try{
    if(!stillCurrent())return CardRoute.Unavailable;
    if(!await Support())return CardRoute.NoHandler;
    if(!stillCurrent())return CardRoute.Unavailable;
    var check=Task.Run(()=>Validate(target,label));
    if(await Task.WhenAny(check,Task.Delay(1800))!=check||!await check)return CardRoute.Unavailable;
    if(!stillCurrent())return CardRoute.Unavailable;
    if(!target.Local&&!CardRoute.Fresh(target.DirectoryStamp,DateTime.UtcNow))return CardRoute.CloudStale;
    var launch=Send(link);
    if(await Task.WhenAny(launch,Task.Delay(5000))!=launch)return "无法确认 Codex 是否已打开。";
    return await launch?null:CardRoute.NoHandler;
   }catch(Exception){return CardRoute.NoHandler;}
  }
 }
}
