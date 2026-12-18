'use strict';
const $=id=>document.getElementById(id);
// The unchanged Desk MAX_SESSION is authoritative. check_draft.py verifies this UI label against it.
const TASK_MINUTES=20;
const draftControls=document.createElement('div');
draftControls.className='row draft-controls';
const draftSafety=document.createElement('p');
draftSafety.id='draftSafety';draftSafety.className='small';
const copySource=document.createElement('button');
copySource.type='button';copySource.id='copySource';copySource.className='link';
draftControls.append(draftSafety,copySource);
$('source').after(draftControls);
$('source').setAttribute('aria-describedby','draftSafety');
const previewBoundary=document.createElement('p');
previewBoundary.id='previewBoundary';
const reviewDetails=document.createElement('div');
reviewDetails.className='small';
const reviewHint=$('hint');
reviewHint.replaceWith(reviewDetails);
reviewDetails.append(reviewHint,previewBoundary);
$('preview').setAttribute('aria-describedby','previewBoundary');
const copy={
 zh:{
  draftSafety:'原文不会自动保存。断连约 {seconds} 秒或任务满 {minutes} 分钟后会清空。',
  copySource:'复制原文',sourceCopied:'已复制原文。',sourceSelected:'已选中原文，请手动复制。',
  taskExpired:'本次任务已结束，原文已清空。',taskDisconnected:'连接已超时，本页原文已清空。',startNew:'开始新任务',loginEnded:'已退出登录，任务内容已清空。',
  ownerLogin:'用通行密钥登录',ownerRegister:'添加通行密钥',ownerLogout:'退出',ownerContinue:'继续',ownerFallback:'使用原访问码',ownerBack:'改用通行密钥',ownerIntro:'用这台设备的指纹、人脸或锁屏方式验证。',
  ownerUnsupported:'当前浏览器不支持通行密钥。请在支持的浏览器打开本页。',owner_grant:'这条登记链接已失效，请从管理员端重新签发。',owner_cap:'已达到通行密钥上限。',
  passkey_missing:'尚未登记通行密钥。',passkey_rejected:'这次通行密钥验证未通过，或验证已过期。',passkey_cancel:'未完成设备验证，可以重试。',owner_required:'请先用通行密钥登录。',passkey_registered:'这个通行密钥已经登记。',
  title:'任务助手',welcome:'今天要整理什么？',intro:'处理文字或整理电脑里的文件，确认范围后再开始。',textTab:'文字处理',fileTab:'文件整理',code:'访问码',start:'开始',retry:'重试连接',loading:'连接中…',
  local:'AI 尚未配置。可先按行整理清单或段落。',network:'AI 服务：{host}。',privacy:'不接管你的设备。结束后本站清除会话。',
  end:'结束',reset:'撤回并清空',connected:'已连接',sync:'连接中断，正在重试',first:'说需求',second:'确认范围',third:'收取结果',
  offTitle:'想整理成什么样？',aiTitle:'说说你想要的结果',ask:'先和 AI 讨论需求（可选）',askPlaceholder:'例如：会议纪要要给没参会的同事看，应该保留什么？',
  talk:'发送给 AI',sentTo:'仅将本栏对话发送给 {host}，不含下方原文。',use:'把这条建议填入要求',
  goal:'处理要求（可选）',source:'待处理的文字',input:'在这里粘贴文字。请先去掉密码和隐私信息。',
  checklist:'生成清单',paragraphs:'整理段落',summary:'AI 摘要',rewrite:'AI 改写',review:'预览范围',reviewTitle:'确认这次处理的内容',
  checklistHint:'每个非空行变成一项，保留原来的顺序。',paragraphsHint:'去掉行首尾多余空格，段落间留一行。',
  summaryHint:'按你的要求提取重点，保留关键数字。',rewriteHint:'按你的要求重写，不改动原意。',
  previewLocal:'预览会将原文发给本站，不会发给 AI。',previewAI:'预览只把原文和要求发给本站；确认处理后才会发给 {host}。',
  scope:'{task} · 原文 {length} 字 · 本次免费',localScope:'本站按规则处理，不发给 AI。',remoteScope:'确认后将以下原文和要求发送给 {host}，不附带其他对话。',
  back:'返回修改',confirm:'确认处理',working:'正在处理…',workingNote:'可以随时撤回。已发给服务方的内容无法撤回。',
  ready:'整理好了',saveHint:'请核对内容后保存。结束或断联超时后不会保留。',
  copy:'复制文字',download:'保存 TXT',next:'再处理一份',copied:'已复制。',manual:'已选中文字，请手动复制。',noData:'请先写点内容。',
  resetDone:'本次任务和对话已清除。',ended:'会话已结束，本站内容已清除。',lost:'本页已清空。服务端会在失联超时后清除会话。',
  failed:'连接失败，请重试。',busy:'暂时忙，请稍后再试。',access:'访问码不正确。',rate:'请求过于频繁，请稍后重试。',
  gate_unavailable:'暂时无法确认处理权限，未开始处理。',gate_denied:'本次处理未获放行，没有扣款。',
  ai_off:'此站未配置 AI。',ai_unavailable:'AI 暂时不可用。请稍后再试。',ai_incomplete:'回复被截断，未交付不完整结果。请缩短文字再试。',
  changed:'预览已失效，请重新确认。',chat_limit:'本次讨论已达上限，可以确认处理或开始新任务。',
  invalid:'请检查内容长度和特殊字符。',confirmError:'请先预览并确认。',rolledBack:'操作未确认，未自动重试。请核对后再试。'
 },
 en:{
  draftSafety:'Not saved automatically. The original is cleared after about {seconds} seconds offline or {minutes} minutes in one task.',
  copySource:'Copy original',sourceCopied:'Original copied.',sourceSelected:'Original selected. Copy it manually.',
  taskExpired:'This task has ended and the original was cleared.',taskDisconnected:'The connection timed out. The original was cleared from this page.',startNew:'Start a new task',loginEnded:'Signed out and cleared the task.',
  ownerLogin:'Sign in with a passkey',ownerRegister:'Add a passkey',ownerLogout:'Sign out',ownerContinue:'Continue',ownerFallback:'Use the previous access code',ownerBack:'Use a passkey instead',ownerIntro:'Use your device’s fingerprint, face, or screen lock.',
  ownerUnsupported:'This browser does not support passkeys. Open this page in a supported browser.',owner_grant:'This enrollment link has expired. Get a new one from the administrator.',owner_cap:'Passkey limit reached.',
  passkey_missing:'No passkey has been registered yet.',passkey_rejected:'Passkey verification failed or expired.',passkey_cancel:'Device verification was not completed. You can try again.',owner_required:'Sign in with a passkey first.',passkey_registered:'This passkey is already registered.',
  title:'Task assistant',welcome:'What can I help you organize?',intro:'Work on text or tidy files on your PC. Review the scope before starting.',textTab:'Text',fileTab:'Files',code:'Access code',start:'Get started',retry:'Try again',loading:'Connecting…',
  local:'AI is not configured. You can still make a checklist or tidy paragraphs.',network:'AI provider: {host}.',privacy:'No device control. This site clears session data when you finish.',
  end:'End',reset:'Clear task and chat',connected:'Connected',sync:'Reconnecting…',first:'Request',second:'Review',third:'Result',
  offTitle:'Choose a format',aiTitle:'What result would you like?',ask:'Discuss your goal with AI (optional)',askPlaceholder:'For example: What should meeting notes include for people who missed the meeting?',
  talk:'Send to AI',sentTo:'Only this discussion goes to {host}, not the source text below.',use:'Use this suggestion as the instruction',
  goal:'Instructions (optional)',source:'Source text',input:'Paste your text here. Remove passwords and private details first.',
  checklist:'Checklist',paragraphs:'Paragraphs',summary:'AI summary',rewrite:'AI rewrite',review:'Review task',reviewTitle:'Check the scope',
  checklistHint:'Keep the order. Make each nonempty line a checklist item.',paragraphsHint:'Trim spaces and separate paragraphs with a blank line.',
  summaryHint:'Keep key points and important figures.',rewriteHint:'Revise the text while preserving its meaning.',
  previewLocal:'Review sends the original to this site, not to AI.',previewAI:'Review sends the original and instructions only to this site. Confirming sends them to {host}.',
  scope:'{task} · {length} source characters · Free',localScope:'The site applies formatting rules. No AI receives your text.',remoteScope:'Only the text and instructions below will go to {host} after confirmation. No chat history.',
  back:'Edit',confirm:'Confirm and process',working:'Processing…',workingNote:'You can cancel. Anything already sent to a provider cannot be recalled.',
  ready:'Your result',saveHint:'Check the result and save a copy before the session ends or times out.',
  copy:'Copy text',download:'Save TXT',next:'Start a new task',copied:'Copied.',manual:'Text selected. Copy it manually.',noData:'Add some text first.',
  resetDone:'Cleared this task and discussion.',ended:'Session ended. This site has cleared the content.',lost:'This page has been cleared. The server will clear the session after its connection expires.',
  failed:'Connection failed. Please try again.',busy:'Busy right now. Try again soon.',access:'Incorrect access code.',rate:'Too many requests. Try again shortly.',
  gate_unavailable:'Could not check access. Processing did not start.',gate_denied:'Processing was not approved. No charge was made.',
  ai_off:'No AI provider is configured.',ai_unavailable:'AI unavailable. Try again later.',ai_incomplete:'The reply was incomplete. Try a shorter text.',
  changed:'The preview has expired. Review the task again.',chat_limit:'Discussion limit reached. Confirm the task or start over.',
  invalid:'Check the length of your text and remove control characters.',confirmError:'Preview and confirm first.',rolledBack:'Not confirmed. Check before retrying. No automatic retry.'
 }
};
let lang=navigator.language.toLowerCase().startsWith('zh')?'zh':'en';
let info=null,token='',nonce=0,mode='checklist',stage='compose',plan=null,last='',note='',problem='';
let busy=false,online=true,loading=true,timer=null,until=0,pinging=false,pending=null,fallback=false;
let finishedTask=false,recheckLogin=false,checkingLogin=false;
const t=(name,args={})=>(copy[lang][name]||copy[lang].failed).replace(/\{(\w+)\}/g,(_,k)=>String(args[k]??''));
const ai=()=>mode==='summary'||mode==='rewrite';
function set(id,text){if($(id).textContent!==text)$(id).textContent=text;}
function say(infoKey='',error=''){
  note=infoKey;problem=error;
  for(const [id,key] of [['notice',note],['error',problem]]){
    $(id).hidden=!key;set(id,key?t(key):'');
  }
}
const files=buildFiles({$,lang:()=>lang,valid:()=>valid(),session:()=>token,report:say,send:run,select:stage=>select(stage)});
function state(){
  $('entry').hidden=!!token;$('room').hidden=!token;$('end').hidden=!token;
  $('accessWrap').hidden=!info?.invite||!!info.owner&&!fallback;
  $('ownerFallback').hidden=!info?.owner||!info.invite||info.signedIn||ownerAuth.grant;
  $('ownerFallback').disabled=busy;
  set('ownerFallback',t(fallback?'ownerBack':'ownerFallback'));
  $('signOut').hidden=!info?.signedIn;
  $('signOut').disabled=busy;
  const entry=info?.owner&&!fallback?(ownerAuth.grant?'ownerRegister':info.signedIn?(finishedTask?'startNew':'ownerContinue'):'ownerLogin'):'start';
  $('start').disabled=loading||busy;
  set('start',t(loading||busy?'loading':info?entry:'retry'));
  set('intro',t(info?.owner?'ownerIntro':'intro'));
  $('mode').hidden=!info;
  set('mode',info?.provider?t('network',{host:info.provider}):t('local'));
  if(!token)return;
  $('category').hidden=!!info?.owner&&info.signedIn||!['files','compose'].includes(stage);
  $('textTab').setAttribute('aria-pressed',String(stage!=='files'));
  $('fileTab').setAttribute('aria-pressed',String(stage==='files'));
  $('textTab').disabled=busy||files.locked();$('fileTab').disabled=busy;
  files.render(info,stage==='files',busy,online);
  $('live').dataset.wait=String(!online);
  set('live',t(online?'connected':'sync'));
  set('taskTitle',t(info.provider?'aiTitle':'offTitle'));
  $('discussion').hidden=!info.provider;
  $('aiOff').hidden=!!info.provider;
  set('aiOff',t('local'));
  set('recipient',t('sentTo',{host:info.provider}));
  $('use').hidden=!last;
  for(const child of $('choices').children){
    child.setAttribute('aria-pressed',String(mode===child.dataset.mode));
    child.disabled=busy;
    if(child.textContent!==t(child.dataset.mode))child.textContent=t(child.dataset.mode);
  }
  $('goalBox').hidden=!ai();
  set('hint',t(mode+'Hint'));
  set('previewBoundary',ai()?t('previewAI',{host:info.provider}):t('previewLocal'));
  $('source').placeholder=t('input');$('ask').placeholder=t('askPlaceholder');
  set('count',$('source').value.length+' / 8000');
  set('draftSafety',t('draftSafety',{seconds:info.lease,minutes:TASK_MINUTES}));
  set('copySource',t('copySource'));
  copySource.disabled=busy||!$('source').value;
  for(const id of ['compose','review','working','result'])$(id).hidden=id!==stage;
  const step=stage==='compose'?0:stage==='review'?1:2;
  if(stage!=='files')[...$('steps').children].forEach((child,i)=>child.setAttribute('aria-current',i===step?'step':'false'));
  for(const id of ['talk','preview','confirm'])$(id).disabled=busy||!online;
  for(const id of ['ask','source','goal'])$(id).readOnly=busy;
  for(const id of ['back','use','fresh'])$(id).disabled=busy;
  if(plan){
    set('scope',t('scope',{task:t(plan.mode),length:plan.characters}));
    set('provider',plan.provider?t('remoteScope',{host:plan.provider}):t('localScope'));
  }
}
function localize(){
  document.documentElement.lang=lang==='zh'?'zh-CN':'en';
  document.title='TaskBridge · '+t('title');
  document.querySelectorAll('[data-i]').forEach(el=>el.textContent=t(el.dataset.i));
  set('lang',lang==='zh'?'English':'中文');
  set('welcome',t('welcome'));set('intro',t('intro'));
  $('steps').setAttribute('aria-label',lang==='zh'?'进度':'Progress');
  $('choices').setAttribute('aria-label',lang==='zh'?'处理方式':'Format');
  state();say(note,problem);
}
function select(next){
  stage=next;state();
  if(token)$(next).querySelector('h1').focus();
}
function modes(){
  $('choices').replaceChildren();
  for(const name of info.modes){
    const b=document.createElement('button');
    b.type='button';b.dataset.mode=name;
    b.onclick=()=>{mode=name;say();state();};
    $('choices').append(b);
  }
}
async function api(path,payload,auth=token,control=null,keepalive=false){
  const ctl=control||new AbortController();
  const timeout=setTimeout(()=>ctl.abort(),path==='process'||path==='chat'?30000:4000);
  try{
    const headers={'Content-Type':'application/json'};
    if(auth)headers.Authorization='Bearer '+auth;
    const result=await fetch('/api/'+path,{method:'POST',credentials:info?.owner||path.startsWith('owner/')?'same-origin':'omit',cache:'no-store',
      mode:'same-origin',redirect:'error',referrerPolicy:'strict-origin',signal:ctl.signal,
      body:JSON.stringify(payload),headers,keepalive});
    const body=await result.json();
    if(!result.ok)throw new Error(body.error||'failed');
    return body;
  }finally{clearTimeout(timeout);}
}
async function readInfo(){
  const res=await fetch('/api/info',{cache:'no-store',credentials:'same-origin',mode:'same-origin',redirect:'error',signal:AbortSignal.timeout(4500)});
  if(!res.ok)throw Error();
  const obj=await res.json();
  if(!Array.isArray(obj.modes)||!obj.lease)throw Error();
  return obj;
}
async function setup(){
  loading=true;say();state();
  try{info=await readInfo();}
  catch{info=null;say('','failed');}
  finally{loading=false;state();}
}
async function refreshLogin(){
  if(!recheckLogin||checkingLogin||token||busy||!navigator.onLine)return;
  const mark=nonce;
  checkingLogin=true;
  try{
    const next=await readInfo();
    if(mark!==nonce||token)return;
    const previouslySignedIn=info?.signedIn;
    info=next;recheckLogin=false;state();
    if(previouslySignedIn&&!info.signedIn)say(note,'owner_required');
  }catch{/* Keep the task outcome; an offline browser cannot check sign-in. */}
  finally{checkingLogin=false;}
}
function wipe(){
  files.clear();nonce++;pending?.abort();pending=null;plan=null;last='';busy=false;
  for(const id of ['source','goal','ask','invite'])$(id).value='';
  for(const id of ['output','original','reviewGoal','scope','provider','chat'])$(id).replaceChildren();
  mode='checklist';stage='compose';fallback=false;say();
}
function finish(revoke=true,outcome='lost'){
  const bearer=token;
  if(bearer)finishedTask=true;
  clearInterval(timer);token='';online=true;pinging=false;wipe();state();
  if(!bearer)return;
  say(outcome);
  $('welcome').focus();
  if(revoke){
    const mark=nonce;
    api('end',{},bearer,null,true).then(reply=>{
      if(!token&&nonce===mark&&reply.ended)say('ended');
    }).catch(()=>{});
  }
}
function valid(){
  if(token&&Date.now()>=until)sessionLost('timed_out');
  return !!token;
}
async function tick(){
  if(!valid()||pinging)return;
  const bearer=token,start=Date.now(),sentAt=performance.now();
  pinging=true;
  try{
    const response=await api('pulse',{},bearer);
    if(bearer!==token||!valid())return;
    until=start+info.lease*1000;
    files.sync(response,sentAt);online=true;
  }catch(e){
    if(bearer!==token)return;
    if(e.message==='ended'||e.message==='owner_required'){sessionLost(e.message);return;}
    online=false;
  }finally{if(bearer===token){pinging=false;state();}}
}
async function run(action,data,done){
  if(busy||!online||!valid())return;
  const mark=nonce;busy=true;say();pending=new AbortController();state();
  try{
    const response=await api(action,data,token,pending);
    if(mark===nonce&&valid())done(response);
  }catch(e){
    if(mark!==nonce)return;
    if(e.message==='ended'||e.message==='owner_required'){sessionLost(e.message);return;}
    if(action==='process'){plan=null;select('compose');}
    const code=e.message==='confirm'?'confirmError':e.message;
    say('',Object.hasOwn(copy[lang],code)?code:'rolledBack');
  }finally{if(mark===nonce){pending=null;busy=false;state();}}
}
async function clearTask(){
  if(!valid())return;
  const bearer=token;
  wipe();busy=true;state();
  const mark=nonce;
  try{
    const res=await api('withdraw',{},bearer);
    if(mark===nonce&&res.cleared){say('resetDone');select('compose');}
  }catch{if(mark===nonce)finish();}
  finally{if(mark===nonce){busy=false;state();}}
}
function sessionLost(reason){
  const needSignIn=reason==='owner_required';
  if(needSignIn&&info?.owner)info.signedIn=false;
  finish(false,reason==='timed_out'?'taskDisconnected':'taskExpired');
  if(needSignIn)say(note,'owner_required');
  recheckLogin=!needSignIn&&!!info?.signedIn;
  void refreshLogin();
}
$('openForm').onsubmit=async e=>{
  e.preventDefault();if(loading||busy||token)return;
  if(!info){setup();return;}
  const mark=++nonce;
  busy=true;say();state();
  try{
    if(info.owner&&!fallback&&(!info.signedIn||ownerAuth.grant)){
      await ownerAuth.authenticate((path,body)=>api('owner/'+path,body,''));
      info.signedIn=true;
    }
    const start=Date.now();
    const row=await api('start',{invite:$('invite').value});
    if(nonce!==mark){api('end',{},row.session).catch(()=>{});return;}
    token=row.session;delete row.session;info=row;finishedTask=false;recheckLogin=false;
    until=start+info.lease*1000;online=true;mode='checklist';modes();select('compose');
    timer=setInterval(tick,3000);
  }catch(e){
    if(mark===nonce){
      if(info.owner&&e.message==='owner_required'){info.signedIn=false;recheckLogin=false;}
      say(e.message==='owner_required'&&finishedTask?'taskExpired':'',Object.hasOwn(copy[lang],e.message)?e.message:'failed');
    }
  }
  finally{if(mark===nonce){$('invite').value='';busy=false;state();}}
};
$('fileTab').onclick=()=>{if(!busy&&stage==='compose'){say();select('files');}};
$('textTab').onclick=()=>{if(!busy&&!files.locked()&&stage==='files'){files.clear();say();select('compose');}};
$('source').oninput=()=>{
  set('count',$('source').value.length+' / 8000');
  copySource.disabled=busy||!$('source').value;
};
copySource.onclick=async()=>{
  if(!valid()||!$('source').value)return;
  const mark=nonce;
  try{
    await navigator.clipboard.writeText($('source').value);
    if(mark===nonce)say('sourceCopied');
  }catch{
    if(mark!==nonce)return;
    $('source').focus();$('source').select();
    say('sourceSelected');
  }
};
$('lang').onclick=()=>{lang=lang==='zh'?'en':'zh';localize();};
$('ownerFallback').onclick=()=>{
  fallback=!fallback;say();state();
  (fallback?$('invite'):$('start')).focus();
};
$('end').onclick=()=>finish();
$('signOut').onclick=async()=>{
  if(busy||!info?.signedIn)return;
  finish(false);busy=true;state();
  try{
    await api('owner/logout',{},'');
    info.signedIn=false;recheckLogin=false;say('loginEnded');
  }catch{say('','failed');}
  finally{busy=false;state();}
};
$('cancel').onclick=$('fresh').onclick=clearTask;
$('talk').onclick=()=>{
  const text=$('ask').value.trim();
  if(!text){say('','noData');$('ask').focus();return;}
  run('chat',{text,locale:lang,consent:true},reply=>{
    last=reply.text;$('ask').value='';
    for(const [value,me] of [[text,true],[last,false]]){
      const p=document.createElement('p');p.dir='auto';p.dataset.me=String(me);p.textContent=value;$('chat').append(p);
    }
    $('chat').scrollTop=$('chat').scrollHeight;state();
  });
};
$('use').onclick=()=>{
  if(!last||busy)return;
  if(!ai())mode='summary';
  $('goal').value=last;state();$('goal').focus();
};
$('preview').onclick=()=>{
  const text=$('source').value.trim(),goal=ai()?$('goal').value.trim():'';
  if(!text){say('','noData');$('source').focus();return;}
  run('plan',{mode,text,goal,locale:lang},reply=>{
    plan=reply;set('original',text);set('reviewGoal',goal);$('reviewGoal').hidden=!goal;
    select('review');
  });
};
$('back').onclick=()=>{plan=null;set('original','');set('reviewGoal','');select('compose');};
$('confirm').onclick=()=>{
  if(!plan||busy||!online||!valid())return;
  select('working');
  run('process',{id:plan.id,confirm:true},result=>{
    plan=null;last='';set('output',result.text);
    for(const id of ['original','reviewGoal','chat'])$(id).replaceChildren();
    for(const id of ['ask','goal','source'])$(id).value='';
    select('result');
  });
};
$('copy').onclick=async()=>{
  if(!valid()||stage!=='result')return;
  const mark=nonce;
  try{await navigator.clipboard.writeText($('output').textContent);if(mark===nonce)say('copied');}
  catch{
    if(mark!==nonce)return;
    const range=document.createRange();range.selectNodeContents($('output'));
    const selection=getSelection();selection.removeAllRanges();selection.addRange(range);say('manual');
  }
};
$('download').onclick=()=>{
  if(!valid()||stage!=='result')return;
  const url=URL.createObjectURL(new Blob(['\ufeff',$('output').textContent],{type:'text/plain;charset=utf-8'}));
  const anchor=document.createElement('a');anchor.href=url;anchor.download='taskbridge.txt';anchor.click();
  setTimeout(()=>URL.revokeObjectURL(url),1000);
};
addEventListener('offline',()=>{if(token){online=false;state();}});
function reconnect(){
  if(token)void tick();
  else void refreshLogin();
}
addEventListener('online',reconnect);
addEventListener('pagehide',()=>finish());
document.addEventListener('visibilitychange',()=>{if(!document.hidden)reconnect();});
localize();setup();
