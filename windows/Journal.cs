using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading;
using System.Text;
using System.Text.RegularExpressions;

namespace BridgeFiles {
  sealed class ReceiptRow {
    public readonly string Path,Root;
    public readonly int Count;
    public readonly DateTime Time;
    public bool Available {get{return Root!=null;}}
    public ReceiptRow(string path,DateTime time,Batch batch){
      Path=path;Time=time;Root=batch==null?null:batch.Root;Count=batch==null?0:batch.Rows.Count;
    }
  }
  sealed class RecoveryReview {
    public readonly string Path;
    public readonly Batch Batch;
    public readonly List<Item> Rows;
    public readonly bool Chosen;
    public RecoveryReview(string path,Batch batch,List<Item> rows,bool chosen){
      Path=path;Batch=batch;Rows=rows;Chosen=chosen;
    }
  }
  sealed class Journal {
    public readonly string Folder;
    readonly string mutationName;
    static readonly byte[] Purpose=Encoding.UTF8.GetBytes("TaskBridge local file recovery v3");
    public Journal(string directory){
      Folder=Path.GetFullPath(directory);
      using(var parent=new Guard(Path.GetDirectoryName(Folder))){
        if(Bound.Missing(Folder))Bound.NewFolder(Folder);
      }
      using(var locked=new Guard(Folder)){}
      // Serializes this user's current-version writes across program instances/logon sessions.
      // Nothing is persisted by the lock, and the account identifier is never displayed.
      using(var account=WindowsIdentity.GetCurrent())
      using(var digest=SHA256.Create()){
        mutationName=@"Global\TaskBridge-Receipt-"+BitConverter.ToString(digest.ComputeHash(
          Encoding.UTF8.GetBytes(account.User.Value+"|"+Folder.ToUpperInvariant()))).Replace("-","");
      }
    }
    sealed class HeldMutex : IDisposable {
      readonly Mutex value;
      public HeldMutex(Mutex mutex){value=mutex;}
      public void Dispose(){value.ReleaseMutex();value.Dispose();}
    }
    public IDisposable Mutation(){
      var value=new Mutex(false,mutationName);
      try{
        bool acquired;
        try{acquired=value.WaitOne(0);}catch(AbandonedMutexException){acquired=true;}
        if(!acquired)throw new Stop("另一个窗口正在处理本机收据，请稍后再试。","Another window is changing local receipts. Try again shortly.");
        return new HeldMutex(value);
      }catch{value.Dispose();throw;}
    }
    public string FileName(Batch b,string ext){
      if(!Regex.IsMatch(b.Code,"^[a-f0-9]{32}$"))throw new Stop("收据无效。","The receipt is invalid.");
      return Path.Combine(Folder,b.Code+ext);
    }
    public string[] List(){
      using(var g=new Guard(Folder)){
        return Directory.EnumerateFiles(Folder).Where(p=>Regex.IsMatch(Path.GetFileName(p),@"^[a-f0-9]{32}\.(pending|rbr)$"))
          .OrderBy(p=>Path.GetExtension(p)==".pending"?0:1).ThenByDescending(p=>File.GetLastWriteTimeUtc(p))
          .ThenBy(p=>p,StringComparer.Ordinal).ToArray();
      }
    }
    static bool Pending(string file){return file.EndsWith(".pending",StringComparison.Ordinal);}
    static Stop ResolvePending(){
      return new Stop("有未完成任务。先用「恢复上次变更」核对它。","An unfinished task comes first. Review it with Restore last changes.");
    }
    static Stop ReviewAgain(){
      return new Stop("收据或顺序已变化，请重新预览。","The receipt or its order changed. Preview it again.");
    }
    static Stop Dependency(){
      return new Stop("无法确认这批与较新的收据独立。请先按顺序恢复较新的批次。","This batch cannot be verified independently of a newer receipt. Restore newer batches first.");
    }
    public ReceiptRow[] Completed(){
      using(var transaction=Mutation()){
        var files=List();
        if(files.Any(Pending))throw ResolvePending();
        return files.Select(path=>{
          Batch batch=null;
          try{batch=Load(path);}catch(Exception e){if(!Unverifiable(e))throw;}
          return new ReceiptRow(path,File.GetLastWriteTimeUtc(path),batch);
        }).ToArray();
      }
    }
    // Only known validation/I/O failures become an unavailable row. Programming or
    // resource errors are not treated as independent or silently ignored.
    static bool Unverifiable(Exception e){
      return e is Stop||e is IOException||e is UnauthorizedAccessException||e is CryptographicException||
        e is ArgumentException||e is NotSupportedException;
    }
    static bool Identical(Batch a,Batch b){
      return a.Code==b.Code&&a.Root==b.Root&&a.RootId==b.RootId&&a.Rows.Count==b.Rows.Count&&
        !a.Rows.Where((r,i)=>r.Source!=b.Rows[i].Source||r.Target!=b.Rows[i].Target||
          r.Id!=b.Rows[i].Id||r.ParentId!=b.Rows[i].ParentId).Any();
    }
    static string FileIdentity(Item row){
      var fields=row.Id.Split(':');
      if(fields.Length!=9||fields.Any(f=>!Regex.IsMatch(f,@"^-?[0-9]+$")))throw Dependency();
      return String.Join(":",fields.Take(5));
    }
    sealed class Roots : IDisposable {
      readonly List<Guard> held=new List<Guard>();
      public Guard Pin(string path){
        var root=new Guard(path);held.Add(root);return root;
      }
      public void Dispose(){foreach(var root in held.AsEnumerable().Reverse())root.Dispose();}
    }
    void CheckIndependent(Batch chosen,IEnumerable<string> newer,Roots roots){
      try{
        var chosenRoot=roots.Pin(chosen.Root);
        if(chosenRoot.Last!=chosen.RootId||chosen.Rows.Any(r=>r.ParentId!=chosen.RootId))throw Dependency();
        var knownFiles=new HashSet<string>(chosen.Rows.Select(FileIdentity),StringComparer.Ordinal);
        foreach(string path in newer){
          var other=Load(path);
          var otherRoot=roots.Pin(other.Root);
          if(otherRoot.Last!=other.RootId||other.Rows.Any(r=>r.ParentId!=other.RootId)||
             Batch.Match.Equals(other.Root,chosen.Root)||Batch.Inside(other.Root,chosen.Root)||
             Batch.Inside(chosen.Root,other.Root)||otherRoot.Includes(chosen.RootId)||
             chosenRoot.Includes(other.RootId)||other.Rows.Any(r=>knownFiles.Contains(FileIdentity(r))))
            throw Dependency();
        }
      }catch(Exception e){if(!Unverifiable(e))throw;throw Dependency();}
    }
    Batch LoadForRecovery(string path,bool chosen,Roots roots){
      var files=List();
      if(files.Length==0)throw new Stop("没有可恢复的记录。","No changes to recover.");
      if(chosen&&files.Any(Pending))throw ResolvePending();
      int at=Array.FindIndex(files,p=>String.Equals(p,path,StringComparison.OrdinalIgnoreCase));
      if(at<0||(!chosen&&at!=0))throw ReviewAgain();
      var selected=Load(files[at]);
      if(chosen){
        DateTime selectedTime=File.GetLastWriteTimeUtc(files[at]);
        CheckIndependent(selected,files.Where((p,index)=>index!=at&&
          (index<at||File.GetLastWriteTimeUtc(p)>=selectedTime)),roots);
      }
      return selected;
    }
    public RecoveryReview Review(string path=null,bool chosen=false){
      using(var transaction=Mutation())
      using(var roots=new Roots()){
        if(path==null&&!chosen)path=List().FirstOrDefault();
        var batch=LoadForRecovery(path,chosen,roots);
        return new RecoveryReview(path,batch,batch.Restorable(),chosen);
      }
    }
    public int Restore(RecoveryReview review,Func<bool> keepGoing){
      using(var transaction=Mutation())
      using(var roots=new Roots()){
        var current=LoadForRecovery(review.Path,review.Chosen,roots);
        if(!Identical(current,review.Batch))throw ReviewAgain();
        return review.Batch.Undo(this,review.Rows,keepGoing);
      }
    }
    public void Begin(Batch b){
      b.Validate();
      using(var lockDir=new Guard(Folder)){
        if(List().Any(p=>p.EndsWith(".pending")))throw new Stop("有未完成任务，请先核对并恢复。","A task is unfinished. Review and recover it first.");
        using(var ms=new MemoryStream())
        using(var outp=new BinaryWriter(ms,Encoding.UTF8)){
          outp.Write(3);outp.Write(b.Root);outp.Write(b.RootId);outp.Write(b.Code);
          outp.Write(b.Rows.Count);
          foreach(var row in b.Rows){outp.Write(row.Source);outp.Write(row.Target);outp.Write(row.Id);outp.Write(row.ParentId);}
          outp.Flush();
          var data=ProtectedData.Protect(ms.ToArray(),Purpose,DataProtectionScope.CurrentUser);
          using(var f=new FileStream(FileName(b,".pending"),FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,FileOptions.WriteThrough)){
            f.Write(data,0,data.Length);f.Flush(true);
          }
        }
      }
    }
    void Rename(Batch b,string ext,string after){
      using(var dir=new Guard(Folder)){
        string name=FileName(b,ext);
        // Match the receipt to this batch, refusing foreign replacements and hard links.
        var previous=Load(name);
        if(!Identical(previous,b))
          throw new Stop("恢复记录已更换。","The recovery record was replaced.");
        using(var w=new Bound(name,false,true))w.MoveTo(FileName(b,after));
      }
    }
    public void Finish(Batch b){Rename(b,".pending",".rbr");}
    public void CloseReceipt(Batch b){
      Rename(b,Bound.Missing(FileName(b,".pending"))?".rbr":".pending",".restored");
    }
    public Batch Load(string path){
      if(!String.Equals(Path.GetDirectoryName(path),Folder,StringComparison.OrdinalIgnoreCase)||
         !Regex.IsMatch(Path.GetFileName(path),@"^[a-f0-9]{32}\.(pending|rbr)$"))throw new Stop("收据目录无效。","The receipt folder is invalid.");
      using(var folder=new Guard(Folder))
      using(var doc=new Bound(path,false,false)){
        if(new FileInfo(path).Length>1024*1024)throw new Stop("收据过大。","The receipt is too large.");
        byte[] raw=ProtectedData.Unprotect(File.ReadAllBytes(path),Purpose,DataProtectionScope.CurrentUser);
        using(var r=new BinaryReader(new MemoryStream(raw),Encoding.UTF8)){
          if(r.ReadInt32()!=3)throw new Stop("不支持的收据版本。","This receipt version is not supported.");
          var b=new Batch{Root=r.ReadString(),RootId=r.ReadString(),Code=r.ReadString(),Empty=false};
          if(Path.GetFileNameWithoutExtension(path)!=b.Code)throw new Stop("收据不匹配。","The receipt does not match.");
          int count=r.ReadInt32();
          if(count<1||count>Batch.Limit)throw new Stop("收据项数无效。","The receipt item count is invalid.");
          for(int i=0;i<count;i++)b.Rows.Add(new Item(r.ReadString(),r.ReadString(),r.ReadString(),r.ReadString()));
          if(r.BaseStream.Position!=raw.Length)throw new Stop("无效收据。","The receipt is invalid.");
          b.Validate();
          return b;
        }
      }
    }
  }
}
