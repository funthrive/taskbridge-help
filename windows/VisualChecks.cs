#if TESTS
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
namespace BridgeFiles {
  sealed partial class Window {
    public void RenderTo(string target,bool readOnly){
      if(Visible)throw new Exception("No interactive window expected");
      mode.SelectedIndex=readOnly?1:0;
      var demo=new Batch{Empty=readOnly};
      demo.Rows.Add(readOnly?new Item(@"活动照片\备用","仅查看 · 当前为空","fixture","fixture"):
        new Item("周一会议记录.txt","资料-001.txt","fixture","fixture"));
      demo.Rows.Add(readOnly?new Item(@"社团\备份","仅查看 · 当前为空","fixture","fixture"):
        new Item("周二会议记录.txt","资料-002.txt","fixture","fixture"));
      demo.Rows.Add(readOnly?new Item(@"备课\讲义","仅查看 · 当前为空","fixture","fixture"):
        new Item("周三会议记录.txt","资料-003.txt","fixture","fixture"));
      selected.Text="示例文件夹";plan=demo;lease=new Lease("http://127.0.0.1:1");ControlsState();
      status.Text=readOnly?"只读扫描完成。发现 3 个空目录，未作任何更改。":"预计处理 3 项。请核对上方列表。";
      ShowRows(plan,false);
      if(apply.Enabled==readOnly||browse.Enabled||preview.Enabled||!stop.Enabled||monitor.Enabled)
        throw new Exception("Incorrect UI state");
      var body=Controls[0];Size shape=body.Size;
      // Render a detached child panel. No top-level window is ever displayed.
      Controls.Remove(body);body.Dock=DockStyle.None;body.Size=shape;
      body.CreateControl();body.PerformLayout();
      using(var bitmap=new Bitmap(body.Width,body.Height)){
        body.DrawToBitmap(bitmap,new Rectangle(Point.Empty,body.Size));
        if(Visible||Directory.Exists(state))throw new Exception("Unexpected UI or IO effect");
        int ink=0;
        for(int y=0;y<bitmap.Height;y+=4)for(int x=0;x<bitmap.Width;x+=4)
          if(bitmap.GetPixel(x,y).GetBrightness()<0.65)ink++;
        if(ink<300)throw new Exception("Missing rendered controls");
        using(var stream=new FileStream(target,FileMode.CreateNew))
          bitmap.Save(stream,ImageFormat.Png);
      }
      Controls.Add(body);body.Dock=DockStyle.Fill;
      Disconnect();
      if(plan!=null||list.Items.Count!=0||code.TextLength!=0||monitor.Enabled||!preview.Enabled)
         throw new Exception("The window did not release its state");
    }
  }
  static class VisualChecks {
    [STAThread] static void Main(){
      var dir=Environment.GetEnvironmentVariable("RB_VISUAL_ONLY");
      if(!Path.GetFileName(dir).StartsWith("ui-fixture-")||!Directory.Exists(dir))
        throw new Exception("Missing isolated output folder");
      Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
      using(var window=new Window()){
        window.RenderTo(Path.Combine(dir,"rename.png"),false);
        window.RenderTo(Path.Combine(dir,"empty.png"),true);
      }
      Console.WriteLine("PASS hidden WinForms preview: rename, read-only scan and state reset");
    }
  }
}
#endif
