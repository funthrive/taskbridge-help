"""Task leases via the real browser UI; mobile width and frozen renderer are desktop simulations."""
from pathlib import Path
from tempfile import TemporaryDirectory
from time import sleep, monotonic
import argparse
from playwright.sync_api import sync_playwright, expect

from assist import LEASE, MAX_SESSION
from check_owner import site_at, context_for
from owner import OWNER_COOKIE

TEXT='合成原文第一行\n合成原文第二行'

def assert_live(page, timeout=6000):
    expect(page.locator('#live')).to_have_text('已连接',timeout=timeout)
    expect(page.locator('#source')).to_have_value(TEXT)

def enter(site,registry,browser,locale='zh-CN',width=320):
    ctx,page,sent,errors=context_for(browser,site,locale,width)
    ctx.add_init_script("""
      window.clipboardCalls=[];
      Object.defineProperty(navigator,'clipboard',{configurable:true,value:{
        writeText:async text=>{window.clipboardCalls.push(text);}
      }});
    """)
    page.goto(site.origin+'/#enroll='+registry.issue())
    page.locator('#start').click()
    expect(page.locator('#source')).to_be_visible()
    return ctx,page,errors

def main():
    parser=argparse.ArgumentParser()
    parser.add_argument('--baseline',action='store_true')
    args=parser.parse_args()
    with TemporaryDirectory(prefix='draft-lease-fixture-',dir=Path.cwd()) as name, site_at(Path(name),True) as (site,registry), sync_playwright() as playwright:
        browser=playwright.chromium.launch(headless=True)
        ctx,page,errors=enter(site,registry,browser)
        page.locator('#source').fill(TEXT)
        if args.baseline:
            assert page.locator('#draftSafety').count()==0 and page.locator('#copySource').count()==0
            print('Baseline: no keep-your-copy notice or original copy button.',flush=True)
        else:
            expect(page.locator('#draftSafety')).to_contain_text(f'{LEASE} 秒')
            expect(page.locator('#draftSafety')).to_contain_text(f'{MAX_SESSION//60} 分钟')
            expect(page.locator('#copySource')).to_be_enabled()
            assert page.evaluate('window.clipboardCalls.length===0')
            page.locator('#copySource').click()
            expect(page.locator('#notice')).to_contain_text('已复制原文')
            assert page.evaluate('window.clipboardCalls')==[TEXT]
            page.evaluate("""() => {
              navigator.clipboard.writeText=async()=>{throw new DOMException('fixture','NotAllowedError');};
            }""")
            page.locator('#copySource').click()
            expect(page.locator('#notice')).to_contain_text('手动复制')
            assert page.evaluate("document.activeElement.id==='source' && document.activeElement.selectionEnd===document.activeElement.value.length")
            assert page.evaluate('document.documentElement.scrollWidth<=innerWidth')
            print('Chinese 320px: both limits visible, copy only on click, blocked clipboard falls back to selection.',flush=True)
        ctx.set_offline(True)
        expect(page.locator('#live')).to_have_text('连接中断，正在重试')
        sleep(5)
        ctx.set_offline(False)
        assert_live(page)
        print('Chromium network outage for 5 seconds: original survived.',flush=True)
        wire=ctx.new_cdp_session(page)
        wire.send('Page.setWebLifecycleState',{'state':'frozen'})
        sleep(LEASE+2)
        with site.desk.lock:
            assert not site.desk.rooms,'real server expires a heartbeating task when renderer freezes'
        wire.send('Page.setWebLifecycleState',{'state':'active'})
        expect(page.locator('#entry')).to_be_visible(timeout=8500)
        expect(page.locator('#source')).to_have_value('')
        if args.baseline:
            expect(page.locator('#start')).to_have_text('继续')
            print('Baseline: after 20 seconds frozen the task cleared, owner login survived, but the only CTA was “继续”.',flush=True)
        else:
            expect(page.locator('#notice')).to_contain_text('原文已清空')
            expect(page.locator('#start')).to_have_text('开始新任务')
            expect(page.locator('#error')).to_be_hidden()
            print('Frozen renderer for 20 seconds: task ended, owner remains signed in, one-click new task.',flush=True)
        page.locator('#start').click()
        expect(page.locator('#source')).to_be_visible()
        page.locator('#source').fill(TEXT)
        with site.desk.lock:
            assert len(site.desk.rooms)==1
            room=next(iter(site.desk.rooms.values()))
            # Leave the normal lease and heartbeat clock in place; age the fixture room to 1198 seconds.
            # The expiry still occurs under the actual 1200-second production guard.
            room.born=site.desk.clock()-(MAX_SESSION-2)
        expect(page.locator('#entry')).to_be_visible(timeout=8500)
        expect(page.locator('#source')).to_have_value('')
        if args.baseline:
            expect(page.locator('#notice')).to_contain_text('服务端会在失联超时后清除会话')
            print('Baseline: 20-minute absolute expiry showed a disconnection notice despite the server already ending the task.',flush=True)
        else:
            expect(page.locator('#start')).to_have_text('开始新任务')
            expect(page.locator('#notice')).to_contain_text('本次任务已结束')
            print('Absolute 20-minute rule with aged fixture room: server-ended wording, not a disconnection claim.',flush=True)
            page.locator('#lang').click()
            expect(page.locator('#start')).to_have_text('Start a new task')
            page.locator('#start').click()
            expect(page.locator('#source')).to_be_visible()
            expect(page.locator('#draftSafety')).to_contain_text(f'{LEASE} seconds')
            expect(page.locator('#draftSafety')).to_contain_text(f'{MAX_SESSION//60} minutes')
            expect(page.locator('#copySource')).to_have_text('Copy original')
            expect(page.locator('#copySource')).to_be_disabled()
            page.locator('#source').fill(TEXT)
            ctx.clear_cookies(name=OWNER_COOKIE)
            expect(page.locator('#entry')).to_be_visible(timeout=8500)
            expect(page.locator('#source')).to_have_value('')
            expect(page.locator('#start')).to_have_text('Sign in with a passkey')
            expect(page.locator('#error')).to_contain_text('Sign in')
            assert page.evaluate('window.clipboardCalls')==[TEXT]
            assert page.evaluate('!localStorage.length && !sessionStorage.length')
            assert page.evaluate('document.documentElement.scrollWidth<=innerWidth')
            outsider=browser.new_context(ignore_https_errors=True,extra_http_headers={'X-Real-IP':'127.0.0.1'})
            response=outsider.request.post(site.origin+'/api/start',data={'invite':''},headers={'Origin':site.origin})
            assert response.status==401
            outsider.close()
            print('English 320px and missing auth cookie: clear task and ask for sign-in. No automatic clipboard or browser storage; anonymous rejected.',flush=True)
        assert not errors,errors
        ctx.close()
        browser.close()

if __name__=='__main__':
    main()

