#if TESTS
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace BridgeFiles {
  sealed partial class Window {
    static void Check(bool condition,string step){
      if(!condition)throw new InvalidOperationException(step);
    }
    static void Drain(Task task){
      // Keep this test's invisible WinForms message queue alive; no real app is controlled.
      var timeout=Stopwatch.StartNew();
      while(!task.IsCompleted&&timeout.ElapsedMilliseconds<8500){
        Application.DoEvents();Thread.Sleep(10);
      }
      Check(task.IsCompleted,"task timed out");task.GetAwaiter().GetResult();
    }
    void RenderPanel(string target,Rectangle workingArea,int dpi){
      Check(!Visible,"No interactive window expected");
      float scale=dpi/96f;
      var body=panel;
      Controls.Remove(body);
      body.Dock=DockStyle.None;body.Bounds=workingArea;
      // Synthesize physical-pixel bounds and matching fonts. Do not change the display DPI.
      body.Font=new Font(Font.FontFamily,Font.Size*scale);
      heading.Font=new Font(Font.FontFamily,16*scale,FontStyle.Bold);
      for(int i=0;i<body.RowStyles.Count;i++){
        if(body.RowStyles[i].SizeType==SizeType.Absolute)body.RowStyles[i].Height*=scale;
      }
      body.CreateControl();body.PerformLayout();
      foreach(Control c in body.Controls){
        if(!c.Visible||String.IsNullOrEmpty(c.Text)||c==selected)continue;
        if(c.Width<34||c.Height<15)throw new InvalidOperationException("Control outside layout: "+c.Text);
        if(c is ComboBox)continue;
        Size size=TextRenderer.MeasureText(c.Text,c.Font,new Size(Math.Max(16,c.ClientSize.Width-6),8192),
          TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|TextFormatFlags.WordBreak);
        Check(size.Height<=c.ClientSize.Height,"Text clipped: "+c.Text);
      }
      var activeMode=mode.SelectedItem as string;
      if(mode.Visible&&activeMode!=null){
        Size name=TextRenderer.MeasureText(activeMode,mode.Font);
        Check(name.Width<mode.ClientSize.Width-22,"Mode selector clipped: "+activeMode);
      }
      Check(workingArea.Contains(heading.Bounds)&&(!apply.Visible||workingArea.Contains(apply.Bounds)),
        "Title or confirmation outside view");
      using(var bitmap=new Bitmap(body.Width,body.Height)){
        bitmap.SetResolution(dpi,dpi);
        body.DrawToBitmap(bitmap,new Rectangle(Point.Empty,body.Size));
        Check(!Visible&&!Directory.Exists(state),"Unexpected UI or I/O effect");
        int ink=0;
        for(int y=0;y<bitmap.Height;y+=4)for(int x=0;x<bitmap.Width;x+=4)
          if(bitmap.GetPixel(x,y).GetBrightness()<0.65)ink++;
        Check(ink>=300,"Missing rendered controls");
        using(var stream=new FileStream(target,FileMode.CreateNew))bitmap.Save(stream,ImageFormat.Png);
      }
      Controls.Add(body);body.Dock=DockStyle.Fill;
      Disconnect();
      Check(plan==null&&list.Items.Count==0&&code.TextLength==0&&!monitor.Enabled&&preview.Enabled,
        "The window did not release local state");
    }
    public void RenderTo(string target,string screen,int dpi){
      Check(chinese==DefaultChinese(CultureInfo.CurrentUICulture),"Default Windows display language mismatch");
      mode.SelectedIndex=screen=="scan"||screen=="setup"?1:0;
      Check(selected.AutoEllipsis,"Long paths must not expand the layout");
      PickFolder(@"C:\Example\"+new String('A',92)+@"\照片照片照片照片照片照片照片");
      prefix.Text="Custom-资料";
      if(screen!="setup"){
        var demo=new Batch{Empty=screen=="scan",Root=selectedRoot};
        if(demo.Empty){
          demo.Rows.Add(new Item(@"Photos\旅行 2026","none","fixture","fixture"));
          demo.Rows.Add(new Item(@"Library\备用","none","fixture","fixture"));
          demo.Rows.Add(new Item(@"Lecture\讲义","none","fixture","fixture"));
          Announce("发现 3 个空文件夹，未作更改。","Found 3 empty folders. Nothing changed.");
        } else {
          demo.Rows.Add(new Item("Synthetic long title — "+new string('W',55)+"-会议记录.txt","Custom-资料-001.txt","fixture","fixture"));
          demo.Rows.Add(new Item("周二会议记录.txt","Custom-资料-002.txt","fixture","fixture"));
          Announce("预计改名 2 项，跳过 0 项。请核对列表。","Preview: 2 to rename, 0 skipped. Review the list.");
        }
        plan=demo;lease=new Lease("http://127.0.0.1:1");ControlsState();ShowRows(plan,false);
        Check(apply.Enabled!=demo.Empty&&!browse.Enabled&&!preview.Enabled&&stop.Enabled&&!monitor.Enabled,"Incorrect preview controls");
        using(var dialog=RenameReview(demo)){
          Check(dialog.AcceptButton==dialog.CancelButton&&dialog.CancelButton.DialogResult==DialogResult.Cancel,
            "The default confirmation action must have no side effects");
          Check(dialog.Text==T("核对改名范围","Review rename scope"),"Untranslated consent");
        }
      }
      var selectedMode=mode.SelectedIndex;var root=selectedRoot;var prior=lease;
      SetLanguage(!chinese);
      Check(liveCulture()&&mode.SelectedIndex==selectedMode&&selectedRoot==root&&prefix.Text=="Custom-资料"&&lease==prior,
        "Language change must not change selection, prefix, or authorization");
      SetLanguage(!chinese);
      Check(emptyList.Text==T("生成预览或扫描后，结果会显示在这里。","Your preview or scan results will appear here."),
        "The empty preview must be localized");
      if(screen=="rename"){
        Check(list.Items[0].ToolTipText.Length>100&&list.Items[0].Text.Contains("会议记录"),"Full original name missing");
      }
      if(screen=="scan")Check(!apply.Enabled&&list.Items[0].SubItems[1].Text==T("当前为空 · 只读","Empty · read-only"),
        "Read-only rows must be localized");
      float scale=dpi/96f;
      RenderPanel(target,new Rectangle(0,0,(int)Math.Ceiling(760*scale),(int)Math.Ceiling(530*scale)),dpi);
    }
    bool liveCulture(){
      return (language.Text=="English"&&codeTitle.Text=="连接码")||(language.Text=="中文"&&codeTitle.Text=="Pairing code");
    }

    public void PairOnLoopback(string folder,string input,bool scan){
      Check(!Visible&&liveCulture()&&!monitor.Enabled,"Pair tests cannot operate a visible desktop app");
      mode.SelectedIndex=scan?1:0;
      Drain(Preview());
      Check(status.Text==T("先选一个普通文件夹。","Choose a regular folder first."),"Folder selection precondition");
      PickFolder(folder);
      prefix.Text="Fixture Only-测试";
      code.Text=input;
      Check(code.UseSystemPasswordChar,"Pairing code must be masked");
      Drain(Preview());
      Check(!busy&&plan!=null&&plan.Rows.Count==3&&plan.Empty==scan&&selectedRoot==folder&&
        lease!=null&&monitor.Enabled&&code.TextLength==0,"First pairing and preview");
      Check(status.Text.Contains(T(scan?"未作更改":"预计改名",scan?"Nothing changed":"Preview:")),
        "Localized successful claim status");
      Check(apply.Enabled!=scan,"Read-only scan must not enable Apply");
      var before=plan;
      var held=lease;
      SetLanguage(!chinese);
      Check(liveCulture()&&plan==before&&lease==held&&mode.SelectedIndex==(scan?1:0)&&
        prefix.Text=="Fixture Only-测试"&&selectedRoot==folder&&code.TextLength==0,
        "Language switch must preserve live lease and scope");
      SetLanguage(!chinese);
      Console.WriteLine("PAIRED");Console.Out.Flush();
      Check(Console.ReadLine()=="withdrawn","Expected a synthetic, authenticated withdrawal");
      // Do not race a previous async tick; the real WinForms timer must clear
      // scope after the authenticated withdrawal, without any forced test click.
      var wait=Stopwatch.StartNew();
      while(lease!=null&&wait.ElapsedMilliseconds<8500){Application.DoEvents();Thread.Sleep(10);}
      bool notice=status.Text==T("连接已断开。请回到网页重新取码。","Disconnected. Return to the website to get a new code.");
      Check(notice&&lease==null&&plan==null&&code.TextLength==0&&list.Items.Count==0&&!monitor.Enabled&&!apply.Enabled,
        "Withdrawal state: notice="+notice+", lease="+(lease!=null)+", plan="+(plan!=null)+", timer="+monitor.Enabled+", busy="+busy);
      // The same code was spent, even though the user did not apply their preview.
      PickFolder(folder);code.Text=input;Drain(Preview());
      Check(status.Text.StartsWith(T("连接码过期、已用过或与模式不符。","The code expired, has been used, or does not match the mode."))&&
        plan==null&&lease==null&&code.TextLength==0&&selectedRoot==folder&&!apply.Enabled,
        "Friendly renewal after reuse must preserve the folder and not authorize mutation");
      Check(Directory.EnumerateFileSystemEntries(folder).Count()==3&&!Directory.Exists(state),"Preview or failed authorization wrote files");
      Check(File.ReadAllText(Path.Combine(Path.GetDirectoryName(folder),"unrelated.txt"))=="mine","Unrelated fixture changed");
      Console.WriteLine("LOCALIZED-REVOKED");Console.Out.Flush();
    }
  }
  static class VisualChecks {
    static string Fixture(){
      var dir=Environment.GetEnvironmentVariable("RB_VISUAL_ONLY");
      if(String.IsNullOrEmpty(dir)||!Path.GetFileName(dir).StartsWith("ui-fixture-")||!Directory.Exists(dir))
        throw new Exception("Missing isolated output folder");
      return Path.GetFullPath(dir);
    }
    [STAThread] static void Main(string[] args){
      Console.OutputEncoding=new System.Text.UTF8Encoding(false);
      try{
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        string dir=Fixture();
        if(args.Length==1&&args[0]=="--pair-window"){
          var root=Path.GetFullPath(Environment.GetEnvironmentVariable("RB_TEST_ROOT"));
          if(!Regex.IsMatch(Path.GetFileName(root),@"^sandbox-live-[a-zA-Z0-9_-]+$")||Path.GetDirectoryName(dir)!=root||
              File.ReadAllText(Path.Combine(root,"fixtures.only"))!="synthetic")
            throw new Exception("Missing synthetic directory");
          var locale=Environment.GetEnvironmentVariable("RB_TEST_LOCALE");
          var mode=Environment.GetEnvironmentVariable("RB_TEST_MODE");
          if((locale!="zh-CN"&&locale!="en-US")||(mode!="rename"&&mode!="empty"))throw new Exception("Invalid fixture");
          Thread.CurrentThread.CurrentUICulture=CultureInfo.GetCultureInfo(locale);
          using(var window=new Window(()=>new Lease(Environment.GetEnvironmentVariable("RB_TEST_ORIGIN"))))
            window.PairOnLoopback(Path.Combine(root,"data"),Console.ReadLine(),mode=="empty");
          return;
        }
        if(args.Length!=0)throw new Exception("Unknown visual fixture");
        foreach(string name in new[]{"zh-CN","en-US"})
          foreach(int dpi in new[]{96,144,192})
            foreach(string type in new[]{"setup","rename","scan"}){
              Thread.CurrentThread.CurrentUICulture=CultureInfo.GetCultureInfo(name);
              using(var window=new Window())
                window.RenderTo(Path.Combine(dir,name+"-"+dpi+"-"+type+".png"),type,dpi);
            }
        Console.WriteLine("PASS hidden WinForms: 18 layouts, both languages, 96/144/192 DPI bounds, localized consent and preserved scope");
      }catch(Exception e){
        Console.WriteLine("FAILED "+e.GetType().Name+": "+e.Message);
        Environment.ExitCode=2;
      }
    }
  }
}
#endif
