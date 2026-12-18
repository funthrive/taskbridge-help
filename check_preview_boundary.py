"""Exercise the actual UI with synthetic data; the provider and billing gate are test doubles."""
import json
from urllib.parse import urlsplit
from playwright.sync_api import sync_playwright, expect
from assist import Desk
from check_web import visit, bounds, snap
from test_help import FakeModel, SampleGate

ORIGINAL='Synthetic source\n第二条虚构事项'
GOAL='SYNTHETIC-GOAL-ONLY'
DISCUSSION='SYNTHETIC-DISCUSSION-ONLY'
WORDS={
    'zh-CN': {'local':'预览会将原文发给本站，不会发给 AI。',
              'ai':'预览只把原文和要求发给本站；确认处理后才会发给 fixture.invalid。',
              'separate':'仅将本栏对话发送给 fixture.invalid，不含下方原文。',
              'deny':'本次处理未获放行', 'provider':'确认后将以下原文和要求发送给 fixture.invalid'},
    'en-US': {'local':'Review sends the original to this site, not to AI.',
              'ai':'Review sends the original and instructions only to this site. Confirming sends them to fixture.invalid.',
              'separate':'Only this discussion goes to fixture.invalid, not the source text below.',
              'deny':'Processing was not approved', 'provider':'Only the text and instructions below will go to fixture.invalid after confirmation'},
}

def observe(page):
    sent=[]
    def capture(request):
        action=urlsplit(request.url).path.removeprefix('/api/')
        if request.method=='POST' and action in ('plan','chat','process'):
            sent.append((action,request.post_data_json))
    page.on('request',capture)
    return sent

def start(page):
    page.locator('#start').click()
    expect(page.locator('#source')).to_be_visible()
    expect(page.locator('#preview')).to_have_attribute('aria-describedby','previewBoundary')

def before_preview(page, words):
    disclosure=page.locator('#previewBoundary')
    expect(disclosure).to_have_text(words)
    expect(disclosure).to_be_visible()
    assert disclosure.evaluate("""el => el.getBoundingClientRect().bottom <=
      document.getElementById('preview').getBoundingClientRect().top + 2""")
    bounds(page)

def local_flow(browser, locale):
    gate=SampleGate()
    with visit(browser,Desk(gate=gate),locale,320) as page:
        sent=observe(page)
        start(page)
        before_preview(page,WORDS[locale]['local'])
        expect(page.locator('#discussion')).to_be_hidden()
        page.locator('#source').fill(ORIGINAL)
        assert sent==[] and gate.calls==[]
        snap(page,'preview-boundary-local-'+locale)
        page.locator('#preview').click()
        expect(page.locator('#original')).to_have_text(ORIGINAL)
        assert sent==[('plan',{'text':ORIGINAL,'goal':'','mode':'checklist','locale':locale[:2]})] and not gate.calls
        page.locator('#confirm').click()
        expect(page.locator('#output')).to_contain_text('第二条虚构事项')
        assert [item[0] for item in sent]==['plan','process'] and gate.calls[0].mode=='checklist'
    print('PASS 320px',locale,'no-model: typing sends no task data; preview sends original to local site; confirm runs rules.',flush=True)

def ai_flow(browser, locale):
    order=[]
    class RecordingModel(FakeModel):
        def ask(self,prompts,job):
            order.append('model')
            return super().ask(prompts,job)
    class RecordingGate(SampleGate):
        def approve(self,ticket):
            order.append('gate')
            return super().approve(ticket)
    model=RecordingModel()
    gate=RecordingGate()
    with visit(browser,Desk(model=model,gate=gate),locale,320) as page:
        sent=observe(page)
        start(page)
        before_preview(page,WORDS[locale]['local']) # a rules task never sends its text to the configured AI
        page.locator('[data-mode=summary]').click()
        before_preview(page,WORDS[locale]['ai'])
        other='en-US' if locale=='zh-CN' else 'zh-CN'
        page.locator('#lang').click()
        before_preview(page,WORDS[other]['ai'])
        page.locator('#lang').click()
        before_preview(page,WORDS[locale]['ai'])
        expect(page.locator('#recipient')).to_have_text(WORDS[locale]['separate'])
        page.locator('#source').fill(ORIGINAL)
        page.locator('#goal').fill(GOAL)
        page.locator('#ask').fill(DISCUSSION)
        assert not sent and not model.sent and not order
        snap(page,'preview-boundary-configured-'+locale)
        page.locator('#talk').click()
        expect(page.locator('#chat')).to_contain_text('Synthetic response')
        assert sent==[('chat',{'text':DISCUSSION,'locale':locale[:2],'consent':True})] and order==['model']
        assert model.sent[0][-1]['content']==DISCUSSION and all(
            ORIGINAL not in row['content'] and GOAL not in row['content'] for row in model.sent[0])
        page.locator('#preview').click()
        expect(page.locator('#original')).to_have_text(ORIGINAL)
        expect(page.locator('#provider')).to_contain_text(WORDS[locale]['provider'])
        assert sent[-1]==('plan',{'text':ORIGINAL,'goal':GOAL,'mode':'summary','locale':locale[:2]})
        assert order==['model'] and len(model.sent)==1 and not gate.calls
        page.locator('#confirm').click()
        expect(page.locator('#output')).to_have_text('Synthetic response')
        assert [item[0] for item in sent]==['chat','plan','process']
        assert order==['model','gate','model'] and len(gate.calls)==1 and gate.calls[0].characters==len(ORIGINAL)
        assert json.loads(model.sent[1][-1]['content'])=={'source':ORIGINAL,'instructions':GOAL}
        assert all(DISCUSSION not in row['content'] for row in model.sent[1])
    print('PASS 320px',locale,'configured AI: mode/language update disclosure; discussion excludes original; gate precedes model processing.',flush=True)

def denial(browser):
    model=FakeModel()
    gate=SampleGate(False)
    with visit(browser,Desk(model=model,gate=gate),'en-US',320) as page:
        sent=observe(page)
        start(page)
        page.locator('[data-mode=rewrite]').click()
        before_preview(page,WORDS['en-US']['ai'])
        page.locator('#source').fill(ORIGINAL)
        page.locator('#preview').click()
        expect(page.locator('#original')).to_have_text(ORIGINAL)
        page.locator('#confirm').click()
        expect(page.locator('#error')).to_contain_text(WORDS['en-US']['deny'])
        assert [item[0] for item in sent]==['plan','process'] and len(gate.calls)==1 and model.sent==[]
    print('PASS denied processing does not send the previewed original to the model',flush=True)

if __name__=='__main__':
    with sync_playwright() as engine:
        browser=engine.chromium.launch(headless=True)
        for locale in WORDS:
            local_flow(browser,locale)
            ai_flow(browser,locale)
        denial(browser)
        print('PASS all requests remained within isolated loopback and no actual supplier was used.',flush=True)
        browser.close()
