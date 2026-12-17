"""Isolated browser, synthetic text only. Remote calls and clipboard are never used."""
from contextlib import contextmanager
from pathlib import Path
from queue import Queue
from threading import Thread
from urllib.parse import urlsplit
from tempfile import TemporaryDirectory
import os
import hashlib
import re
import subprocess
from time import monotonic
from concurrent.futures import ThreadPoolExecutor
from playwright.sync_api import sync_playwright, expect

from assist import Desk
from test_help import FakeModel, SampleGate, service, startup_process, startup_release


def snap(page, label):
    target=os.environ.get('RB_HELP_EVIDENCE')
    if target:
        Path(target).mkdir(parents=True,exist_ok=True)
        offset=page.evaluate('scrollY')
        page.evaluate('scrollTo(0,0)')
        page.screenshot(path=Path(target)/(label+'.png'),full_page=True,mask=[page.locator('#pairNumber')])
        page.evaluate('(y)=>scrollTo(0,y)',offset)


def bounds(page):
    assert page.evaluate('document.documentElement.scrollWidth<=innerWidth+1')
    if page.is_visible('#end'):
        end=page.locator('#end').bounding_box()
        assert end and -1<=end['y']<90 and end['x']>=0
        assert end['x']+end['width']<=page.viewport_size['width']+1


@contextmanager
def visit_origin(browser,origin,locale='zh-CN',width=390):
    errors=[]
    authority=urlsplit(origin).netloc
    def only_ours(route):
        u=urlsplit(route.request.url)
        if u.scheme!='http' or u.netloc!=authority:
            errors.append('unexpected origin')
            route.abort()
        else:
            route.continue_()
    context=browser.new_context(locale=locale,viewport={'width':width,'height':810},
        accept_downloads=True,service_workers='block',reduced_motion='reduce')
    context.route('**/*',only_ours)
    context.add_init_script("""Object.defineProperty(navigator,'clipboard',{value:{
        writeText:async text=>{window.testClipboard=text;}
    }});""")
    page=context.new_page()
    page.set_default_timeout(6000)
    page.on('pageerror',lambda exc:errors.append(type(exc).__name__))
    try:
        page.goto(origin+'/')
        expect(page.locator('#start')).to_be_enabled()
        yield page
        assert not errors,errors
        assert page.evaluate('localStorage.length===0 && sessionStorage.length===0')
    finally:
        context.close()


@contextmanager
def visit(browser,desk,locale='zh-CN',width=390,package=None):
    with service(desk,package=package) as server:
        with visit_origin(browser,server.origin,locale,width) as page:
            yield page


@contextmanager
def launch_release(root,expected):
    command,kwargs=startup_process(root,expected)
    with subprocess.Popen(command,**kwargs,stdout=subprocess.PIPE,stderr=subprocess.PIPE) as process:
        ready=Queue()
        reader=Thread(target=lambda:ready.put(process.stdout.readline()),daemon=True)
        reader.start()
        try:
            line=ready.get(timeout=8).strip()
            assert line.startswith('TaskBridge Help: http://127.0.0.1:'),line
            origin=line.removeprefix('TaskBridge Help: ').rstrip('/')
            assert urlsplit(origin).port in range(1,65536)
            yield origin
        finally:
            if process.poll() is None:
                process.terminate()
            reader.join(timeout=3)
            process.communicate(timeout=5)


