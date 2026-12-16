using System;
using System.Drawing;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace BridgeFiles {
  sealed partial class Window : Form {
    readonly TableLayoutPanel panel=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=5,RowCount=8,Padding=new Padding(18)};
    readonly Label modeTitle=NameLabel("模式");
    readonly Label modeHint=NameLabel("保留扩展名，名称从 001 开始。");
    readonly Label heading=NameLabel("本机整理");
    readonly Label prefixTitle=NameLabel("命名前缀");
    readonly Label codeTitle=NameLabel("连接码");
    readonly TextBox code=new TextBox{MaxLength=20,UseSystemPasswordChar=true};
    readonly TextBox prefix=new TextBox{Text="资料",MaxLength=80};
    readonly ComboBox mode=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList};
    readonly ListView list=new ListView{View=View.Details,FullRowSelect=true,GridLines=false,HideSelection=false,Dock=DockStyle.Fill};
    readonly Label status=new Label{TextAlign=ContentAlignment.MiddleLeft};
    readonly Label selected=new Label{AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft};
    readonly Button browse=new Button{Text="选择文件夹"};
    readonly Button preview=new Button{Text="生成预览"};
    readonly Button apply=new Button{Text="保存撤销收据并执行"};
    readonly Button recover=new Button{Text="恢复上次变更"};
    readonly Button stop=new Button{Text="停止并断开"};
    readonly Timer monitor=new Timer{Interval=3000};
#if TESTS
    readonly string state=Path.Combine(Environment.GetEnvironmentVariable("RB_VISUAL_ONLY"),"unused");
#else
    readonly string state=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TaskBridge-Receipts");
