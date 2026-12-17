// Remote Bridge file companion. Local only, fixed transforms, no shell.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.ComponentModel;

namespace BridgeFiles {
  sealed class Stop : Exception {
    public readonly string English;
    public Stop(string chinese,string english):base(chinese){English=english;}
  }
  sealed class Bound : IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct Info {
      public uint Attr; public System.Runtime.InteropServices.ComTypes.FILETIME Created, Access, Written;
      public uint Volume, BigSize, Size, Links, High, Low;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern SafeFileHandle CreateFile(string name,uint access,uint share,IntPtr security,uint mode,uint flags,IntPtr h);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle handle,out Info info);
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle handle,int cls,IntPtr info,uint length);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern uint GetFileAttributes(string name);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern uint GetFinalPathNameByHandle(SafeFileHandle handle,StringBuilder output,uint size,uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateDirectory(string name,IntPtr security);

    readonly SafeFileHandle handle;
    public readonly string Id;
    public Bound(string path,bool dir,bool change) {
      if(dir&&change)throw new Stop("不支持移动目录。","Folders are not moved.");
      // The source handle forbids rename/replacement. Never follow a junction or symlink.
      handle=CreateFile(path,0x80u|(change?0x10000u:0u),change&&!dir?1u:3u,IntPtr.Zero,3,0x02200000u,IntPtr.Zero);
      if(handle.IsInvalid) throw new Stop("对象已变化、不可用或正在使用。请重新预览。","This item changed, is unavailable, or is in use. Preview again.");
      // Do not accept short-name or alternate-volume spellings of protected locations.
      var canonical=new StringBuilder(512);
      uint length=GetFinalPathNameByHandle(handle,canonical,512,0);
      Info i;
      if(length==0||length>=512||!string.Equals(canonical.ToString(),@"\\?\"+path,StringComparison.OrdinalIgnoreCase)||
         !GetFileInformationByHandle(handle,out i) || (i.Attr&0x400)!=0 || ((i.Attr&16)!=0)!=dir ||
         (!dir&&i.Links!=1) || (change&&(i.Attr&7)!=0)) {
        handle.Dispose(); throw new Stop("跳过受保护、隐藏、链接或类型发生变化的对象。","Protected, hidden, linked, or changed items are not handled.");
      }
      Id=i.Volume+":"+i.High+":"+i.Low+":"+i.Created.dwHighDateTime+":"+i.Created.dwLowDateTime;
      if(!dir)Id+=":"+i.BigSize+":"+i.Size+":"+i.Written.dwHighDateTime+":"+i.Written.dwLowDateTime;
    }
    public void MoveTo(string destination) {
      // FILE_RENAME_INFO: ReplaceIfExists = FALSE, RootDirectory = NULL.
      // Use the verified source handle and pinned destination parents, not copy/delete.
      byte[] name=Encoding.Unicode.GetBytes(destination);
      int offset=IntPtr.Size*2+4;
      byte[] raw=new byte[offset+name.Length+2];
      Buffer.BlockCopy(BitConverter.GetBytes(name.Length),0,raw,offset-4,4);
      Buffer.BlockCopy(name,0,raw,offset,name.Length);
      IntPtr p=Marshal.AllocHGlobal(raw.Length);
      try {
        Marshal.Copy(raw,0,p,raw.Length);
        if(!SetFileInformationByHandle(handle,3,p,(uint)raw.Length))
          throw new Stop("未移动此项。目标已存在、被占用或系统拒绝操作。","This item was not moved. The destination exists, is in use, or Windows refused the change.");
      } finally { Marshal.FreeHGlobal(p); }
    }
    public static bool Missing(string name) {
      if(GetFileAttributes(name)!=0xFFFFFFFF)return false;
      int fail=Marshal.GetLastWin32Error();
      if(fail==2||fail==3)return true;
      throw new Stop("无法安全确认目标是否存在。","Could not safely check whether the destination exists.");
    }
    public static void NewFolder(string name) {
      if(!CreateDirectory(name,IntPtr.Zero))throw new Stop("无法独占创建收据目录。","Could not create the receipt folder safely.");
    }
    public void Dispose(){handle.Dispose();}
  }

  sealed class Guard : IDisposable {
    readonly List<Bound> locks=new List<Bound>();
    public string Last;
    public Guard(string folder) {
      try {
        string current=Path.GetPathRoot(folder);
        foreach(string part in folder.Substring(current.Length).Split(new[]{'\\'},StringSplitOptions.RemoveEmptyEntries)){
          current=Path.Combine(current,part);
          var b=new Bound(current,true,false);locks.Add(b);Last=b.Id;
        }
      } catch {Dispose();throw;}
    }
    public bool Includes(string id){return locks.Any(f=>String.Equals(f.Id,id,StringComparison.Ordinal));}
    public void Dispose(){foreach(var f in locks)f.Dispose();locks.Clear();}
  }

  sealed class Item {
    public string Source, Target, Id, ParentId;
    public Item(string a,string b,string id,string parent){Source=a;Target=b;Id=id;ParentId=parent;}
  }

  sealed class Batch {
    public string Root, RootId, Code;
    public bool Empty;
    public List<Item> Rows=new List<Item>();
    public int Skipped;
    public const int Limit=200;
    public static StringComparer Match=StringComparer.OrdinalIgnoreCase;
    public static string Norm(string s){return s.Normalize(NormalizationForm.FormKC).ToUpperInvariant();}
    public static bool Inside(string root,string path) {
      return path.StartsWith(root+"\\",StringComparison.OrdinalIgnoreCase);
    }
    public static void SafeName(string name){
      string normalized=Norm(name);
      if(string.IsNullOrWhiteSpace(normalized)||name.Length>180||
         normalized.IndexOfAny(Path.GetInvalidFileNameChars())>=0||normalized.TrimEnd(' ','.')!=normalized||
         Regex.IsMatch(normalized,@"[\u202a-\u202e\u2066-\u2069]")||
         Regex.IsMatch(normalized.Split('.')[0].TrimEnd(),@"^(CON|PRN|AUX|NUL|CLOCK\$|CONIN\$|CONOUT\$|COM[0-9]|LPT[0-9])$"))
        throw new Stop("名称含有 Windows 保留字、无效字符或有歧义的结尾。","The name contains a Windows reserved word, an invalid character, or an ambiguous ending.");
    }
    static string CheckRoot(string folder){
      if(string.IsNullOrWhiteSpace(folder)||!Regex.IsMatch(folder,@"^[a-zA-Z]:\\")||folder.Contains(":\\\\"))throw new Stop("只支持本机固定磁盘的普通目录。","Choose a regular folder on this PC's fixed drive.");
      var path=Path.GetFullPath(folder).TrimEnd('\\');
      if(path.Length<4||path.Length>190||!Match.Equals(path,folder.TrimEnd('\\'))||
         new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed||
         !Match.Equals(new DriveInfo(Path.GetPathRoot(path)).DriveFormat,"NTFS"))throw new Stop("请选择本机 NTFS 盘上的普通文件夹。","Choose a regular folder on a local NTFS drive.");
      foreach(string part in path.Substring(3).Split('\\')){
        SafeName(part);
        if(Regex.IsMatch(Norm(part),@"^(SYSTEM32|WINSXS|WINDOWS|PROGRAM FILES( \(X86\))?|PROGRAMDATA|APPDATA|SYSTEM VOLUME INFORMATION|\$RECYCLE\.BIN|RECOVERY|RECYCLER|TASKbridge-恢复-.*|TASKbridge-RECEIPTS)$",RegexOptions.IgnoreCase))
          throw new Stop("不能选择系统、应用或恢复目录。","System, application, and recovery folders cannot be selected.");
      }
      foreach(var tag in new[]{Environment.SpecialFolder.Windows,Environment.SpecialFolder.ProgramFiles,
                         Environment.SpecialFolder.ProgramFilesX86,Environment.SpecialFolder.CommonApplicationData,
                         Environment.SpecialFolder.ApplicationData,Environment.SpecialFolder.LocalApplicationData}){
        string protect=Environment.GetFolderPath(tag);
        if(protect.Length>0&&(Match.Equals(path,protect)||Inside(protect,path)||Inside(path,protect)))
          throw new Stop("不能选择系统或应用数据目录。","System and application data folders cannot be selected.");
      }
      string home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
      if(Match.Equals(path,home)||Inside(path,home)||Match.Equals(path,Path.GetPathRoot(path)+"Users")||
         (File.GetAttributes(path)&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint|FileAttributes.ReadOnly))!=0)
        throw new Stop("不能选择整盘、用户主目录、隐藏目录或链接。","Do not select an entire drive, a user home, a hidden folder, or a link.");
      return path;
    }
    public string Absolute(string relative){
      if(Path.IsPathRooted(relative)||relative.Contains("/")||relative.Contains(":"))throw new Stop("路径无效。","That path is not valid.");
      foreach(string part in relative.Split('\\')) SafeName(part);
      string p=Path.GetFullPath(Path.Combine(Root,relative));
      if(p.Length>244||!Inside(Root,p))throw new Stop("路径太长或超出所选范围。","The path is too long or outside the selected folder.");
      return p;
    }
    static string Suffix(string original){
      foreach(var suffix in new[]{".tar.gz",".tar.xz",".tar.bz2",".tar.zst",".d.ts",".user.js"})
        if(original.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))return original.Substring(original.Length-suffix.Length);
      return Path.GetExtension(original);
    }
    public static Batch Preview(string folder,bool empty,string prefix,Func<bool> keepGoing=null){
      var b=new Batch{Root=CheckRoot(folder),Empty=empty,Code=Guid.NewGuid().ToString("N")};
      using(var rootLock=new Guard(b.Root)){
        b.RootId=rootLock.Last;
        if(empty) {
          int seen=0;
          b.Visit(b.Root,0,ref seen,b.RootId,keepGoing);
        } else {
          SafeName(prefix);
          if(prefix.Length>80)throw new Stop("前缀过长。","The prefix is too long.");
          if(prefix.StartsWith(".")||prefix.StartsWith("TaskBridge-",StringComparison.OrdinalIgnoreCase))
            throw new Stop("请选择非隐藏、非恢复区名称的前缀。","Choose a prefix that does not mark files as hidden or part of the recovery area.");
          var names=new HashSet<string>(StringComparer.Ordinal);
          string[] all=Directory.EnumerateFileSystemEntries(b.Root).Take(1001).ToArray();
          if(all.Length>1000)throw new Stop("请先缩小目录范围。","Choose a smaller folder first.");
          foreach(var full in all)names.Add(Norm(Path.GetFileName(full)));
          foreach(string file in all.OrderBy(s=>s,Match)){
            if(keepGoing!=null&&!keepGoing())throw new Stop("预览已停止。","Preview stopped.");
            string name=Path.GetFileName(file);
            FileAttributes flags=File.GetAttributes(file);
            if((flags&(FileAttributes.Directory|FileAttributes.Hidden|FileAttributes.ReadOnly|FileAttributes.System|FileAttributes.ReparsePoint))!=0||
               name.StartsWith(".")||name.StartsWith("TaskBridge-",StringComparison.OrdinalIgnoreCase)||
               Match.Equals(file,System.Reflection.Assembly.GetExecutingAssembly().Location)){
              b.Skipped++;continue;
            }
            SafeName(name);
            string proposed=prefix+"-"+(b.Rows.Count+1).ToString("D3")+Suffix(name);
            SafeName(proposed);
            if(!names.Add(Norm(proposed))||!Bound.Missing(b.Absolute(proposed)))throw new Stop("目标名冲突。请换一个前缀，不做覆盖、互换或仅改大小写。","A proposed name conflicts. Change the prefix. No overwrites, swaps, or case-only renames.");
            using(var item=new Bound(b.Absolute(name),false,false))b.Rows.Add(new Item(name,proposed,item.Id,b.RootId));
            if(b.Rows.Count>Limit)throw new Stop("一次最多处理 200 项，请缩小范围。","A batch can contain up to 200 items. Choose a smaller folder.");
          }
        }
      }
      return b;
    }
    void Visit(string dir,int level,ref int seen,string parent,Func<bool> keepGoing){
      if(keepGoing!=null&&!keepGoing())throw new Stop("扫描已停止。","Scan stopped.");
      if(level>30||++seen>2000)throw new Stop("目录过深或项目过多，请缩小范围。","This folder is too deep or has too many items. Choose a smaller folder.");
      using(var held=new Bound(dir,true,false)){
        bool clear=true;
        foreach(var child in Directory.EnumerateFileSystemEntries(dir)){
          clear=false;
          if(++seen>2000)throw new Stop("目录项目过多，请缩小范围。","There are too many items. Choose a smaller folder.");
          string name=Path.GetFileName(child);
          var a=File.GetAttributes(child);
          if((a&FileAttributes.Directory)==0)continue;
          if((a&(FileAttributes.ReparsePoint|FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReadOnly))!=0||
            name.StartsWith(".")||name.StartsWith("TaskBridge-",StringComparison.OrdinalIgnoreCase)){
            Skipped++;continue;
          }
          CheckRoot(child);
          Visit(child,level+1,ref seen,held.Id,keepGoing);
        }
        if(level>0&&clear){
          string key=dir.Substring(Root.Length+1);
          Absolute(key);
          Rows.Add(new Item(key,"仅查看 · 当前为空",held.Id,parent));
          if(Rows.Count>Limit)throw new Stop("一次最多列出 200 个空目录。","Up to 200 empty folders can be listed at a time.");
        }
      }
    }
    public void Validate(){
      if(Empty)throw new Stop("空目录只能查看，不会移动或删除。","Empty folders are read-only. Nothing is moved or deleted.");
      if(!Regex.IsMatch(Code,"^[a-f0-9]{32}$")||Rows.Count<1||Rows.Count>Limit)throw new Stop("没有可执行的项目。","There are no items to process.");
      CheckRoot(Root);
      using(var d=new Guard(Root))if(d.Last!=RootId)throw new Stop("选择的文件夹已被替换。","The selected folder was replaced.");
      var original=new HashSet<string>();var target=new HashSet<string>();
      foreach(var item in Rows){
        Absolute(item.Source);Absolute(item.Target);
        if(!original.Add(Norm(item.Source)) || !target.Add(Norm(item.Target)))throw new Stop("名称冲突。","Names conflict.");
        if(item.Source.Contains("\\")||item.Target.Contains("\\")||Suffix(item.Source)!=Suffix(item.Target))
          throw new Stop("扩展名或目标路径不可更改。","The extension and destination path cannot be changed.");
      }
      if(original.Overlaps(target))throw new Stop("不能交换文件名或只改大小写。","Swaps and case-only renames are not allowed.");
    }
    static void Available(string destination){
      string dir=Path.GetDirectoryName(destination),file=Norm(Path.GetFileName(destination));
      if(!Bound.Missing(destination)||Directory.EnumerateFileSystemEntries(dir).Any(n=>Norm(Path.GetFileName(n))==file))
        throw new Stop("目标名称已被占用，未覆盖。","The target name is taken. Nothing was overwritten.");
    }
    void Move(Item row,bool restore,Func<bool> online){
      string from=Absolute(restore?row.Target:row.Source),to=Absolute(restore?row.Source:row.Target);
      using(var a=new Guard(Path.GetDirectoryName(from)))
      using(var b=new Guard(Path.GetDirectoryName(to)))
      using(var src=new Bound(from,false,true)){
        if((restore?b.Last:a.Last)!=row.ParentId)
          throw new Stop("父目录自预览后已被替换。","The parent folder was replaced after the preview.");
        if(src.Id!=row.Id)throw new Stop("对象自预览后已被替换或编辑。","This item was replaced or edited after the preview.");
        if(!online())throw new Stop("连接中断或已取消。已停止后续更改。","Connection lost or operation cancelled. No further changes will be made.");
        Available(to);
        src.MoveTo(to);
      }
    }
    public void Apply(Journal journal,Func<bool> online,Action<int> changed){
      Validate();
      using(var transaction=journal.Mutation())
      using(var root=new Guard(Root)){
        if(root.Last!=RootId||!online())throw new Stop("连接失效或目录已变化。","The connection expired or the folder changed.");
        foreach(var row in Rows){
          Available(Absolute(row.Target));
          using(var item=new Bound(Absolute(row.Source),false,true)){
            if(item.Id!=row.Id||row.ParentId!=RootId)throw new Stop("来源在预览后发生变化，未开始执行。","The source changed after the preview. No changes started.");
          }
        }
        if(!online())throw new Stop("连接失效，新任务未开始。","The connection expired. The task did not start.");
        journal.Begin(this);
        int count=0;
        foreach(var row in Rows){Move(row,false,online);changed(++count);}
        journal.Finish(this);
      }
    }
    // Only offer identities that actually moved. An interrupted batch can
    // contain both untouched names and renamed names; a preview isn't a receipt.
    public List<Item> Restorable(){
      Validate();
      var result=new List<Item>();
      using(var root=new Guard(Root)){
        if(root.Last!=RootId)throw new Stop("原目录已更换。","The original folder was replaced.");
        foreach(var row in Rows.AsEnumerable().Reverse()){
          if(row.ParentId!=RootId)throw new Stop("原父目录已变化。","The original parent folder changed.");
          string original=Absolute(row.Source);
          if(!Bound.Missing(original)){
            using(var present=new Bound(original,false,false)){
              if(present.Id!=row.Id)throw new Stop("原位置已有其他项目，恢复已停止，不会覆盖。","Something else is at the original path. Recovery stopped without overwriting.");
            }
            continue;
          }
          Available(original);
          using(var renamed=new Bound(Absolute(row.Target),false,true)){
            if(renamed.Id!=row.Id)throw new Stop("改名后的文件已更改。请先核对，未覆盖。","The renamed file changed. Review it first. Nothing was overwritten.");
          }
          result.Add(row);
        }
      }
      return result;
    }
    public int Undo(Journal journal,List<Item> visible=null,Func<bool> keepGoing=null){
      Validate();
      int count=0;
      using(var transaction=journal.Mutation()){
        using(var root=new Guard(Root)){
          if(root.Last!=RootId)throw new Stop("原目录已更换。","The original folder was replaced.");
          var rows=Restorable();
          if(visible!=null&&!visible.SequenceEqual(rows))throw new Stop("恢复范围已变化，请重新核对。","The recovery scope changed. Review the new preview.");
          foreach(var row in rows){
            Move(row,true,keepGoing??(()=>true));count++;
          }
        }
        journal.CloseReceipt(this);
      }
      return count;
    }
  }
}
