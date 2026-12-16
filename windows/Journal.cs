using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace BridgeFiles {
  sealed class Journal {
    public readonly string Folder;
    static readonly byte[] Purpose=Encoding.UTF8.GetBytes("TaskBridge local file recovery v3");
    public Journal(string directory){
      Folder=Path.GetFullPath(directory);
      using(var parent=new Guard(Path.GetDirectoryName(Folder))){
        if(Bound.Missing(Folder))Bound.NewFolder(Folder);
      }
      using(var locked=new Guard(Folder)){}
    }
    public string FileName(Batch b,string ext){
      if(!Regex.IsMatch(b.Code,"^[a-f0-9]{32}$"))throw new Stop("收据无效。","The receipt is invalid.");
      return Path.Combine(Folder,b.Code+ext);
    }
    public string[] List(){
      using(var g=new Guard(Folder)){
        return Directory.EnumerateFiles(Folder).Where(p=>Regex.IsMatch(Path.GetFileName(p),@"^[a-f0-9]{32}\.(pending|rbr)$"))
          .OrderBy(p=>Path.GetExtension(p)==".pending"?0:1).ThenByDescending(p=>File.GetLastWriteTimeUtc(p)).ToArray();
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
        if(previous.Code!=b.Code||previous.RootId!=b.RootId||previous.Rows.Count!=b.Rows.Count)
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