#endif
    volatile bool stopping=false;
    bool busy,waiting,exit;
    Batch plan;
    List<Item> undoRows;
    Lease lease;
    string selectedRoot;
    Journal Storage(){return new Journal(state);}
    static string Explain(Exception error){
      return error is Stop?error.Message:"无法安全完成。请检查权限和恢复收据，未确认的项目请勿覆盖。";
    }
    static void Place(TableLayoutPanel panel, Control control,int x,int y,int span){
      control.Dock=DockStyle.Fill;
      control.Margin=new Padding(4);
      panel.Controls.Add(control,x,y);
      if(span>1)panel.SetColumnSpan(control,span);
    }
    static Label NameLabel(string title){return new Label{Text=title,TextAlign=ContentAlignment.MiddleLeft};}
    public Window(){
      Text="TaskBridge · 本机文件整理";
      Font=new Font("Microsoft YaHei UI",10);
      MinimumSize=new Size(760,530);Size=new Size(925,655);
      StartPosition=FormStartPosition.CenterScreen;
      AutoScaleMode=AutoScaleMode.Dpi;
      BackColor=Color.FromArgb(246,248,249);
      ForeColor=Color.FromArgb(22,52,76);
      panel.Font=Font;panel.BackColor=BackColor;panel.ForeColor=ForeColor;
      foreach(var percent in new[]{14,28,16,21,21})panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,percent));
      foreach(var height in new[]{45,40,41,45,-1,52,56,42})
        panel.RowStyles.Add(height>0?new RowStyle(SizeType.Absolute,height):new RowStyle(SizeType.Percent,100));
      Controls.Add(panel);
      heading.Font=new Font(Font.FontFamily,16,FontStyle.Bold);
      Place(panel,heading,0,0,2);Place(panel,NameLabel("目录与文件名只在这台电脑上处理。"),2,0,3);
      mode.Items.AddRange(new object[]{"批量改文件名","扫描空目录（只读）"});mode.SelectedIndex=0;
      Place(panel,modeTitle,0,1,1);Place(panel,mode,1,1,1);Place(panel,codeTitle,2,1,1);Place(panel,code,3,1,2);
      Place(panel,prefixTitle,0,2,1);Place(panel,prefix,1,2,1);
      Place(panel,modeHint,2,2,3);
      selected.Text="尚未选择文件夹";Place(panel,selected,0,3,3);Place(panel,browse,3,3,1);Place(panel,preview,4,3,1);
      list.Columns.Add("原位置",355);list.Columns.Add("预览结果",420);list.ShowItemToolTips=true;
      list.SizeChanged+=(o,e)=>{int width=Math.Max(240,(list.ClientSize.Width-24)/2);list.Columns[0].Width=width;list.Columns[1].Width=width;};
      Place(panel,list,0,4,5);
      Place(panel,status,0,5,5);
      Place(panel,recover,0,6,2);Place(panel,stop,2,6,1);Place(panel,apply,3,6,2);
      Place(panel,NameLabel("改名前保存加密收据。断联停止新变更；已改的项目可手动恢复。扫描空目录不写入。"),0,7,5);
      apply.BackColor=Color.FromArgb(22,76,108);apply.ForeColor=Color.White;apply.FlatStyle=FlatStyle.Flat;
      mode.SelectedIndexChanged+=(o,e)=>{
        prefix.Enabled=mode.SelectedIndex==0;
        ControlsState();
        modeHint.Text=prefix.Enabled?"保留扩展名，名称从 001 开始。":"逐层查找当前为空的目录，只查看，不移动或删除。";
      };
      browse.Click+=(o,e)=>{
        using(var picker=new FolderBrowserDialog{ShowNewFolderButton=false,Description="选择要整理的普通文件夹"}){
          if(picker.ShowDialog(this)==DialogResult.OK){
            selectedRoot=picker.SelectedPath;selected.Text=selectedRoot;list.Items.Clear();
          }
        }
      };
      preview.Click+=async(o,e)=>await Preview();
      apply.Click+=async(o,e)=>{if(undoRows!=null)await ConfirmRestore();else await Apply();};
      recover.Click+=(o,e)=>Restore();
      stop.Click+=(o,e)=>{stopping=true;status.Text="已停止；不再开始新的操作。";if(!busy)Disconnect();};
      FormClosing+=(o,e)=>{
        stopping=true;exit=true;
        if(busy){e.Cancel=true;status.Text="正在停止…";return;}
        monitor.Stop();if(lease!=null)lease.Dispose();
      };
      monitor.Tick+=async(o,e)=>{
        if(lease==null||busy||waiting)return;
        waiting=true;Lease current=lease;
        bool ok=await Task.Run(()=>current.Live());
        waiting=false;
        if(!ok&&current==lease&&!busy){status.Text="连接已断开。请回到网页重新发起。";Disconnect();}
      };
      Shown+=(o,e)=>{CheckPending();};
      status.Text="在网页确认范围，复制连接码并选择模式。";
      ControlsState();
    }
    void ControlsState(){
      mode.Enabled=code.Enabled=browse.Enabled=preview.Enabled=recover.Enabled=!busy&&plan==null;
      prefix.Enabled=mode.Enabled&&mode.SelectedIndex==0;
      bool setup=plan==null;
      panel.SuspendLayout();
      mode.Visible=modeTitle.Visible=modeHint.Visible=setup;
      prefix.Visible=prefixTitle.Visible=setup&&mode.SelectedIndex==0;
      browse.Visible=preview.Visible=recover.Visible=setup;
      panel.SetColumnSpan(selected,setup?3:5);
      panel.RowStyles[1].Height=setup?40:0;panel.RowStyles[2].Height=setup?41:0;
      code.Visible=codeTitle.Visible=plan==null;
      heading.Text=undoRows!=null?"恢复改名":plan==null?"本机整理":plan.Empty?"扫描结果 · 只读":"改名预览";
      apply.Enabled=!busy&&plan!=null&&!plan.Empty&&(lease!=null||undoRows!=null);
      apply.Text=undoRows==null?"保存撤销收据并执行":undoRows.Count==0?"完成核对":"确认恢复";
      stop.Text=undoRows!=null?"取消恢复":plan!=null&&plan.Empty?"结束查看":"停止并断开";
      apply.Visible=!setup&&mode.SelectedIndex==0;
      preview.Text=mode.SelectedIndex==0?"生成预览":"扫描空目录";
      stop.Enabled=busy||lease!=null||undoRows!=null;
      stop.Visible=stop.Enabled;
      panel.ResumeLayout(true);
    }
    void CheckPending(){
      try{
        if(Directory.Exists(state)&&Storage().List().Any(p=>p.EndsWith(".pending")))
          status.Text="上次执行曾经中断。点“恢复上次变更”核对后恢复，不会自动修改。";
      }catch{status.Text="暂时无法核对恢复记录，请先检查本机权限。";}
    }
    void ShowRows(Batch rows,bool undo){
      list.BeginUpdate();list.Items.Clear();
      list.Columns[0].Text=undo?"当前文件名":rows.Empty?"空文件夹":"原文件名";
      list.Columns[1].Text=undo?"将恢复为":rows.Empty?"状态":"新文件名";
      foreach(var row in undo?undoRows:rows.Rows){
        var line=new ListViewItem(undo?new[]{row.Target,row.Source}:new[]{row.Source,row.Target});
        if(list.Items.Count%2==1)line.BackColor=Color.FromArgb(242,247,250);
        line.ToolTipText=line.Text+"   →   "+line.SubItems[1].Text;
        list.Items.Add(line);
      }
      list.EndUpdate();
    }
    void Disconnect(){
      monitor.Stop();var prior=lease;lease=null;
      if(prior!=null)Task.Run(()=>prior.Dispose());
      code.Clear();plan=null;undoRows=null;list.Items.Clear();selectedRoot=null;selected.Text="尚未选择文件夹";
      ControlsState();
      if(exit&&!busy)Close();
    }
    async Task Preview(){
      if(busy||plan!=null)return;
      if(String.IsNullOrWhiteSpace(selectedRoot)){status.Text="先选一个普通文件夹。";return;}
      if(code.Text.Trim().Length!=20){status.Text="从网页复制 20 位连接码，再生成预览。";return;}
      busy=true;stopping=false;ControlsState();list.Items.Clear();status.Text="正在核对授权和目录…";
      var current=new Lease();var empty=mode.SelectedIndex==1;
      var root=selectedRoot;string input=code.Text.Trim(),stem=prefix.Text;
      try{
        Batch batch=await Task.Run(()=>{
          if(stopping)throw new Stop("已停止。");
          current.Claim(input,empty);
          if(stopping)throw new Stop("已停止。");
          var clock=System.Diagnostics.Stopwatch.StartNew();
          var b=Batch.Preview(root,empty,stem,()=>{
            if(stopping)return false;
            if(clock.ElapsedMilliseconds<1200)return true;
            clock.Restart();return current.Live()&&!stopping;
          });
          if(!empty)b.Validate();
          if(stopping||!current.Live())throw new Stop("连接已断开。未作更改。");
          return b;
        });
        if(stopping){current.Dispose();return;}
        lease=current;code.Clear();plan=batch;monitor.Start();
        ShowRows(plan,false);
        status.Text=empty?"只读扫描完成。发现 "+batch.Rows.Count+" 个空目录，未作任何更改。":"预计处理 "+batch.Rows.Count+" 项。跳过 "+batch.Skipped+" 个不适用的项目。请核对上方列表。";
      }catch(Exception e){current.Dispose();code.Clear();status.Text=Explain(e)+" 请从网页重新获取连接码。";}
      finally{busy=false;ControlsState();if(stopping||exit)Disconnect();}
    }
    async Task Apply(){
      if(busy||plan==null||plan.Empty||lease==null)return;
      var b=plan;var current=lease;
      var note="只处理刚才预览的 "+b.Rows.Count+" 项。\r\n"+b.Root+"\r\n\r\n"+
       "不会覆盖同名文件。\r\n"+
       "同意在此电脑保存当前用户加密的撤销收据：\r\n"+state+"\r\n\r\n确认执行？";
      if(MessageBox.Show(this,note,"确认范围",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
      if(b!=plan||lease!=current||stopping)return;
      busy=true;ControlsState();status.Text="正在处理，随时可以停止。";int count=0;
      try{
        await Task.Run(()=>b.Apply(Storage(),()=>!stopping&&current.Live()&&!stopping,n=>count=n));
        status.Text="已完成 "+count+" 项，恢复收据已保存。";
      }catch(Exception e){status.Text=Explain(e)+" 已处理 "+count+" 项。";}
      finally{busy=false;Disconnect();}
    }
    void Restore(){
      if(busy||plan!=null)return;
      try{
        if(!Directory.Exists(state)){status.Text="没有本机恢复记录。";return;}
        var j=Storage();string[] files=j.List();
        if(files.Length==0){status.Text="没有可恢复的记录。";return;}
        var batch=j.Load(files[0]);undoRows=batch.Restorable();
        stopping=false;plan=batch;mode.SelectedIndex=0;code.Clear();selected.Text=batch.Root;
        ShowRows(batch,true);ControlsState();
        status.Text=undoRows.Count==0?"这次没有实际变更。完成核对只归档收据。":
          "核对列表中的 "+undoRows.Count+" 个文件。只在本机按原路径恢复，不会覆盖。";
      }catch(Exception e){status.Text=Explain(e);Disconnect();}
    }
    async Task ConfirmRestore(){
      if(busy||plan==null||undoRows==null)return;
      busy=true;stopping=false;ControlsState();var rows=undoRows;var batch=plan;
      status.Text="正在核对原文件…";
      try{
        int n=await Task.Run(()=>batch.Undo(Storage(),rows,()=>!stopping));
        status.Text=n==0?"收据已核销，没有更改文件。":"已恢复 "+n+" 项。";
      }catch(Exception e){status.Text=Explain(e);}
      finally{busy=false;Disconnect();}
    }
    [STAThread] static void Main(){
      ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
      using(var guard=new System.Threading.Mutex(true,@"Local\TaskBridge-FileHelp-Single",out dummy)){
        if(!dummy)return;
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new Window());
      }
    }
    static bool dummy;
  }
}