def release_checks(browser):
    # Use the real startup command from separately staged releases.
    with startup_release() as release:
        tool=release/'windows'/'TaskBridge-Local.exe'
        tool.write_bytes(b'An unconfigured local artifact must not be offered.')
        with launch_release(release,'') as origin:
            for locale,width in [('zh-CN',320),('en-US',1366)]:
                with visit_origin(browser,origin,locale,width) as page:
                    zh=locale=='zh-CN'
                    page.click('#start');page.click('#fileTab');page.click('#fileReview')
                    expect(page.locator('#fileStatus')).to_contain_text('尚未在此站发布' if zh else 'not available from this site')
                    expect(page.locator('#fileLink')).to_be_hidden()
                    expect(page.locator('#fileDownload')).to_be_hidden()
                    page.click('#textTab')
                    page.fill('#source','Reserve room\nNotify group')
                    page.click('#preview');page.click('#confirm')
                    expect(page.locator('#output')).to_have_text('☐ Reserve room\n☐ Notify group')
                    bounds(page)
                    page.click('#end')

    with startup_release() as release:
        tool=release/'windows'/'TaskBridge-Local.exe'
        payload=b'Synthetic final bytes; never an executable.'
        expected=hashlib.sha256(payload).hexdigest()
        tool.write_bytes(payload)
        with launch_release(release,expected) as origin:
            # Running releases serve the already-verified bytes, not a changed file.
            tool.write_bytes(b'Different bytes on disk after startup.')
            for locale,width in [('zh-CN',390),('en-US',320)]:
                with visit_origin(browser,origin,locale,width) as page:
                    zh=locale=='zh-CN'
                    page.click('#start');page.click('#fileTab');page.click('#fileReview')
                    page.click('#getApp summary')
                    expect(page.locator('#sha')).to_have_text('SHA-256: '+expected)
                    note=page.locator('[data-file=save]')
                    expect(note).to_contain_text('不是代码签名' if zh else 'not a code signature')
                    expect(note).not_to_contain_text('未签名' if zh else 'unsigned')
                    assert note.evaluate('el=>el.scrollWidth<=el.clientWidth+1')
                    bounds(page)
                    snap(page,'release-package-'+locale)
                    with page.expect_download() as downloaded:
                        page.click('#fileDownload')
                    assert downloaded.value.suggested_filename=='TaskBridge-Local.exe'
                    assert downloaded.value.path().read_bytes()==payload
                    page.click('#fileLink')
                    expect(page.locator('#pairNumber')).to_have_value(re.compile(r'^[A-F0-9]{20}$'))
                    code=page.input_value('#pairNumber')
                    def device(action,data,bearer=''):
                        headers={'Origin':origin,'Content-Type':'application/json'}
                        if bearer:
                            headers['Authorization']='Bearer '+bearer
                        return page.request.post(origin+'/api/'+action,data=data,headers=headers)
                    claim=device('claim',dict(mode='rename',code=code))
                    assert claim.status==200
                    device_token=claim.json()['device']
                    assert device('live',{},device_token).json()=={'live':True}
                    expect(page.locator('#fileStatus')).to_contain_text('本机工具已连接' if zh else 'PC tool connected')
                    page.click('#end')
                    assert device('live',{},device_token).status==401
    print('PASS real isolated launcher: browser-only and packaged, two locales, exact verified download, pairing and withdrawal')


