using System;
using System.Drawing;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace BridgeFiles {
  sealed class ReviewDialog : Form {
    readonly Button positive=new Button();
    readonly Button negative=new Button();
    public ReviewDialog(string title,string note,string approve,string cancel){
      Text=title;StartPosition=FormStartPosition.CenterParent;ShowInTaskbar=false;
      MinimizeBox=false;MaximizeBox=false;FormBorderStyle=FormBorderStyle.FixedDialog;
      AutoScaleMode=AutoScaleMode.Dpi;ClientSize=new Size(555,322);
      Font=SystemFonts.MessageBoxFont;
      var panel=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Padding=new Padding(16)};
      panel.RowStyles.Add(new RowStyle(SizeType.Percent,100));panel.RowStyles.Add(new RowStyle(SizeType.Absolute,56));
      var body=new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,
        Dock=DockStyle.Fill,Text=note,TabStop=true,AccessibleName=title};
      var row=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,WrapContents=false};
      foreach(var b in new[]{negative,positive}){
        b.AutoSize=true;b.AutoSizeMode=AutoSizeMode.GrowAndShrink;b.MinimumSize=new Size(106,40);
        b.Padding=new Padding(9,0,9,0);row.Controls.Add(b);
      }
      positive.Text=approve;positive.DialogResult=DialogResult.OK;positive.TabIndex=1;
      negative.Text=cancel;negative.DialogResult=DialogResult.Cancel;negative.TabIndex=0;
      panel.Controls.Add(body,0,0);panel.Controls.Add(row,0,1);Controls.Add(panel);
      // Enter on the dialog and Escape both default to no change.
      CancelButton=AcceptButton=negative;
      Shown+=(o,e)=>negative.Focus();
    }
  }

  sealed class ReceiptPicker : Form {
    readonly ListView items=new ListView{View=View.Details,Dock=DockStyle.Fill,FullRowSelect=true,
      HideSelection=false,MultiSelect=false,ShowItemToolTips=true};
    readonly Button open=new Button(),cancelButton=new Button();
    public string Selection {
      get{
        var row=items.SelectedItems.Count==1?items.SelectedItems[0].Tag as ReceiptRow:null;
        return row!=null&&row.Available?row.Path:null;
      }
    }
    public ReceiptPicker(IEnumerable<ReceiptRow> rows,bool zh){
      Text=zh?"选择本机恢复收据":"Choose a local recovery receipt";
      StartPosition=FormStartPosition.CenterParent;ShowInTaskbar=false;MinimizeBox=false;
      MinimumSize=new Size(480,328);ClientSize=new Size(625,400);
      AutoScaleMode=AutoScaleMode.Dpi;Font=SystemFonts.MessageBoxFont;
      var box=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(15),ColumnCount=1,RowCount=3};
      box.RowStyles.Add(new RowStyle(SizeType.Absolute,53));
      box.RowStyles.Add(new RowStyle(SizeType.Percent,100));
      box.RowStyles.Add(new RowStyle(SizeType.Absolute,52));
      var hint=new Label{AutoSize=false,Dock=DockStyle.Fill,UseMnemonic=false,
        Text=zh?"先选收据再预览。此处不会改动文件。同一目录或有关联的批次须按顺序恢复。":
          "Choose a receipt to preview it. No files change here. Related batches must be restored in order."};
      items.AccessibleName=Text;items.Columns.Add(zh?"记录时间":"Recorded",152);
      items.Columns.Add(zh?"文件夹":"Folder",290);items.Columns.Add(zh?"项目":"Items",60);
      items.SizeChanged+=(o,e)=>items.Columns[1].Width=Math.Max(125,items.ClientSize.Width-items.Columns[0].Width-items.Columns[2].Width-25);
      var date=CultureInfo.GetCultureInfo(zh?"zh-CN":"en-US");
      foreach(var row in rows){
        var name=row.Available?Path.GetFileName(row.Root):(zh?"无法核对此收据":"Receipt unavailable");
        var li=new ListViewItem(new[]{row.Time.ToLocalTime().ToString("g",date),name,
          row.Available?row.Count.ToString(date):"—"});
        li.Tag=row;li.ToolTipText=row.Available?row.Root:name;
        if(!row.Available)li.ForeColor=SystemColors.GrayText;
        items.Items.Add(li);
      }
      var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,WrapContents=false};
      foreach(var button in new[]{cancelButton,open}){
        button.AutoSize=true;button.MinimumSize=new Size(110,39);button.Padding=new Padding(9,0,9,0);
        actions.Controls.Add(button);
      }
      open.Text=zh?"预览恢复":"Preview recovery";open.Enabled=false;
      open.Click+=(o,e)=>{if(Selection!=null)DialogResult=DialogResult.OK;};
      items.SelectedIndexChanged+=(o,e)=>open.Enabled=Selection!=null;
      cancelButton.Text=zh?"取消":"Cancel";cancelButton.DialogResult=DialogResult.Cancel;
      // Selecting a row, Enter and Escape are never a request to restore a file.
      CancelButton=AcceptButton=cancelButton;
      box.Controls.Add(hint,0,0);box.Controls.Add(items,0,1);box.Controls.Add(actions,0,2);Controls.Add(box);
      Shown+=(o,e)=>items.Focus();
    }
