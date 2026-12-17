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
      string p=Path.GetFullPath(Path.Combine(root,rel));Directory.CreateDirectory(p);return p;
    }
    static void Require(bool ok,string test){if(!ok)throw new Exception("Failed: "+test);steps++;}
    static void Refused(Action f,string test){try{f();}catch(Stop){steps++;return;}throw new Exception("Did not stop: "+test);}
    static Journal Store(string rel){return new Journal(Path.Combine(root,"journal-"+rel));}
    static string Put(string folder,string name,string text){
      string path=Path.Combine(folder,name);
      using(var file=new StreamWriter(new FileStream(path,FileMode.CreateNew)))file.Write(text);
      return path;
    }
    static Batch Renamed(Journal j,string folder,string prefix){
      var batch=Batch.Preview(folder,false,prefix);
      batch.Apply(j,()=>true,i=>{});
      System.Threading.Thread.Sleep(30);
      return batch;
    }
    static string Receipt(Journal j,Batch b){return j.FileName(b,".rbr");}
    static string Hash(string path){using(var hash=SHA256.Create())return Convert.ToBase64String(hash.ComputeHash(File.ReadAllBytes(path)));}
    static void RefusedWith(Action f,string fragment,string label){
      try{f();}catch(Stop e){Require(e.English.Contains(fragment),label+" wording");return;}
      throw new Exception("Did not stop: "+label);
    }
    static void ChoicePrepare(){
      var j=Store("history-restart");
      foreach(string name in new[]{"A","B"}){
        var f=Folder("history-restart/"+name);
        Put(f,"one.txt",name+"-one");Put(f,"two.txt",name+"-two");Renamed(j,f,"Local");
      }
      Put(Path.Combine(root,"history-restart","B"),"one.txt","created after rename");
      Console.WriteLine("PREPARED separate completed A/B receipts with B conflict");
    }
    static void ChoiceRestart(){
      var j=Store("history-restart");
      var paths=j.List();var choices=j.Completed();
      Require(paths.Length==2&&choices.Length==2&&choices[0].Root.EndsWith("\\B")&&choices[1].Root.EndsWith("\\A"),
        "quick restore still sorts newest B before A after separate process startup");
      var first=j.Load(paths[0]);var other=j.Load(paths[1]);string oldA=Hash(paths[1]),oldB=Hash(paths[0]);
      RefusedWith(()=>j.Review(),"Something else is at the original path","B refuses original-name conflict");
      var staged=j.Review(paths[1],true);
      Require(staged.Rows.Count==2&&staged.Chosen&&staged.Batch.Code==other.Code&&
        Hash(paths[1])==oldA&&Hash(paths[0])==oldB&&File.Exists(other.Absolute(staged.Rows[0].Target)),
        "A history preview is read-only and selected by receipt identity");
      int attempts=0;
      Refused(()=>j.Restore(staged,()=>++attempts<2),"interrupted selected restore");
      Require(j.List().Length==2&&Hash(paths[0])==oldB&&Hash(paths[1])==oldA,"interruption preserves both receipt bytes");
      Refused(()=>j.Restore(staged,()=>true),"changed scope must review again");
      var next=j.Review(paths[1],true);
      Require(next.Rows.Count==1&&j.Restore(next,()=>true)==1&&File.ReadAllText(other.Absolute("one.txt"))=="A-one"&&
        File.ReadAllText(other.Absolute("two.txt"))=="A-two","retry restores only the remainder of independent A");
      Require(Hash(paths[0])==oldB&&j.List().Single()==paths[0]&&
        File.ReadAllText(first.Absolute("one.txt"))=="created after rename"&&
        File.ReadAllText(first.Absolute("Local-001.txt"))=="B-one","B conflict and original bytes remain untouched");
      File.Move(first.Absolute("one.txt"),first.Absolute("blocked-copy.txt"));
      Require(j.Restore(j.Review(),()=>true)==2&&File.ReadAllText(first.Absolute("one.txt"))=="B-one"&&
        File.ReadAllText(first.Absolute("blocked-copy.txt"))=="created after rename","B can retry after removing collision without overwrite");
      Console.WriteLine("PASS restart and independent selection: "+steps+" checks");
    }
    static void AliasPrepare(){
      var j=Store("history-alias");
      foreach(string name in new[]{"A","B"}){
        var f=Folder("history-alias/"+name);
        Put(f,"one.txt",name+"-fixture");Renamed(j,f,"Local");
      }
    }
    static void AliasCheck(){
      var j=Store("history-alias");
      var paths=j.List();
      Require(paths.Length==2&&j.Load(paths[1]).Root.EndsWith("\\A"),"selected path is the original regular A");
      Require(j.Completed().Count(r=>!r.Available)==1,"unverifiable junction receipt remains visible but unavailable");
      RefusedWith(()=>j.Review(paths[1],true),"newer receipt","reject overlap through a reparse alias");
      var A=Path.Combine(root,"history-alias","A");
      var B=Path.Combine(root,"history-alias","B-original");
      Require(File.ReadAllText(Path.Combine(A,"Local-001.txt"))=="A-fixture"&&
        File.ReadAllText(Path.Combine(B,"Local-001.txt"))=="B-fixture","alias check touched neither directory");
      Console.WriteLine("PASS replaced root / junction: "+steps+" checks");
    }
    static void HistoryPolicy(){
      {
        var j=Store("history-busy");var f=Folder("history-busy");var input=Put(f,"one.txt","Keep original");
        var batch=Batch.Preview(f,false,"First");
        Exception error=null;
        using(var hold=j.Mutation()){
          var other=new System.Threading.Thread(()=>{
            try{batch.Apply(new Journal(j.Folder),()=>true,n=>{});}
            catch(Exception failure){error=failure;}
          });
          other.IsBackground=true;
          other.Start();Require(other.Join(8000),"second local operation did not hang");
        }
        Require(error is Stop&&((Stop)error).English.Contains("Another window")&&
          File.ReadAllText(input)=="Keep original"&&j.List().Length==0,"same-store concurrent writer stopped before writes");
      }
      {
        var j=Store("history-same");var f=Folder("history-same");Put(f,"one.txt","same");
        var old=Renamed(j,f,"First");var newer=Renamed(j,f,"Second");
        RefusedWith(()=>j.Review(Receipt(j,old),true),"newer receipt","same folder refuses out-of-order");
        var tied=DateTime.UtcNow.AddMinutes(-1);
        File.SetLastWriteTimeUtc(Receipt(j,old),tied);File.SetLastWriteTimeUtc(Receipt(j,newer),tied);
        RefusedWith(()=>j.Review(Receipt(j,old),true),"newer receipt","same folder at indistinguishable time is conservative");
        File.SetLastWriteTimeUtc(Receipt(j,newer),DateTime.UtcNow);
        Require(j.Restore(j.Review(),()=>true)==1&&j.Restore(j.Review(Receipt(j,old),true),()=>true)==1&&
          File.ReadAllText(Path.Combine(f,"one.txt"))=="same","dependent changes can be restored newest first");
      }
      {
        var j=Store("history-parent");var f=Folder("history-parent");var c=Folder("history-parent/child");
        Put(f,"one.txt","parent");Put(c,"one.txt","child");
        var old=Renamed(j,f,"First");Renamed(j,c,"Second");
        RefusedWith(()=>j.Review(Receipt(j,old),true),"newer receipt","parent/child dependency");
        Require(j.List().Length==2,"no automatic skip or archive");
      }
      {
        var j=Store("history-moved");var a=Folder("history-moved/A");var b=Folder("history-moved/B");
        Put(a,"one.txt","same physical file");
        var older=Renamed(j,a,"First");
        File.Move(older.Absolute("First-001.txt"),Path.Combine(b,"relocated.txt"));
        Renamed(j,b,"Second");
        RefusedWith(()=>j.Review(Receipt(j,older),true),"newer receipt","disjoint directories still depend on a shared NTFS file");
        Require(j.List().Length==2&&File.ReadAllText(Path.Combine(b,"Second-001.txt"))=="same physical file",
          "dependency with moved object is unchanged");
      }
      {
        var j=Store("history-corrupt");var a=Folder("history-corrupt/A");var b=Folder("history-corrupt/B");
        Put(a,"one.txt","A");Put(b,"one.txt","B");
        var first=Renamed(j,a,"First");var later=Renamed(j,b,"Second");
        File.WriteAllText(Receipt(j,later),"synthetic corrupt receipt");
        Require(j.Completed().Count(r=>!r.Available)==1,"unreadable receipt listed but not selectable");
        RefusedWith(()=>j.Review(Receipt(j,first),true),"newer receipt","unknown newer receipt fails closed without skip");
        Require(j.List().Length==2&&File.ReadAllText(Receipt(j,later))=="synthetic corrupt receipt","failed receipt remains untouched");
      }
      {
        var j=Store("history-pending");var a=Folder("history-pending/A");var b=Folder("history-pending/B");
        Put(a,"one.txt","A");Put(b,"one.txt","B1");Put(b,"two.txt","B2");
        var finished=Renamed(j,a,"First");
        var review=j.Review(Receipt(j,finished),true);
        var pending=Batch.Preview(b,false,"Second");int moved=0;
        Refused(()=>pending.Apply(j,()=>moved==0,i=>moved=i),"genuine simulated disconnection after first change");
        Require(j.List().First().EndsWith(".pending"),"pending receipt first");
        RefusedWith(()=>j.Completed(),"unfinished task","chooser cannot bypass pending");
        RefusedWith(()=>j.Restore(review,()=>true),"unfinished task","confirmation rechecks new pending");
        var c=Folder("history-pending/C");Put(c,"one.txt","C");
        RefusedWith(()=>Batch.Preview(c,false,"Third").Apply(j,()=>true,i=>{}),
          "unfinished","pending still prevents a new task");
        Require(File.ReadAllText(Path.Combine(c,"one.txt"))=="C"&&j.List().Length==2,"no new task writes");
        Require(j.Restore(j.Review(),()=>true)==1&&File.ReadAllText(Path.Combine(b,"one.txt"))=="B1"&&
          File.ReadAllText(Path.Combine(b,"two.txt"))=="B2","quick recovery still resumes the pending receipt");
        Require(j.Restore(j.Review(Receipt(j,finished),true),()=>true)==1,"older receipt after pending resolved");
      }
      {
        var j=Store("history-new-conflict");var a=Folder("history-new-conflict/A");var b=Folder("history-new-conflict/B");
        Put(a,"one.txt","A");Put(b,"one.txt","B");
        var first=Renamed(j,a,"First");Renamed(j,b,"Second");
        var path=Receipt(j,first);string before=Hash(path);
        var ready=j.Review(path,true);
        string collision=Put(a,"one.txt","arrived after preview");
        RefusedWith(()=>j.Restore(ready,()=>true),"original path","confirmation rechecks a new conflicting name");
        Require(Hash(path)==before&&File.ReadAllText(collision)=="arrived after preview"&&
          File.ReadAllText(Path.Combine(a,"First-001.txt"))=="A","no overwrite and no archive");
        File.Move(collision,Path.Combine(a,"held-copy.txt"));
        Require(j.Restore(j.Review(path,true),()=>true)==1&&File.ReadAllText(Path.Combine(a,"held-copy.txt"))=="arrived after preview",
          "new verified preview permits safe retry");
      }
    }
    static void Main(string[] args){
      root=Path.GetFullPath(Environment.GetEnvironmentVariable("RB_TEST_ROOT"));
      if(!Path.GetFileName(root).StartsWith("sandbox-")||!File.Exists(Path.Combine(root,"fixtures.only")))throw new Exception("Sandbox not prepared");
      if(args.Length==1&&args[0]=="--choice-prepare"){ChoicePrepare();return;}
      if(args.Length==1&&args[0]=="--choice-restart"){ChoiceRestart();return;}
      if(args.Length==1&&args[0]=="--alias-prepare"){AliasPrepare();return;}
      if(args.Length==1&&args[0]=="--alias-check"){AliasCheck();return;}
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
      HistoryPolicy();
      Console.WriteLine("PASS local synthetic checks: "+steps);
    }
  }
}
#endif
