using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace AgentGlance {
 // Only the explicit user-facing name is eligible. Never use the legacy
 // title field, preview, first message, rollout path, or transcript.
 static partial class DesktopMetadata {
  const string Lib="winsqlite3.dll";
  const int Row=100,Done=101,Text=3;
  const int ReadOnly=1,PrivateCache=0x40000,NoFollow=0x01000000;
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
  [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_open_v2(byte[] filename,out IntPtr db,int flags,IntPtr vfs);
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
  [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_db_readonly(IntPtr db,[MarshalAs(UnmanagedType.LPStr)]string name);
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
  [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr db);
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
  [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_prepare16_v2(IntPtr db,[MarshalAs(UnmanagedType.LPWStr)]string sql,int bytes,out IntPtr stmt,IntPtr tail);
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
  [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_bind_text16(IntPtr stmt,int number,[MarshalAs(UnmanagedType.LPWStr)]string text,int bytes,IntPtr destructor);
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
  [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr stmt);
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
  [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_column_type(IntPtr stmt,int col);
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
  [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_column_bytes16(IntPtr stmt,int col);
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
  [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text16(IntPtr stmt,int col);
  [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
  [DllImport(Lib,CallingConvention=CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr stmt);

  sealed class Statement:IDisposable {
   IntPtr handle;
   internal Statement(IntPtr db,string sql){
    if(sqlite3_prepare16_v2(db,sql,-1,out handle,IntPtr.Zero)!=0)throw new InvalidDataException();
   }
   internal bool Next(){
    int rc=sqlite3_step(handle);
    if(rc==Done)return false;
    if(rc!=Row)throw new InvalidDataException();
    return true;
   }
   internal void Bind(string id){
    if(sqlite3_bind_text16(handle,1,id,id.Length*2,new IntPtr(-1))!=0)throw new InvalidDataException();
   }
   internal string Value(int max,int column=0){
    if(sqlite3_column_type(handle,column)!=Text)return null;
    int n=sqlite3_column_bytes16(handle,column);
    if(n<=0||n>max*2||n%2!=0)return null;
    var p=sqlite3_column_text16(handle,column);
    return p==IntPtr.Zero?null:Marshal.PtrToStringUni(p,n/2);
   }
   public void Dispose(){if(handle!=IntPtr.Zero){sqlite3_finalize(handle);handle=IntPtr.Zero;}}
  }
  static void Execute(IntPtr db,string sql){using(var stmt=new Statement(db,sql))while(stmt.Next()){}}
  internal static bool LocalFile(string path){
   if(String.IsNullOrEmpty(path)||path.Length<3||path[1]!=':'||(path[2]!='\\'&&path[2]!='/'))return false;
   var file=new FileInfo(path);
   var dir=file.Directory;
   if(dir==null||new DriveInfo(dir.Root.FullName).DriveType!=DriveType.Fixed)return false;
   for(var d=dir;d!=null;d=d.Parent)if((d.Attributes&FileAttributes.ReparsePoint)!=0)return false;
   return file.Exists&&(file.Attributes&FileAttributes.ReparsePoint)==0;
  }
  static bool SafeDatabase(string path,out bool snapshot){
   snapshot=false;
   if(!LocalFile(path))return false;
   foreach(var suffix in new[]{"-wal","-shm","-journal"})
    if(File.Exists(path+suffix)&&!LocalFile(path+suffix))return false;
   // A read-only WAL reader should never have to create missing sidecars.
   using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
    file.Position=18;int format=file.ReadByte();
    if(format==1)return true;
    if(format!=2)return false;
    if(!File.Exists(path+"-wal")&&!File.Exists(path+"-shm")){
     snapshot=true;return true;
    }
    return LocalFile(path+"-wal")&&LocalFile(path+"-shm");
   }
  }
  // An independent read-only transaction per database. Never attach databases,
  // follow rollout paths, or access the facts table / message content.
  static bool Snapshot(string path,string table,Action<IntPtr> query){
   IntPtr db=IntPtr.Zero;
   try{
    bool snapshot;
    if(!SafeDatabase(path,out snapshot))return false;
    // For a closed WAL database with no sidecars, reject a checkpoint if
    // the main file changed or a writer appeared during our read.
    var before=new FileInfo(path);
    long bytes=before.Length,stamp=before.LastWriteTimeUtc.Ticks;
    string source=snapshot?new Uri(path).AbsoluteUri+"?mode=ro&immutable=1":path;
    const int UriFlag=0x40;
    if(sqlite3_open_v2(Encoding.UTF8.GetBytes(source+"\0"),out db,ReadOnly|PrivateCache|NoFollow|(snapshot?UriFlag:0),IntPtr.Zero)!=0)return false;
    if(sqlite3_db_readonly(db,"main")!=1)return false;
    Execute(db,"PRAGMA query_only=ON");Execute(db,"PRAGMA trusted_schema=OFF");Execute(db,"BEGIN");
    using(var s=new Statement(db,"SELECT 1 FROM main.sqlite_master WHERE type='table' AND sql LIKE 'CREATE TABLE%' AND name=?1")){
     s.Bind(table);if(!s.Next())return false;
    }
    query(db);Execute(db,"COMMIT");
    if(!snapshot)return true;
    var after=new FileInfo(path);
    return after.Length==bytes&&after.LastWriteTimeUtc.Ticks==stamp&&!File.Exists(path+"-wal")&&!File.Exists(path+"-shm");
   }catch(Exception){return false;}
   finally{if(db!=IntPtr.Zero)sqlite3_close(db);}
  }
  // One short, read-only snapshot. No retry or busy wait on the UI thread.
  // Keep owner IDs only until both metadata sources have been reconciled.
  internal static bool Read(string path,HashSet<string> wanted,Dictionary<string,string> owners,Dictionary<string,string> result,HashSet<string> admitted=null,HashSet<string> native=null,HashSet<string> listedOrigins=null){
   try{
    bool lifecycle=false;
    var matchedActive=new HashSet<string>();
    var matches=new Dictionary<string,string>();
    var fresh=new Dictionary<string,string>();
    if(!Snapshot(path,"threads",db=>{
     // Archive state and title must come from the same committed snapshot.
     // Do not treat an incompatible database as a successful empty scan.
     var columns=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
     using(var schema=new Statement(db,"SELECT name FROM pragma_table_info('threads')")){
      while(schema.Next())columns.Add(schema.Value(128));
     }
     if(!columns.Contains("id")||!columns.Contains("name"))throw new InvalidDataException();
     lifecycle=columns.Contains("archived");
     string active=lifecycle?"typeof(archived)='integer' AND archived=0":"0";
     foreach(string col in new[]{"archived_at","deleted_at","purged_at"})
      if(columns.Contains(col))active+=" AND "+col+" IS NULL";
     foreach(string col in new[]{"deleted","is_deleted","tombstone"})
      if(columns.Contains(col))active+=" AND typeof("+col+")='integer' AND "+col+"=0";
     bool hasOrigin=columns.Contains("thread_source");
     bool hostSchema=columns.IsSupersetOf(new[]{"thread_source","source","archived_at",
      "attached_thread_parent_id","agent_role","agent_path","agent_nickname","creator_user_id","creator_account_id"});
     if(columns.Contains("source"))active+=" AND source COLLATE BINARY IN ('vscode','cli','appServer','app_server')";
     foreach(string col in new[]{"attached_thread_parent_id","agent_role","agent_path","agent_nickname"})
      if(columns.Contains(col))active+=" AND "+col+" IS NULL";
     using(var ids=new Statement(db,"SELECT id FROM main.threads"))
     using(var sha=SHA256.Create()){
      while(ids.Next()){
       string id=ids.Value(36);Guid parsed;
       if(id==null||!Guid.TryParseExact(id,"D",out parsed))continue;
       string key=SessionTitles.Key(sha,id);
       if(!wanted.Contains(key))continue;
       string owner;
       if(owners.TryGetValue(key,out owner)&&owner!=id){owners[key]="";result.Remove(key);matches.Remove(key);continue;}
       owners[key]=id;matches[key]=id;
      }
     }
     foreach(var pair in matches){
      // A short event key, matching title or source string alone is insufficient.
      string origin=hasOrigin?" AND thread_source COLLATE BINARY='user'":"";
      if(listedOrigins!=null&&listedOrigins.Contains(pair.Value))
       origin=hostSchema?" AND thread_source COLLATE BINARY='"+HostedOrigin+"'":" AND 0";
      using(var name=new Statement(db,"SELECT name,CASE WHEN "+active+origin+" THEN 'yes' ELSE 'no' END FROM main.threads WHERE id=?1 COLLATE BINARY LIMIT 2")){
       name.Bind(pair.Value);
       if(!name.Next())continue;
       string value=SessionTitles.Clean(name.Value(4096));
       bool isActive=name.Value(3,1)=="yes";
       if(name.Next())value=null;
       fresh[pair.Key]=value;
       if(isActive&&value!=null)matchedActive.Add(pair.Key);
      }
     }
    }))return false;
    // Apply titles only after commit and checkpoint validation. Old schemas
    // can supply a history title but never establish LIVE eligibility.
    foreach(var item in fresh){
     if(item.Value==null)result.Remove(item.Key);
     else result[item.Key]=item.Value;
    }
    if(!lifecycle)return false;
    if(admitted!=null)admitted.UnionWith(matchedActive);
    if(native!=null)native.UnionWith(matches.Keys);
    return true;
   }catch(Exception){return false;}
  }
 }
}