def native_pair(page,kind,drop,binary):
    root=binary.parent
    origin=page.url.rstrip('/')
    assert origin.startswith('http://127.0.0.1:')
    with TemporaryDirectory(prefix='sandbox-live-',dir=root) as fixture:
        folder=Path(fixture).resolve()
        assert folder.parent==root and folder.name.startswith('sandbox-live-')
        (folder/'fixtures.only').write_text('synthetic')
        (folder/'unrelated.txt').write_text('mine')
        data=folder/'data'
        data.mkdir()
        for name in ['topic-A','topic-B','topic-C']:
            if kind=='empty':
                (data/name).mkdir()
            else:
                (data/(name+'.txt')).write_text(name+'.txt')
        env={'RB_TEST_ORIGIN':origin,'RB_TEST_ROOT':str(folder),'RB_TEST_MODE':kind,
             'RB_TEST_DROP':'yes' if drop else 'no'}
        for k in ('SystemRoot','WINDIR','LOCALAPPDATA','USERPROFILE','TEMP','TMP'):
            if k in os.environ:
                env[k]=os.environ[k]
        # Only execute our locally compiled test driver. The browser download is
        # never launched. Pass pairing text over stdin, not argv, files, or logs.
        with ThreadPoolExecutor(max_workers=1) as worker:
            proc=subprocess.Popen([str(binary)],stdin=subprocess.PIPE,stdout=subprocess.PIPE,
                                  stderr=subprocess.DEVNULL,env=env,text=True,
                                  creationflags=subprocess.CREATE_NO_WINDOW)
            try:
                proc.stdin.write(page.input_value('#pairNumber')+'\n');proc.stdin.flush()
                line=worker.submit(proc.stdout.readline).result(timeout=8).strip()
                assert line==('SCANNED' if kind=='empty' else 'FIRST'),line
                expect(page.locator('#fileStatus')).to_contain_text('本机工具已连接')
                expect(page.locator('#pairNumber')).to_have_value('')
                assert len(list(data.iterdir()))==3
                if drop=='withdraw':
                    page.click('#cancel')
                    expect(page.locator('#notice')).to_contain_text('已清除')
                elif drop=='offline':
                    page.context.set_offline(True)
                    expect(page.locator('#entry')).to_be_visible(timeout=10000)
                proc.stdin.write('continue\n');proc.stdin.flush()
                line=worker.submit(proc.stdout.readline).result(timeout=8).strip()
                assert line==('READONLY' if kind=='empty' else 'RECOVERED' if drop else 'DONE'),line
                assert proc.wait(timeout=5)==0
                assert (folder/'unrelated.txt').read_text()=='mine'
                if kind=='rename':
                    assert sorted(p.name for p in data.iterdir())==['topic-A.txt','topic-B.txt','topic-C.txt']
                else:
                    assert all((data/n).is_dir() for n in ['topic-A','topic-B','topic-C'])
                    assert not list(data.glob('TaskBridge-*'))
                names={'data','fixtures.only','unrelated.txt'}
                if kind=='rename':
                    assert len(list((folder/'receipts').glob('*.restored')))==1
                    names.add('receipts')
                assert {p.name for p in folder.iterdir()}==names
            finally:
                if proc.poll() is None:
                    proc.kill();proc.wait(timeout=4)
                proc.stdin.close();proc.stdout.close()
                if drop=='offline':
                    page.context.set_offline(False)


def native_window_pair(page,locale,kind,runner,network_loss=False):
    """Off-screen native form, with a synthetic chosen folder and real lease API."""
    with TemporaryDirectory(prefix='sandbox-live-',dir=runner.parent) as fixture:
        root=Path(fixture).resolve()
        assert root.parent==runner.parent.resolve()
        (root/'fixtures.only').write_text('synthetic')
        (root/'unrelated.txt').write_text('mine')
        out=root/'ui-fixture-pair'
        out.mkdir()
        data=root/'data'
        data.mkdir()
        names=['fixture-甲','fixture-2','Fixture-C with a very long descriptive name']
        for name in names:
            if kind=='empty':
                (data/name).mkdir()
            else:
                (data/(name+'.txt')).write_text(name,encoding='utf8')
        env={k:os.environ[k] for k in ('SystemRoot','WINDIR','LOCALAPPDATA','USERPROFILE','TEMP','TMP') if k in os.environ}
        env.update(RB_TEST_ORIGIN=page.url.rstrip('/'),RB_TEST_ROOT=str(root),
            RB_VISUAL_ONLY=str(out),RB_TEST_LOCALE=locale,RB_TEST_MODE=kind)
        with ThreadPoolExecutor(max_workers=1) as stream:
            proc=subprocess.Popen([str(runner),'--pair-window'],env=env,stdin=subprocess.PIPE,stdout=subprocess.PIPE,
                stderr=subprocess.DEVNULL,text=True,encoding='utf-8',errors='replace',
                creationflags=subprocess.CREATE_NO_WINDOW)
            try:
                proc.stdin.write(page.input_value('#pairNumber')+'\n');proc.stdin.flush()
                line=stream.submit(proc.stdout.readline).result(timeout=14).strip()
                assert line=='PAIRED',line
                expect(page.locator('#fileStatus')).to_contain_text('本机工具已连接' if locale=='zh-CN' else 'PC tool connected')
                if network_loss:
                    page.context.set_offline(True)
                    expect(page.locator('#entry')).to_be_visible(timeout=11000)
                else:
                    page.click('#cancel')
                    notice='已清除' if locale=='zh-CN' else 'Cleared'
                    expect(page.locator('#notice')).to_contain_text(notice)
                proc.stdin.write('withdrawn\n');proc.stdin.flush()
                line=stream.submit(proc.stdout.readline).result(timeout=14).strip()
                assert line=='LOCALIZED-REVOKED',line
                assert proc.wait(timeout=4)==0
                expected=names if kind=='empty' else [x+'.txt' for x in names]
                assert sorted(p.name for p in data.iterdir())==sorted(expected)
                assert not (out/'unused').exists()
                if kind=='rename':
                    assert [(data/(x+'.txt')).read_text(encoding='utf8') for x in names]==names
                else:
                    assert all(not list((data/x).iterdir()) for x in names)
            finally:
                if proc.poll() is None:proc.kill();proc.wait(timeout=4)
                proc.stdin.close();proc.stdout.close()
                if network_loss:
                    page.context.set_offline(False)


