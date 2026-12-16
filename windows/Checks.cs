#if TESTS
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
namespace BridgeFiles {
  static class Checks {
    static string root;
    static int steps;
    static string Folder(string rel){
      string p=Path.Combine(root,rel);Directory.CreateDirectory(p);return p;
    }
    static void Require(bool ok,string test){if(!ok)throw new Exception("Failed: "+test);steps++;}
    static void Refused(Action f,string test){try{f();}catch(Stop){steps++;return;}throw new Exception("Did not stop: "+test);}
    static Journal Store(string rel){return new Journal(Path.Combine(root,"journal-"+rel));}
    static string Put(string folder,string name,string text){
      string path=Path.Combine(folder,name);
      using(var file=new StreamWriter(new FileStream(path,FileMode.CreateNew)))file.Write(text);
      return path;
    }
    static void Main(string[] args){
      root=Path.GetFullPath(Environment.GetEnvironmentVariable("RB_TEST_ROOT"));
      if(!Path.GetFileName(root).StartsWith("sandbox-")||!File.Exists(Path.Combine(root,"fixtures.only")))throw new Exception("Sandbox not prepared");
      if(args.Length>0&&args[0]=="--crash-test"){
        string f=Folder("crash");Put(f,"one.txt","first");Put(f,"two.txt","second");
        Batch.Preview(f,false,"Test").Apply(Store("crash"),()=>true,i=>{if(i==1)Environment.Exit(23);});
        throw new Exception("Expected isolated process termination");
      }
      if(args.Length>0&&args[0]=="--recover-test"){
        var j=Store("crash");
        var b=j.Load(j.List().Single());
        Require(File.Exists(Path.Combine(b.Root,"Test-001.txt")),"crashed after write");
        Require(b.Undo(j)==1,"one row recovered");
        Require(File.ReadAllText(Path.Combine(b.Root,"one.txt"))=="first"&&File.ReadAllText(Path.Combine(b.Root,"two.txt"))=="second","survivors");
        Require(j.List().Length==0,"no active receipt after undo");
        Console.WriteLine("PASS subsequent startup: "+steps+" checks");return;
      }
      {
        string folder=Folder("rename");var journal=Store("rename");
        string a=Put(folder,"alpha.tar.gz","AAA");string b=Put(folder,"Bravo.TXT","bbb");Folder("rename/child");
        var plan=Batch.Preview(folder,false,"会议资料");
        Require(plan.Rows.Count==2&&plan.Rows[0].Target=="会议资料-001.tar.gz"&&plan.Rows[1].Target=="会议资料-002.TXT","extensions/order");
        plan.Apply(journal,()=>true,i=>{});
        Require(File.ReadAllText(plan.Absolute(plan.Rows[0].Target))=="AAA","first moved");
        Require(new FileInfo(journal.List().Single()).Extension==".rbr","receipt");
        Require(journal.Load(journal.List().Single()).Undo(journal)==2,"normal undo");
        Require(File.ReadAllText(a)=="AAA"&&File.ReadAllText(b)=="bbb","bytes unchanged");
        foreach(string s in new[]{"NUL","a.","COM¹","CON.txt","A:B","../a","m\\x","LPT2","CONIN$","ABC ",".  "})
          Refused(()=>Batch.SafeName(s),"reserved");
        Refused(()=>plan.Absolute(@"..\outside.txt"),"boundary");
        Refused(()=>plan.Absolute("C:\\Windows"),"rooted");
        Refused(()=>Batch.Preview(Path.GetPathRoot(folder),false,"A"),"drive");
        Refused(()=>Batch.Preview(Environment.GetFolderPath(Environment.SpecialFolder.Windows),false,"A"),"Windows");
        plan.Rows[0].Target="ALPHA.tar.gz";Refused(plan.Validate,"case-only");
        plan.Rows[0].Target=plan.Rows[1].Source;Refused(plan.Validate,"exchange");
      }
      {
        var j=Store("interrupted");string f=Folder("interrupted");
        string original=Put(f,"alpha.txt","first"),second=Put(f,"beta.txt","second");
        var b=Batch.Preview(f,false,"X");int done=0;
        Refused(()=>b.Apply(j,()=>done==0,n=>done=n),"lost lease");
        Require(done==1&&File.Exists(second)&&!File.Exists(original),"no further writes");
        var recovered=j.Load(j.List().Single());
        Require(recovered.Restorable().Count==1,"restore preview excludes untouched rows");
        Require(recovered.Undo(j,recovered.Restorable())==1&&File.ReadAllText(original)=="first","verified partial restore");
      }
      {
        string f=Folder("conflict");string src=Put(f,"input.txt","keep");
        var b=Batch.Preview(f,false,"Test");string other=Put(f,"Test-001.txt","unrelated");
        Refused(()=>b.Apply(Store("conflict"),()=>true,i=>{}),"appeared after preview");
        Require(File.ReadAllText(src)=="keep"&&File.ReadAllText(other)=="unrelated","no overwrite");
      }
      {
        string f=Folder("unicode");Put(f,"Name.txt","old");Put(f,"e\u0301-001.txt","other");
        Refused(()=>Batch.Preview(f,false,"é"),"normalized collision");
      }
      {
        string f=Folder("empty");
        string e=Folder("empty/a/sub");string h=Folder("empty/b");string marker=Put(h,"hidden.txt","hidden");
        File.SetAttributes(marker,FileAttributes.Hidden);Folder("empty/c");
        var b=Batch.Preview(f,true,"");
        Require(b.Rows.Count==2&&b.Rows[0].Source==@"a\sub","strictly empty directories only");
        Require(Directory.Exists(e)&&File.Exists(marker),"scan only, including hidden");
        Refused(b.Validate,"cannot be promoted to write plan");
        Refused(()=>b.Apply(null,()=>true,i=>{}),"cannot apply read-only result");
        Refused(()=>b.Undo(null),"cannot apply directory undo");
        Refused(()=>{using(var x=new Bound(e,true,true)){}},"never acquire move access to a directory");
        Require(!Directory.Exists(Path.Combine(root,"journal-empty")),"no receipts for scan");
      }
      {
        string f=Folder("empty-change");string e=Folder("empty-change/data");
        var b=Batch.Preview(f,true,"");string late=Put(e,"late.txt","later");
        Refused(()=>b.Apply(null,()=>true,i=>{}),"late file before any possible write");
        Require(File.ReadAllText(late)=="later","late file untouched");
        Require(Batch.Preview(f,true,"").Rows.Count==0,"fresh read reflects concurrent writer");
      }
      {
        string f=Folder("concurrent");string e=Folder("concurrent/keep");
        int visits=0;
        var b=Batch.Preview(f,true,"",()=>{if(++visits==2)Put(e,"new.txt","survived");return true;});
        Require(b.Rows.Count==0&&File.ReadAllText(Path.Combine(e,"new.txt"))=="survived","arrival during scan");
        Refused(()=>Batch.Preview(f,true,"",()=>false),"cancellation during scan");
      }
      {
        string f=Folder("links");var ext=Path.Combine(root,"unselected","stay.txt");
        Require(File.Exists(ext),"junction marker");
        Require(Batch.Preview(f,true,"").Rows.Count==0,"junction excluded in tree");
        Refused(()=>Batch.Preview(Path.Combine(f,"link"),false,"X"),"junction as root");
        Require(File.ReadAllText(ext).Trim()=="outside","outside unchanged");
      }
      {
        string f=Folder("recover-conflict");var j=Store("recover-conflict");Put(f,"one.txt","first");
        var b=Batch.Preview(f,false,"X");b.Apply(j,()=>true,i=>{});string replacement=Put(f,"one.txt","other");
        Refused(()=>b.Undo(j),"later file at source");
        Require(File.ReadAllText(replacement)=="other"&&File.ReadAllText(Path.Combine(f,"X-001.txt"))=="first","original and replacement remain");
      }
      {
        string f=Folder("same-extension");Put(f,"one.txt","1");Put(f,"two.txt","2");
        var plan=Batch.Preview(f,false,"X");plan.Rows[0].Target="two.txt";plan.Rows[1].Target="one.txt";
        Refused(plan.Validate,"same-extension swap");
        Refused(()=>Batch.Preview(f,false,".invisible"),"hidden prefix");
        Refused(()=>Batch.Preview(f,false,"TaskBridge-receipt"),"protected prefix");
      }
      {
        var j=Store("partial2");string f=Folder("partial2");
        string one=Put(f,"A.txt","1"),two=Put(f,"B.txt","2"),three=Put(f,"C.txt","3");
        var b=Batch.Preview(f,false,"X");int count=0;
        Refused(()=>b.Apply(j,()=>count<2,i=>count=i),"lost lease after 2/3");
        Require(count==2&&!File.Exists(one)&&!File.Exists(two)&&File.ReadAllText(three)=="3","only two changed");
        Require(j.Load(j.List().Single()).Undo(j)==2&&File.ReadAllText(one)=="1"&&File.ReadAllText(two)=="2","two restored");
      }
      {
        string f=Folder("changed-parent");Put(f,"one.txt","old");
        var b=Batch.Preview(f,false,"Test");var j=Store("parent");b.Apply(j,()=>true,i=>{});
        string alt=Path.Combine(root,"stored-parent");
        if(!Batch.Inside(root,f)||!Batch.Inside(root,alt)||Directory.Exists(alt))throw new Exception("test scope");
        Directory.Move(f,alt);
        Directory.CreateDirectory(f);
        Refused(()=>j.Load(j.List().Single()).Undo(j),"unknown parent blocked");
        Require(!Directory.EnumerateFileSystemEntries(f).Any()&&File.Exists(Path.Combine(alt,"Test-001.txt")),"new folder unchanged");
      }
      {
        string f=Folder("changed-file"),input=Put(f,"old.txt","before");
        var b=Batch.Preview(f,false,"Y");var j=Store("edited");
        File.AppendAllText(input," edited");
        Refused(()=>b.Apply(j,()=>true,i=>{}),"edited input");
        Require(File.ReadAllText(input)=="before edited"&&j.List().Length==0,"edited file not renamed and no stale receipt");
      }
      {
        string f=Folder("interrupted-undo");Put(f,"A.txt","1");Put(f,"B.txt","2");
        var b=Batch.Preview(f,false,"X");var j=Store("interrupt-undo");b.Apply(j,()=>true,i=>{});
        int count=0;var before=b.Restorable();
        Refused(()=>b.Undo(j,before,()=>++count<2),"stop mid-undo");
        Require(b.Restorable().Count==1,"new restore plan needed");
        Refused(()=>b.Undo(j,before),"refuse stale restore scope");
        Require(b.Undo(j,b.Restorable())==1&&File.Exists(Path.Combine(f,"A.txt"))&&File.Exists(Path.Combine(f,"B.txt")),"resume undo");
      }
      Console.WriteLine("PASS local synthetic checks: "+steps);
    }
  }
}
#endif