#if TESTS
    internal ListView TestRows {get{return items;}}
    internal Button TestPreview {get{return open;}}
#endif
  }

  sealed partial class Window : Form {
    readonly TableLayoutPanel panel=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=5,RowCount=8,Padding=new Padding(18)};
    readonly Label modeTitle=NameLabel(),modeHint=NameLabel(),heading=NameLabel();
    readonly Label prefixTitle=NameLabel(),codeTitle=NameLabel(),privacy=NameLabel(),footer=NameLabel();
    readonly Label status=NameLabel(),selected=NameLabel(),emptyList=NameLabel();
    readonly TextBox code=new TextBox{MaxLength=20,UseSystemPasswordChar=true};
    readonly TextBox prefix=new TextBox{MaxLength=80};
    readonly ComboBox mode=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
    readonly ListView list=new ListView{View=View.Details,FullRowSelect=true,GridLines=false,HideSelection=false,Dock=DockStyle.Fill};
    readonly Button browse=new Button(),preview=new Button(),apply=new Button(),recover=new Button(),
      receipts=new Button(),stop=new Button(),language=new Button{UseMnemonic=false};
    readonly TableLayoutPanel recoveryActions=new TableLayoutPanel{ColumnCount=2,RowCount=1,Padding=new Padding(0)};
    readonly Timer monitor=new Timer{Interval=3000};
    readonly Func<Lease> openLease=()=>new Lease();
#if TESTS
    readonly string state=Path.Combine(Environment.GetEnvironmentVariable("RB_VISUAL_ONLY"),"unused");
    internal Window(Func<Lease> openTestLease):this(){openLease=openTestLease;}
#else
    readonly string state=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TaskBridge-Receipts");