def file_checks(browser):
    with visit(browser,Desk()) as page:
        page.click('#start');page.click('#fileTab');page.click('#fileReview')
        expect(page.locator('#fileLink')).to_be_disabled()
        expect(page.locator('#fileStatus')).to_contain_text('尚未')
        page.click('#end')
    path=os.getenv('RB_HELP_TEST_PACKAGE')
    binary=Path(path).resolve() if path else None
    payload=binary.read_bytes() if binary else b'synthetic test bytes'
    gate=SampleGate()
    with visit(browser,Desk(gate=gate),package=payload) as page:
        page.click('#start');page.click('#fileTab')
        expect(page.locator('#fileChoices button')).to_have_count(5)
        for lang in ('zh-CN','en'):
            for width in (320,390,768,1366):
                page.set_viewport_size({'width':width,'height':825})
                bounds(page)
                if width==390 and lang=='zh-CN':
                    snap(page,'06-file-modes')
            page.click('#lang')
        page.set_viewport_size({'width':390,'height':825})
        for mode in ['content','names','translate']:
            page.click('#fileChoices [data-mode='+mode+']')
            page.click('#fileReview')
            expect(page.locator('#fileLink')).to_be_disabled()
            expect(page.locator('#fileDownload')).to_be_hidden()
            expect(page.locator('#fileStatus')).to_contain_text('未接入')
            page.click('#fileBack')
        assert not gate.calls
        page.click('#fileChoices [data-mode=empty]');page.click('#fileReview')
        expect(page.locator('#fileScope')).to_contain_text('只读')
        expect(page.locator('#fileLink')).to_be_enabled()
        expect(page.locator('#pairNumber')).to_be_hidden()
        for language in ('zh-CN','en'):
            assert page.locator('html').get_attribute('lang')==language
            expect(page.locator('#filePrep')).to_contain_text('选择文件夹')
            for width in (320,390,768,1366):
                page.set_viewport_size({'width':width,'height':825})
                bounds(page)
                assert page.locator('#filePrep').evaluate('el=>el.scrollWidth<=el.clientWidth+1')
            page.click('#lang')
        page.set_viewport_size({'width':390,'height':825})
        page.click('#getApp summary')
        expect(page.locator('#sha')).to_contain_text(hashlib.sha256(payload).hexdigest())
        bounds(page)
        if binary:
            snap(page,'07-local-recovery')
        with page.expect_download() as downloaded:
            page.click('#fileDownload')
        assert downloaded.value.suggested_filename=='TaskBridge-Local.exe'
        assert downloaded.value.path().read_bytes()==payload
        gate.answer=False
        page.click('#fileLink')
        expect(page.locator('#error')).to_contain_text('没有扣款')
        expect(page.locator('#pairNumber')).to_have_value('')
        page.click('#cancel')
        expect(page.locator('#taskTitle')).to_be_visible()
        page.click('#end')
    clock=[0.]
    fresh=Desk(clock=lambda:monotonic()+clock[0])

    def waited(seconds):
        # Advance server time while keeping the effect of the active tab heartbeat.
        with fresh.lock:
            clock[0]+=seconds
            for room in fresh.rooms.values():
                room.pulse+=seconds

    with visit(browser,fresh,'en-US',320,package=payload) as page:
        page.click('#start');page.click('#fileTab');page.click('#fileReview')
        expect(page.locator('#filePrep')).to_contain_text('Choose folder (选择文件夹)')
        expect(page.locator('#fileLink')).to_have_text('PC ready? Get code')
        expect(page.locator('#fileDownload')).to_be_visible()
        expect(page.locator('#pairNumber')).to_be_hidden()
        bounds(page)
        snap(page,'08-ready-first-en-320')
        old_pulse=[]
        def hold_old_pulse(route):
            if not old_pulse:
                old_pulse.append(route)
            else:
                route.fallback()

        # Model a heartbeat sent before issuance but delivered after it.
        page.route('**/api/pulse',hold_old_pulse)
        waited(100)
        with page.expect_request('**/api/pulse',timeout=4500):
            pass
        page.click('#fileLink')
        expect(page.locator('#fileStatus')).to_contain_text('Pasting alone does not connect')
        expect(page.locator('#pairNumber')).to_be_visible()
        before=page.input_value('#pairNumber')
        assert len(old_pulse)==1
        old_pulse[0].fulfill(json=dict(live=True,paired=False,pending=False))
        page.unroute('**/api/pulse',hold_old_pulse)
        page.wait_for_function('() => !pinging')
        expect(page.locator('#pairNumber')).to_have_value(before)
        expect(page.locator('#fileDownload')).to_be_hidden()
        bounds(page)
        snap(page,'09-active-code-en-320')

        def adapter(action,body,bearer=''):
            # Synthetic client over the actual same-origin API. No real credentials.
            return page.evaluate("""async ({action,body,bearer})=>{
              const headers={'Content-Type':'application/json'};
              if(bearer)headers.Authorization='Bearer '+bearer;
              const r=await fetch('/api/'+action,{
                method:'POST',headers,body:JSON.stringify(body)
              });
              return {status:r.status,value:await r.json()};
            }""",dict(action=action,body=body,bearer=bearer))

        joined=adapter('claim',dict(mode='rename',code=before))
        assert joined['status']==200
        expect(page.locator('#fileStatus')).to_contain_text('PC tool connected')
        expect(page.locator('#pairNumber')).to_have_value('')
        assert adapter('detach',{},joined['value']['device'])['status']==200
        expect(page.locator('#fileStatus')).to_contain_text('tool disconnected')
        page.click('#fileLink')
        expect(page.locator('#pairNumber')).to_be_visible()
        stale=page.input_value('#pairNumber')
        assert stale!=before
        waited(91)
        expect(page.locator('#fileStatus')).to_contain_text('Code expired')
        expect(page.locator('#pairNumber')).to_have_value('')
        assert adapter('claim',dict(mode='rename',code=stale))['status']==401
        expect(page.locator('#fileLink')).to_have_text('Get a new code')
        expect(page.locator('#fileDownload')).to_be_hidden()
        bounds(page)
        snap(page,'10-renew-expired-en-320')
        page.click('#fileLink')
        expect(page.locator('#pairNumber')).to_be_visible()
        assert page.input_value('#pairNumber') not in (before,stale)
        page.click('#pairCopy')
        assert page.evaluate('window.testClipboard')==page.input_value('#pairNumber')
        page.click('#end')
        expect(page.locator('#notice')).to_contain_text('Session ended')
        assert not fresh.rooms
    print('PASS real browser: prepare beyond 90 seconds, claim, expiry, renew; balanced bilingual views at 320/390/768/1366')
    if not binary:
        print('Native pairing skipped: RB_HELP_TEST_PACKAGE not set')
        return
    for kind,drop in [('rename','withdraw'),('rename','offline'),('empty','offline'),('rename',''),('empty','')]:
        ttl=7 if drop=='offline' else 18
        desk=Desk(lease=ttl)
        with visit(browser,desk,package=payload) as page:
            page.click('#start');page.click('#fileTab')
            page.click('#fileChoices [data-mode='+kind+']')
            page.click('#fileReview');page.click('#fileLink')
            expect(page.locator('#pairNumber')).to_be_visible()
            expect(page.locator('#textTab')).to_be_disabled()
            native_pair(page,kind,drop,binary.with_name('LeaseChecks.exe'))
            if not drop:
                expect(page.locator('#fileStatus')).to_contain_text('已断开')
            if drop!='offline':
                page.click('#end')
                expect(page.locator('#notice')).to_contain_text('已结束')
            assert not desk.rooms
        print('PASS browser + .NET lease:',kind,drop or 'normal','+ verified recovery' if kind=='rename' else '+ no writes')
    tasks=[('zh-CN','rename',False),('en-US','rename',False),('zh-CN','empty',False),('en-US','empty',False),
           ('zh-CN','rename',True),('en-US','empty',True)]
    for locale,kind,offline in tasks:
        native_desk=Desk(lease=7 if offline else 18)
        with visit(browser,native_desk,locale,390,package=payload) as page:
            page.click('#start');page.click('#fileTab')
            page.click('#fileChoices [data-mode='+kind+']')
            page.click('#fileReview');page.click('#fileLink')
            expect(page.locator('#pairNumber')).to_be_visible()
            native_window_pair(page,locale,kind,binary.with_name('VisualChecks.exe'),network_loss=offline)
            if not offline:
                page.click('#end')
            else:
                assert not native_desk.rooms
        print('PASS native UI via real lease:',locale,kind,'offline expiry' if offline else 'withdrawal',
              'chosen local folder, language switch and old-code failure')



