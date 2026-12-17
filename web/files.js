'use strict';
function buildFiles({$,lang,valid,session,report,send}){
  const messages={
    zh:{
      title:'整理电脑里的文件',rename:'批量改文件名',empty:'查找空文件夹',
      content:'按内容重命名',names:'整理无规则文件名',translate:'文件名翻译',
      renameHint:'给当前目录的文件加统一前缀和序号，保留扩展名。',
      emptyHint:'逐层查找空文件夹，只列出结果，不自动删除。',
      contentHint:'根据你选择的内容片段建议新名称。',namesHint:'把杂乱的名称整理成统一格式。',
      translateHint:'翻译文件名，保留扩展名。',
      renameScope:'只改所选文件夹第一层的普通文件，不改子目录。出现重名就停止，不覆盖。',
      emptyScope:'只读扫描子目录，列出当前为空的文件夹。跳过链接、隐藏和系统目录，不移动或删除。',
      contentScope:'预留：先在本机选定片段，逐项预览，确认后再生成命名建议。',
      namesScope:'预留：只根据你确认的名称生成建议，采用前逐项预览。',
      translateScope:'预留：只翻译你确认的名称，不传路径和文件内容。',
      boundary:'目录在 Windows 本机选择。网页不接收文件、路径和文件名。',
      review:'查看处理范围',back:'换一种方式',confirm:'电脑已准备好，取码',again:'获取新连接码',
      readonly:'只读',emptyDone:'本机工具已连接。扫描结果只在电脑上显示，不修改文件。',waiting:'待接入',
      off:'文件命名模型未接入。不会读取文件或执行更名。',noApp:'本机工具尚未在此站发布。',
      prepTitle:'先在电脑上准备好',
      renamePrep:'打开已下载的工具，选「批量改文件名」，点「选择文件夹」，设置前缀。保持工具打开。',
      emptyPrep:'打开已下载的工具，选「扫描空目录（只读）」，点「选择文件夹」。保持工具打开。',
      ready:'本次免费。准备好再取码，90 秒从签发时开始计时。',
      renameInstructions:'把码粘贴进「连接码」，马上点「生成预览」。只粘贴不会完成连接。',
      emptyInstructions:'把码粘贴进「连接码」，马上点「扫描空目录」。只粘贴不会完成连接。',
      done:'本机工具已连接。请在电脑上核对预览，确认后再执行。',
      expired:'连接码已过期。工具和文件夹都不用重来，取新码替换旧码即可。',
      checking:'连接码时间已到，正在核对是否已连上电脑。',
      ended:'本机工具已断开。可直接重新取码，不用重新下载。',
      code:'一次性连接码',copy:'复制连接码',download:'下载 Windows x64 工具',details:'核对文件与保留内容',
      timeLeft:'剩余 {seconds} 秒 · 保持此页在线',
      save:'便携工具支持中英文。SHA-256 只核对下载与本站版本是否一致，不是代码签名。请遵循 Windows 安全提示。下载的工具和你确认保存的加密改名收据留在本机。断联会停止新操作，可在本机恢复已改的名称。',
      steps:['选模式','准备电脑','本机处理']
    },
    en:{
      title:'Organize files on a PC',rename:'Bulk rename',empty:'Find empty folders',
      content:'Name by content',names:'Standardize names',translate:'Translate names',
      renameHint:'Add a shared prefix and sequence number, keeping file extensions.',
      emptyHint:'List empty folders, including nested ones. Nothing is deleted.',
      contentHint:'Suggest names from excerpts you select.',namesHint:'Make inconsistent names follow one pattern.',
      translateHint:'Translate only the file name. Keep its extension.',
      renameScope:'Only regular files in the selected folder, not subfolders. Stop on a conflict, never overwrite.',
      emptyScope:'Read-only: scan subfolders for empty folders. Skip links and hidden or system folders. Nothing is moved or deleted.',
      contentScope:'Planned: select a local excerpt and review it before generating a suggestion.',
      namesScope:'Planned: review each proposed name before accepting it.',
      translateScope:'Planned: translate only approved names without paths or file contents.',
      boundary:'Choose the folder on your Windows PC. The site receives no files, names or paths.',
      review:'Review scope',back:'Change mode',confirm:'PC ready? Get code',again:'Get a new code',
      readonly:'Read only',emptyDone:'PC tool connected. Results stay on the PC. Files will not change.',waiting:'Planned',
      off:'No file naming model is connected. Files are not read or renamed.',noApp:'The PC tool is not available from this site yet.',
      prepTitle:'Get the PC ready first',
      renamePrep:'Open the Windows app. Choose Bulk rename (批量改文件名), use Choose folder (选择文件夹), and set a prefix. Leave the app open.',
      emptyPrep:'Open the Windows app. Choose Scan empty folders (read-only) / 扫描空目录（只读）, then Choose folder (选择文件夹). Leave the app open.',
      ready:'Free. Get the code when the PC is ready. It expires 90 seconds after issuance.',
      renameInstructions:'Paste it into Pairing code (连接码), then immediately select Preview (生成预览). Pasting alone does not connect.',
      emptyInstructions:'Paste it into Pairing code (连接码), then immediately select Scan (扫描空目录). Pasting alone does not connect.',
      done:'PC tool connected. Review the preview on the PC before confirming a rename.',
      expired:'Code expired. Keep the app and folder open. Get a new code and replace the old one.',
      checking:'Time is up. Checking whether the PC connected.',
      ended:'The PC tool disconnected. You can get a new code without another download.',
      code:'One-time pairing code',copy:'Copy code',download:'Download Windows x64 app',details:'Verify the file and what stays',
      timeLeft:'{seconds}s left · Keep this page online',
      save:'Portable app with Chinese and English. SHA-256 checks the download matches this site’s release. It is not a code signature. Follow Windows security prompts. The download and encrypted receipts you save stay on your PC. Disconnecting stops new operations; recover changes locally.',
      steps:['Mode','Prepare PC','On PC']
    }
  };
  const modes=['rename','empty','content','names','translate'];
  const say=name=>messages[lang()][name];
  const text=(id,value)=>{if($(id).textContent!==value)$(id).textContent=value;};
  let mode='rename',review=false,phase='ready',cfg=null,busy=false,active=false,online=false;
  let acceptedAt=0,deadline=0,downloading=false;
  const locked=()=>phase==='instructions'||phase==='done';
  const remaining=()=>Math.max(0,Math.ceil((deadline-performance.now())/1000));
  function clear(){
    $('pairNumber').value='';mode='rename';review=false;phase='ready';acceptedAt=deadline=0;active=false;
  }
  function sync(reply,sentAt){
    // An older heartbeat can be delivered after the new code. Ignore it.
    if(!locked()||!active||sentAt<acceptedAt)return;
    acceptedAt=sentAt;
    if(reply.paired){phase='done';$('pairNumber').value='';}
    else if(!reply.pending){
      const focused=document.activeElement;
      phase=phase==='done'?'ended':'expired';
      $('pairNumber').value='';
      if(focused===$('pairNumber')||focused===$('pairCopy')){
        queueMicrotask(()=>{if(active&&review&&!locked()&&!$('fileLink').disabled)$('fileLink').focus();});
      }
    }
  }
  function render(info,show,working,network){
    cfg=info;active=show;busy=working;online=network;
    $('files').hidden=!show;
    if(!show){
      [...$('steps').children].forEach(el=>{
        const newText=lang()==='zh'?['说需求','确认范围','收取结果']:['Request','Review','Result'];
        const label=newText[['first','second','third'].indexOf(el.dataset.i)];
        if(el.textContent!==label)el.textContent=label;
      });
      return;
    }
    const section=locked()?2:review?1:0,smart=!['rename','empty'].includes(mode);
    [...$('steps').children].forEach((el,n)=>{
      if(el.textContent!==say('steps')[n])el.textContent=say('steps')[n];
      el.setAttribute('aria-current',section===n?'step':'false');
    });
    document.querySelectorAll('[data-file]').forEach(el=>{
      const value=say(el.dataset.file);
      if(el.textContent!==value)el.textContent=value;
    });
    $('fileChoices').setAttribute('aria-label',say('title'));
    for(const b of $('fileChoices').children){
      b.setAttribute('aria-pressed',String(b.dataset.mode===mode));
      b.disabled=busy||locked();
      b.firstChild.textContent=say(b.dataset.mode);
      if(b.children.length>1)b.lastChild.textContent=say(b.dataset.mode==='empty'?'readonly':'waiting');
    }
    $('fileChoices').hidden=review;$('fileHint').hidden=review;$('fileReview').hidden=review;
    text('fileHint',say(mode+'Hint'));
    text('fileTitle',say(mode));text('fileScope',say(mode+'Scope'));
    const seconds=remaining(), needsCode=phase==='instructions';
    const note=needsCode?(seconds?mode+'Instructions':'checking'):mode==='empty'&&phase==='done'?'emptyDone':phase;
    text('fileStatus',smart?say('off'):!info.tool?say('noApp'):say(note));
    text('filePrep',say(mode==='empty'?'emptyPrep':'renamePrep'));
    text('fileLink',say(phase==='expired'||phase==='ended'?'again':'confirm'));
    $('fileReviewBox').hidden=!review;$('fileBack').hidden=locked();
    $('fileLink').hidden=locked()||smart||!info.tool;$('fileLink').disabled=smart||!info.tool||busy||!online;
    $('fileBack').disabled=$('fileReview').disabled=busy;
    $('getApp').hidden=!review||smart||!info.tool||phase!=='ready';
    $('linkArea').hidden=!needsCode||!seconds;
    $('pairCopy').disabled=!online||!needsCode||!seconds;
    if(needsCode&&!seconds)$('pairNumber').value='';
    text('pairTimer',say('timeLeft').replace('{seconds}',String(seconds)));
    $('fileDownload').disabled=!online||busy||downloading;
    text('sha','SHA-256: '+(info.tool||''));
  }
  function repaint(){render(cfg,active,busy,online);}
  for(const id of modes){
    const b=document.createElement('button');
    b.type='button';b.dataset.mode=id;b.append(document.createElement('span'));
    if(id!=='rename')b.append(document.createElement('small'));
    b.onclick=()=>{if(locked())return;phase='ready';mode=id;repaint();};
    $('fileChoices').append(b);
  }
  $('fileReview').onclick=()=>{review=true;repaint();$('fileTitle').focus();};
  $('fileBack').onclick=()=>{review=false;phase='ready';repaint();};
  $('fileLink').onclick=()=>{
    if(!active||locked()||!review||!cfg.tool||!['rename','empty'].includes(mode))return;
    const requestedAt=performance.now();
    send('link',{mode,confirm:true},reply=>{
      if(!/^[A-F0-9]{20}$/.test(reply.code)||reply.seconds!==90){report('','failed');return;}
      acceptedAt=performance.now();
      // The server remains authoritative; do not show a late response as fresh.
      deadline=requestedAt+1000*reply.seconds;
      phase='instructions';$('pairNumber').value=reply.code;repaint();
      if(remaining()){$('pairNumber').focus();$('pairNumber').select();}
    });
  };
  $('pairCopy').onclick=async()=>{
    const original=session();
    if(!valid()||!online||phase!=='instructions'||!remaining())return;
    try{await navigator.clipboard.writeText($('pairNumber').value);if(original===session())report('copied');}
    catch{if(original===session()){$('pairNumber').select();report('manual');}}
  };
  $('fileDownload').onclick=async()=>{
    if(!active||!cfg.tool||!valid()||downloading||!online)return;
    const bearer=session(), expected=cfg.tool;
    downloading=true;repaint();
    try{
      const response=await fetch('/api/tool',{method:'POST',body:'{}',mode:'same-origin',
        credentials:'omit',referrerPolicy:'strict-origin',redirect:'error',cache:'no-store',
        signal:AbortSignal.timeout(10000),
        headers:{Authorization:'Bearer '+bearer,'Content-Type':'application/json'}});
      if(!response.ok)throw Error();
      const bytes=await response.arrayBuffer();
      const hash=Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',bytes)),n=>n.toString(16).padStart(2,'0')).join('');
      if(hash!==expected)throw Error();
      if(session()!==bearer||!valid()||!active)return;
      const url=URL.createObjectURL(new Blob([bytes],{type:'application/octet-stream'}));
      const a=document.createElement('a');a.href=url;a.download='TaskBridge-Local.exe';a.click();
      setTimeout(()=>URL.revokeObjectURL(url),1000);
    }catch{if(bearer===session())report('','failed');}
    finally{downloading=false;if(bearer===session())repaint();}
  };
  return {clear,render,sync,locked};
}