#endif
    volatile bool stopping=false;
    bool busy,waiting,exit,chinese,localizing,customPrefix;
    string zhStatus="",enStatus="";
    Batch plan;
    List<Item> undoRows;
    RecoveryReview undoReview;
    Lease lease;
    string selectedRoot;

    internal static bool DefaultChinese(CultureInfo system){return system.TwoLetterISOLanguageName=="zh";}
    string T(string zh,string en){return chinese?zh:en;}
    Journal Storage(){return new Journal(state);}
    static Label NameLabel(){return new Label{TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false};}
    void Announce(string zh,string en){zhStatus=zh;enStatus=en;status.Text=T(zh,en);}
    void Explain(Exception error,string zhMore="",string enMore=""){
      var stopped=error as Stop;
      string zh=stopped==null?"无法安全完成。请检查权限和恢复收据，未确认的项目请勿覆盖。":stopped.Message;
      string en=stopped==null?"Could not finish safely. Check permissions and receipts. Do not overwrite unchecked items.":stopped.English;
      Announce(zh+zhMore,en+enMore);
    }
    static void Place(TableLayoutPanel panel,Control control,int x,int y,int span){
      control.Dock=DockStyle.Fill;control.Margin=new Padding(4);
      panel.Controls.Add(control,x,y);
      if(span>1)panel.SetColumnSpan(control,span);
    }
    public Window(){
      Font=SystemFonts.MessageBoxFont;
      MinimumSize=new Size(760,530);Size=new Size(925,655);
      StartPosition=FormStartPosition.CenterScreen;AutoScaleMode=AutoScaleMode.Dpi;
      BackColor=Color.FromArgb(246,248,249);ForeColor=Color.FromArgb(22,52,76);
      panel.Font=Font;panel.BackColor=BackColor;panel.ForeColor=ForeColor;
      foreach(var percent in new[]{14,28,16,21,21})panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,percent));
      foreach(var height in new[]{45,40,41,45,-1,52,56,42})
        panel.RowStyles.Add(height>0?new RowStyle(SizeType.Absolute,height):new RowStyle(SizeType.Percent,100));
      Controls.Add(panel);heading.Font=new Font(Font.FontFamily,16,FontStyle.Bold);
      Place(panel,heading,0,0,2);Place(panel,privacy,2,0,2);Place(panel,language,4,0,1);
      Place(panel,modeTitle,0,1,1);Place(panel,mode,1,1,1);Place(panel,codeTitle,2,1,1);Place(panel,code,3,1,2);
      Place(panel,prefixTitle,0,2,1);Place(panel,prefix,1,2,1);Place(panel,modeHint,2,2,3);
      selected.AutoEllipsis=true;
      Place(panel,selected,0,3,3);Place(panel,browse,3,3,1);Place(panel,preview,4,3,1);
      list.Columns.Add("",355);list.Columns.Add("",420);list.ShowItemToolTips=true;
      list.SizeChanged+=(o,e)=>{int width=Math.Max(240,(list.ClientSize.Width-24)/2);list.Columns[0].Width=width;list.Columns[1].Width=width;};
      var results=new Panel{BackColor=Color.White,BorderStyle=BorderStyle.FixedSingle};
      list.BorderStyle=BorderStyle.None;
      emptyList.TextAlign=ContentAlignment.MiddleCenter;emptyList.ForeColor=Color.FromArgb(73,99,117);
      emptyList.Dock=DockStyle.Fill;emptyList.Padding=new Padding(12);
      results.Controls.Add(list);results.Controls.Add(emptyList);
      Place(panel,results,0,4,5);Place(panel,status,0,5,5);
      recoveryActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,57));
      recoveryActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,43));
      Place(recoveryActions,recover,0,0,1);Place(recoveryActions,receipts,1,0,1);
      Place(panel,recoveryActions,0,6,2);recoveryActions.Margin=new Padding(0);
      Place(panel,stop,2,6,1);Place(panel,apply,3,6,2);
      Place(panel,footer,0,7,5);
      apply.BackColor=Color.FromArgb(22,76,108);apply.ForeColor=Color.White;apply.FlatStyle=FlatStyle.Flat;
      foreach(var b in new[]{language,browse,preview,recover,receipts,stop,apply})b.UseMnemonic=false;
      mode.SelectedIndexChanged+=(o,e)=>{if(!localizing)ControlsState();};
      prefix.TextChanged+=(o,e)=>{if(!localizing)customPrefix=true;};
      language.Click+=(o,e)=>SetLanguage(!chinese);
      browse.Click+=(o,e)=>{
        using(var picker=new FolderBrowserDialog{ShowNewFolderButton=false,
          Description=T("选择要整理的普通文件夹","Choose a regular folder to organize")}){
          if(picker.ShowDialog(this)==DialogResult.OK)PickFolder(picker.SelectedPath);
        }
      };
      preview.Click+=async(o,e)=>await Preview();
      apply.Click+=async(o,e)=>{if(undoRows!=null)await ConfirmRestore();else await Apply();};
      recover.Click+=(o,e)=>Restore();
      receipts.Click+=async(o,e)=>await ChooseReceipt();
      stop.Click+=(o,e)=>{stopping=true;
        Announce("已停止；不再开始新的操作。","Stopped. No new operations will start.");
        if(!busy)Disconnect();
      };
      FormClosing+=(o,e)=>{
        stopping=true;exit=true;
        if(busy){e.Cancel=true;Announce("正在停止…","Stopping…");return;}
        monitor.Stop();if(lease!=null)lease.Dispose();
      };
      monitor.Tick+=async(o,e)=>await CheckConnection();
      Shown+=(o,e)=>CheckPending();
      SetLanguage(DefaultChinese(CultureInfo.CurrentUICulture));
      Announce("先选模式和文件夹，再从网页取连接码。粘贴后立即点预览或扫描。",
        "Choose a mode and folder first. Get the code from the site, then paste it and select Preview or Scan.");
    }

    void SetLanguage(bool useChinese){
      chinese=useChinese;localizing=true;
      try{
        Text=T("TaskBridge · 本机文件整理","TaskBridge · Local files");
        privacy.Text=T("路径和文件名只留在这台电脑。","Paths and filenames stay on this PC.");
        footer.Text=T("改名前保存加密收据。断联停止新改名；可在本机恢复。扫描只读。",
          "Rename receipts are encrypted. Disconnecting stops new changes. Scans never write.");
        language.Text=T("English","中文");
        language.AccessibleName=T("Switch to English","切换为中文");
        modeTitle.Text=mode.AccessibleName=T("模式","Mode");
        prefixTitle.Text=prefix.AccessibleName=T("命名前缀","Name prefix");
        codeTitle.Text=code.AccessibleName=T("连接码","Pairing code");
        browse.Text=T("选择文件夹","Choose folder");
        recover.Text=T("恢复上次变更","Restore last changes");
        receipts.Text=T("选择收据","Choose receipt");
        int active=Math.Max(0,mode.SelectedIndex);
        mode.BeginUpdate();
        try{
          mode.Items.Clear();
          mode.Items.AddRange(new object[]{T("批量改文件名","Bulk rename"),T("扫描空目录（只读）","Scan empty folders (read-only)")});
          mode.SelectedIndex=active;
        }finally{mode.EndUpdate();}
        // Localization is visual only after a task has begun. Do not overwrite an
        // entered prefix, change the folder/mode, reacquire a lease or touch receipts.
        if(!customPrefix&&!busy&&plan==null)prefix.Text=T("资料","Files");
        emptyList.Text=T("生成预览或扫描后，结果会显示在这里。",
          "Your preview or scan results will appear here.");
        selected.AccessibleName=T("所选文件夹","Selected folder");
        status.Text=T(zhStatus,enStatus);
        ControlsState();
        if(plan!=null)ShowRows(plan,undoRows!=null);
      }finally{localizing=false;}
    }
    void PickFolder(string folder){
      if(busy||plan!=null||String.IsNullOrWhiteSpace(folder))return;
      selectedRoot=folder;selected.Text=folder;list.Items.Clear();
    }
    void ControlsState(){
      mode.Enabled=code.Enabled=browse.Enabled=preview.Enabled=recover.Enabled=receipts.Enabled=!busy&&plan==null;
      bool setup=plan==null, renaming=mode.SelectedIndex==0;
      prefix.Enabled=mode.Enabled&&renaming;
      panel.SuspendLayout();
      mode.Visible=modeTitle.Visible=modeHint.Visible=setup;
      prefix.Visible=prefixTitle.Visible=setup&&renaming;
      browse.Visible=preview.Visible=recoveryActions.Visible=setup;
      panel.SetColumnSpan(selected,setup?3:5);
      panel.RowStyles[1].Height=setup?Math.Max(40,(int)Math.Ceiling(Font.GetHeight()*2.2)):0;
      panel.RowStyles[2].Height=setup?Math.Max(41,(int)Math.Ceiling(Font.GetHeight()*2.2)):0;
      code.Visible=codeTitle.Visible=setup;
      selected.Text=undoRows!=null?plan.Root:selectedRoot??T("尚未选择文件夹","No folder selected");
      selected.AccessibleDescription=selected.Text;
      emptyList.Visible=setup;list.Visible=!setup;
      heading.Text=undoRows!=null?T("恢复改名","Restore file names"):
        setup?T("本机整理","Organize locally"):
        plan.Empty?T("空目录 · 只读","Empty folders · read-only"):T("改名预览","Rename preview");
      modeHint.Text=renaming?T("保留扩展名，编号从 001 开始。","Keep extensions. Numbering starts at 001."):
        T("逐层查找空目录，不移动或删除。","Find empty folders without moving or deleting them.");
      apply.Enabled=!busy&&!setup&&!plan.Empty&&(lease!=null||undoRows!=null);
      apply.Text=undoRows==null?T("保存撤销收据并执行","Save receipt and apply"):
        undoRows.Count==0?T("完成核对","Finish review"):T("确认恢复","Confirm recovery");
      stop.Text=undoRows!=null?(busy?T("停止恢复","Stop recovery"):T("取消恢复","Cancel recovery")):
        !setup&&plan.Empty?T("结束查看","Done viewing"):T("停止并断开","Stop and disconnect");
      apply.Visible=!setup&&renaming;
      preview.Text=renaming?T("生成预览","Preview"):T("扫描空目录","Scan");
      stop.Enabled=busy||lease!=null||undoRows!=null;
      stop.Visible=stop.Enabled;
      panel.ResumeLayout(true);
    }
    void CheckPending(){
      try{
        if(Directory.Exists(state)&&Storage().List().Any(p=>p.EndsWith(".pending")))
          Announce("上次执行曾中断。点「恢复上次变更」核对后恢复，不会自动修改。",
            "The last task was interrupted. Use Restore last changes to review it. Nothing is changed automatically.");
      }catch{
        Announce("暂无法核对恢复记录，请检查本机权限。","Could not check recovery receipts. Check permissions on this PC.");
      }
    }
    void ShowRows(Batch rows,bool undo){
      list.BeginUpdate();list.Items.Clear();
      list.Columns[0].Text=undo?T("当前文件名","Current name"):rows.Empty?T("空文件夹","Empty folder"):T("原文件名","Original name");
      list.Columns[1].Text=undo?T("将恢复为","Restore as"):rows.Empty?T("状态","Status"):T("新文件名","New name");
      foreach(var row in undo?undoRows:rows.Rows){
        var line=new ListViewItem(undo?new[]{row.Target,row.Source}:new[]{row.Source,rows.Empty?T("当前为空 · 只读","Empty · read-only"):row.Target});
        if(list.Items.Count%2==1)line.BackColor=Color.FromArgb(242,247,250);
        line.ToolTipText=line.Text+"   →   "+line.SubItems[1].Text;list.Items.Add(line);
      }
      list.EndUpdate();
    }
    void Release(Lease prior){
      if(prior!=null)Task.Run(()=>prior.Dispose());
    }
    void Disconnect(){
      monitor.Stop();var prior=lease;lease=null;Release(prior);
      code.Clear();plan=null;undoRows=null;undoReview=null;list.Items.Clear();selectedRoot=null;
      ControlsState();if(exit&&!busy)Close();
    }
    async Task CheckConnection(){
      if(lease==null||busy||waiting)return;
      waiting=true;Lease current=lease;
      bool ok=await Task.Run(()=>current.Live());
      waiting=false;
      if(!ok&&current==lease&&!busy){
        Announce("连接已断开。请回到网页重新取码。","Disconnected. Return to the website to get a new code.");
        Disconnect();
      }
    }
    async Task Preview(){
      if(busy||plan!=null)return;
      if(String.IsNullOrWhiteSpace(selectedRoot)){
        Announce("先选一个普通文件夹。","Choose a regular folder first.");return;
      }
      if(code.Text.Trim().Length!=20){
        Announce("复制网页的 20 位连接码，再点预览或扫描。","Copy the 20-character code, then select Preview or Scan.");return;
      }
      busy=true;stopping=false;ControlsState();list.Items.Clear();
      Announce("正在核对授权和目录…","Checking the code and folder…");
      var current=openLease();var empty=mode.SelectedIndex==1;
      var root=selectedRoot;string input=code.Text.Trim(),stem=prefix.Text;
      try{
        Batch batch=await Task.Run(()=>{
          if(stopping)throw new Stop("已停止。","Stopped.");
          current.Claim(input,empty);
          if(stopping)throw new Stop("已停止。","Stopped.");
          var clock=System.Diagnostics.Stopwatch.StartNew();
          var b=Batch.Preview(root,empty,stem,()=>{
            if(stopping)return false;
            if(clock.ElapsedMilliseconds<1200)return true;
            clock.Restart();return current.Live()&&!stopping;
          });
          if(!empty)b.Validate();
          if(stopping||!current.Live())throw new Stop("连接已断开。未作更改。","Disconnected. Nothing was changed.");
          return b;
        });
        if(stopping){Release(current);return;}
        lease=current;code.Clear();plan=batch;monitor.Start();ShowRows(plan,false);
        if(empty)Announce("发现 "+batch.Rows.Count+" 个空文件夹，未作更改。",
          "Found "+batch.Rows.Count+" empty folders. Nothing changed.");
        else Announce("预计改名 "+batch.Rows.Count+" 项，跳过 "+batch.Skipped+" 项。请核对列表。",
          "Preview: "+batch.Rows.Count+" to rename, "+batch.Skipped+" skipped. Review the list.");
      }catch(Exception e){
        Release(current);code.Clear();Explain(e," 请从网页重新取码。"," Get a new code from the website.");
      }finally{busy=false;ControlsState();if(stopping||exit)Disconnect();}
    }
    ReviewDialog RenameReview(Batch batch){
      string zh="只改刚才预览的 "+batch.Rows.Count+" 项：\r\n"+batch.Root+
        "\r\n\r\n不会覆盖文件。你同意在本机保存当前 Windows 用户加密的撤销收据：\r\n"+state;
      string en="Only rename the "+batch.Rows.Count+" items just reviewed:\r\n"+batch.Root+
        "\r\n\r\nNo files will be overwritten. By confirming, you agree to save a recovery receipt encrypted for the current Windows user on this PC:\r\n"+state;
      return new ReviewDialog(T("核对改名范围","Review rename scope"),T(zh,en),
        T("确认执行","Confirm rename"),T("取消","Cancel"));
    }
    async Task Apply(){
      if(busy||plan==null||plan.Empty||lease==null)return;
      var b=plan;var current=lease;
      using(var dialog=RenameReview(b)){
        if(dialog.ShowDialog(this)!=DialogResult.OK)return;
      }
      if(b!=plan||lease!=current||stopping)return;
      busy=true;ControlsState();int count=0;
      Announce("正在处理，随时可以停止。","Working. You can stop at any time.");
      try{
        await Task.Run(()=>b.Apply(Storage(),()=>!stopping&&current.Live()&&!stopping,n=>count=n));
        Announce("已完成 "+count+" 项，恢复收据已保存。","Renamed "+count+" items. The recovery receipt was saved.");
      }catch(Exception e){Explain(e," 已处理 "+count+" 项。"," "+count+" items changed.");}
      finally{busy=false;Disconnect();}
    }
    void ShowRestore(RecoveryReview verified){
      undoReview=verified;undoRows=verified.Rows;stopping=false;plan=verified.Batch;mode.SelectedIndex=0;code.Clear();
      ShowRows(plan,true);ControlsState();
      if(undoRows.Count==0)Announce("这次未发生变更。完成核对只归档收据。","No files changed. Finishing the review only archives the receipt.");
      else Announce("核对列表中的 "+undoRows.Count+" 个文件。只在本机按原路径恢复，不会覆盖。",
        "Review these "+undoRows.Count+" files. Recovery uses the original local paths and never overwrites.");
    }
    void Restore(){
      if(busy||plan!=null)return;
      try{
        if(!Directory.Exists(state)){Announce("没有本机恢复记录。","No local recovery receipts.");return;}
        ShowRestore(Storage().Review());
      }catch(Exception e){Explain(e);Disconnect();}
    }
    async Task ChooseReceipt(){
      if(busy||plan!=null)return;
      if(!Directory.Exists(state)){Announce("没有本机恢复记录。","No local recovery receipts.");return;}
      ReceiptRow[] rows;
      busy=true;stopping=false;ControlsState();
      try{rows=await Task.Run(()=>Storage().Completed());}
      catch(Exception e){Explain(e);return;}
      finally{busy=false;ControlsState();if(stopping||exit)Disconnect();}
      if(stopping||exit)return;
      if(rows.Length==0){Announce("没有可恢复的记录。","No changes to recover.");return;}
      using(var chooser=new ReceiptPicker(rows,chinese)){
        if(chooser.ShowDialog(this)!=DialogResult.OK||chooser.Selection==null)return;
        try{ShowRestore(Storage().Review(chooser.Selection,true));}
        catch(Exception e){Explain(e);Disconnect();}
      }
    }
    async Task ConfirmRestore(){
      if(busy||plan==null||undoRows==null||undoReview==null)return;
      busy=true;stopping=false;ControlsState();var reviewed=undoReview;
      Announce("正在核对原文件…","Checking the original files…");
      try{
        int n=await Task.Run(()=>Storage().Restore(reviewed,()=>!stopping));
        if(n==0)Announce("收据已核销，没有更改文件。","Receipt archived. No files changed.");
        else Announce("已恢复 "+n+" 项。","Recovered "+n+" items.");
      }catch(Exception e){Explain(e);}
      finally{busy=false;Disconnect();}
    }
    [STAThread] static void Main(){
      ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
      bool ownsApp;
      using(var guard=new System.Threading.Mutex(true,@"Local\TaskBridge-FileHelp-Single",out ownsApp)){
        if(!ownsApp)return;
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new Window());
      }
    }
  }
}