def main():
    with sync_playwright() as p:
        browser=p.chromium.launch(headless=True)
        try:
            desk=Desk(access='synthetic-local-access-2026')
            with visit(browser,desk) as page:
                expect(page.locator('#mode')).to_contain_text('尚未配置')
                bounds(page)
                snap(page,'01-entry')
                page.fill('#invite','incorrect')
                page.click('#start')
                expect(page.locator('#error')).to_contain_text('访问码')
                page.fill('#invite','synthetic-local-access-2026')
                page.click('#start')
                expect(page.locator('#taskTitle')).to_be_visible()
                expect(page.locator('#talk')).to_be_hidden()
                expect(page.locator('[data-mode=summary]')).to_have_count(0)
                original='确认会议时间\n预订教室\n\n 打印讨论材料'
                result='☐ 确认会议时间\n☐ 预订教室\n☐ 打印讨论材料'
                page.fill('#source',original)
                for width in [320,390,768,1366]:
                    page.set_viewport_size({'width':width,'height':800});bounds(page)
                snap(page,'02-desktop')
                page.set_viewport_size({'width':390,'height':800})
                page.click('#preview')
                expect(page.locator('#scope')).to_contain_text('本次免费')
                expect(page.locator('#provider')).to_contain_text('不发给 AI')
                page.click('#lang')
                expect(page.locator('#confirm')).to_have_text('Confirm and process')
                bounds(page)
                page.click('#lang')
                page.click('#back')
                expect(page.locator('#source')).to_have_value(original)
                page.click('#preview')
                bounds(page);snap(page,'03-confirm')
                page.click('#confirm')
                expect(page.locator('#output')).to_have_text(result)
                bounds(page);snap(page,'04-result')
                page.click('#copy')
                assert page.evaluate('window.testClipboard')==result
                with TemporaryDirectory() as d:
                    with page.expect_download() as info:
                        page.click('#download')
                    save=Path(d)/'result.txt'
                    info.value.save_as(save)
                    assert save.read_text(encoding='utf-8-sig')==result
                    page.click('#fresh')
                    expect(page.locator('#source')).to_have_value('')
                    expect(page.locator('#output')).to_be_empty()
                    page.click('[data-mode=paragraphs]')
                    page.fill('#source','a <not-html>\n    b  ')
                    page.click('#preview');page.click('#confirm')
                    expect(page.locator('#output')).to_have_text('a <not-html>\n\nb')
                    assert not page.locator('not-html').count()
                    page.click('#end')
                    expect(page.locator('#notice')).to_contain_text('已结束')
                    assert not desk.rooms and save.read_text(encoding='utf-8-sig')==result

            model=FakeModel('Use short sentences.')
            gate=SampleGate()
            with visit(browser,Desk(model=model,gate=gate),'en-US',320) as page:
                page.click('#start')
                page.fill('#source','Source for test only')
                page.fill('#ask','How should I explain this to a beginner?')
                page.click('#talk')
                expect(page.locator('#use')).to_be_visible()
                assert len(model.sent)==1 and 'Source for test only' not in repr(model.sent)
                page.click('#use')
                expect(page.locator('#goal')).to_have_value('Use short sentences.')
                bounds(page)
                page.click('#lang')
                page.set_viewport_size({'width':390,'height':830})
                snap(page,'05-chat-test-double')
                page.click('#preview')
                expect(page.locator('#provider')).to_contain_text('fixture.invalid')
                assert not gate.calls and len(model.sent)==1
                model.output='Synthetic model output only'
                page.click('#confirm')
                expect(page.locator('#output')).to_have_text(model.output)
                assert len(model.sent)==2 and len(gate.calls)==1
                page.click('#fresh')
                page.click('[data-mode=summary]')
                page.fill('#source','Second task')
                gate.answer=False
                page.click('#preview');page.click('#confirm')
                expect(page.locator('#error')).to_contain_text('没有扣款')
                assert len(model.sent)==2 and len(gate.calls)==2
                gate.answer=True
                model.go.clear();model.enter.clear()
                page.click('#preview');page.click('#confirm')
                assert model.enter.wait(3)
                page.click('#cancel')
                expect(page.locator('#notice')).to_contain_text('已清除')
                model.go.set()
                expect(page.locator('#output')).to_be_empty()
                expect(page.locator('#chat')).to_be_empty()
                page.click('#end')

            offline=Desk(lease=5)
            with visit(browser,offline) as page:
                page.click('#start')
                page.fill('#source','Sensitive synthetic draft')
                page.click('#preview')
                expect(page.locator('#original')).to_contain_text('synthetic')
                page.context.set_offline(True)
                expect(page.locator('#live')).to_contain_text('中断')
                expect(page.locator('#confirm')).to_be_disabled()
                expect(page.locator('#entry')).to_be_visible(timeout=9500)
                expect(page.locator('#original')).to_be_empty()
                expect(page.locator('#source')).to_have_value('')
                assert not offline.rooms
                page.context.set_offline(False)
                expect(page.locator('#room')).to_be_hidden()
            release_checks(browser)
            file_checks(browser)
            print('PASS',browser.version,'mobile/desktop 320,390,768,1366; auth, no-AI, confirmed formatting, TXT, simulated model + billing, withdrawal, offline lease; no external requests')
        finally:
            browser.close()


if __name__=='__main__':
    main()
