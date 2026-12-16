#if TESTS
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace BridgeFiles {
  static class LeaseChecks {
    static void Check(bool condition){if(!condition)throw new Exception("Local verification failed");}
    static void Signal(string value){Console.WriteLine(value);Console.Out.Flush();}
    static void Main(){
      try { Verify(); }
      catch(Exception e) { Signal("FAILED "+e.GetType().Name);Environment.ExitCode=2; }
    }
    static void Verify(){
      string root=Path.GetFullPath(Environment.GetEnvironmentVariable("RB_TEST_ROOT"));
      Check(Regex.IsMatch(Path.GetFileName(root),@"^sandbox-live-[a-zA-Z0-9_\-]+$")&&
        File.ReadAllText(Path.Combine(root,"fixtures.only"))=="synthetic");
      using(var safety=new Guard(root))
      using(var lease=new Lease(Environment.GetEnvironmentVariable("RB_TEST_ORIGIN"))){
        string type=Environment.GetEnvironmentVariable("RB_TEST_MODE");
        bool empty=type=="empty";
        Check(type=="rename"||empty);
        lease.Claim(Console.ReadLine(),empty);
        Check(lease.Live());
        string data=Path.Combine(root,"data");
        Batch b=Batch.Preview(data,empty,"Preview");
        Check(b.Rows.Count==3);
        bool interrupted=Environment.GetEnvironmentVariable("RB_TEST_DROP")=="yes";
        if(empty){
          Signal("SCANNED");
          Check(Console.ReadLine()=="continue");
          Check(lease.Live()==!interrupted);
          Check(Directory.GetDirectories(data).Length==3);
          foreach(var r in b.Rows)Check(Directory.Exists(b.Absolute(r.Source))&&
             !Directory.EnumerateFileSystemEntries(b.Absolute(r.Source)).Any());
          Check(!Directory.Exists(Path.Combine(root,"receipts")));
          Check(File.ReadAllText(Path.Combine(root,"unrelated.txt"))=="mine");
          Signal("READONLY");return;
        }
        var j=new Journal(Path.Combine(root,"receipts"));
        int changed=0;bool lost=false;
        try {
          b.Apply(j,()=>lease.Live(),n=>{
            changed=n;
            if(n==1){
              Signal("FIRST");
              Check(Console.ReadLine()=="continue");
            }
          });
        } catch(Stop) { lost=true; }
        Check(lost==interrupted&&changed==(lost?1:3));
        string receipt=j.List().Single();
        Check(Path.GetExtension(receipt)==(lost?".pending":".rbr"));
        for(int i=0;i<b.Rows.Count;i++){
          Check(Bound.Missing(b.Absolute(b.Rows[i].Source))==(i<changed));
          Check(Bound.Missing(b.Absolute(b.Rows[i].Target))!=(i<changed));
        }
        Check(j.Load(receipt).Undo(j)==changed&&j.List().Length==0);
        Check(Directory.GetFiles(j.Folder).Length==1&&Directory.GetFiles(j.Folder,"*.restored").Length==1);
        foreach(var row in b.Rows){
          Check(Bound.Missing(b.Absolute(row.Target))&&!Bound.Missing(b.Absolute(row.Source)));
        }
        Check(File.ReadAllText(Path.Combine(root,"unrelated.txt"))=="mine");
        foreach(var row in b.Rows)Check(File.ReadAllText(b.Absolute(row.Source))==row.Source);
        Signal(lost?"RECOVERED":"DONE");
      }
    }
  }
}
#endif
