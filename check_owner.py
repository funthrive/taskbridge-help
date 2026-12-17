"""Desktop Chromium web entry, WebAuthn virtual device, isolated HTTPS and synthetic text only."""
from contextlib import contextmanager
from datetime import datetime, timedelta, timezone
from pathlib import Path
from tempfile import TemporaryDirectory
from threading import Thread
from urllib.parse import urlsplit
import os
import ssl
import subprocess
import sys

from playwright.sync_api import sync_playwright, expect
from cryptography import x509
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import rsa
from cryptography.x509.oid import NameOID

from assist import Desk
from owner import OWNER_COOKIE, OwnerRegistry
from serve import Site

SYNTHETIC_ORIGIN='https://different.invalid'

def require(condition,case):
    if not condition:
        raise AssertionError(case)
    print('PASS',case,flush=True)

def tls_files(folder):
    private=rsa.generate_private_key(public_exponent=65537,key_size=2048)
    moment=datetime.now(timezone.utc)
    subject=x509.Name([x509.NameAttribute(NameOID.COMMON_NAME,'localhost')])
    cert=(x509.CertificateBuilder().subject_name(subject).issuer_name(subject)
        .public_key(private.public_key()).serial_number(x509.random_serial_number())
        .not_valid_before(moment-timedelta(hours=1)).not_valid_after(moment+timedelta(hours=1))
        .add_extension(x509.SubjectAlternativeName([x509.DNSName('localhost')]),critical=False)
        .sign(private,hashes.SHA256()))
    cert_path,key_path=folder/'cert.pem',folder/'fixture-key.pem'
    cert_path.write_bytes(cert.public_bytes(serialization.Encoding.PEM))
    key_path.write_bytes(private.private_bytes(serialization.Encoding.PEM,
        serialization.PrivateFormat.PKCS8,serialization.NoEncryption()))
    return cert_path,key_path

@contextmanager
def site_at(folder,migration=False):
    registry=OwnerRegistry(folder/'owner',initialize=True)
    desk=Desk(access='fixture-existing-invite-only' if migration else '')
    with Site(public='owner-fixture.example',desk=desk,owner_registry=registry,owner_migration=migration) as site:
        # Local TLS fixture uses only an ephemeral localhost port; production accepts only
        # the dedicated configured HTTPS hostname and receives the original TLS Host from its proxy.
        site.authority='localhost:'+str(site.server_port)
        site.owner.rp='localhost'
        site.origin='https://'+site.authority
        site.owner.origin=site.origin
        cert,key=tls_files(folder)
        tls=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
        tls.load_cert_chain(cert,key)
        site.socket=tls.wrap_socket(site.socket,server_side=True)
        thread=Thread(target=site.serve_forever,daemon=True)
        thread.start()
        try:
            yield site,registry
        finally:
            site.shutdown()
            thread.join(3)

def context_for(browser,site,locale,width):
    ctx=browser.new_context(ignore_https_errors=True,locale=locale,
        viewport={'width':width,'height':810},service_workers='block',reduced_motion='reduce',
        extra_http_headers={'X-Real-IP':'127.0.0.1'})
    errors=[]
    def only_fixture(route):
        if urlsplit(route.request.url).netloc==site.authority:
            route.continue_()
        else:
            errors.append('unexpected origin')
            route.abort()
    ctx.route('**/*',only_fixture)
    page=ctx.new_page();page.set_default_timeout(7000)
    page.on('pageerror',lambda error:errors.append(str(error)))
    cdp=ctx.new_cdp_session(page)
    cdp.send('WebAuthn.enable')
    cdp.send('WebAuthn.addVirtualAuthenticator',{'options':{
        'protocol':'ctap2','ctap2Version':'ctap2_1','transport':'internal','hasResidentKey':True,
        'hasUserVerification':True,'isUserVerified':True,'automaticPresenceSimulation':True,
    }})
    sent={}
    def capture(req):
        if req.method=='POST':
            sent[urlsplit(req.url).path]=(req.post_data_json,req.all_headers())
    page.on('request',capture)
    return ctx,page,sent,errors

def main():
    with TemporaryDirectory(prefix='owner-passkey-fixture-',dir=Path.cwd()) as name, site_at(Path(name)) as (site,registry), sync_playwright() as pw:
        browser=pw.chromium.launch(headless=True)
        zh,page,sent,errors=context_for(browser,site,'zh-CN',320)
        origin=site.origin
        def post(ctx,route,body,*,request_origin=origin,bearer='',cookie=None):
            headers={'Origin':request_origin,'X-Real-IP':'127.0.0.1'}
            if bearer:
                headers['Authorization']='Bearer '+bearer
            if cookie is not None:
                headers['Cookie']=cookie
            return ctx.request.post(origin+'/api/'+route,data=body,headers=headers)
        def sign_in(p):
            p.locator('#start').click()
            expect(p.locator('#source')).to_be_visible()
        def owner_cookie(ctx,which=OWNER_COOKIE):
            return next((row for row in ctx.cookies() if row['name']==which),None)
        def task(p):
            p.locator('#source').fill('Sample line one\nSample line two')
            p.locator('#preview').click()
            p.locator('#confirm').click()
            expect(p.locator('#output')).to_contain_text('Sample line two')
        def admin(command,*args):
            run=subprocess.run([sys.executable,'owner.py','--state',str(registry.path.parent),command,*args],
                               text=True,encoding='utf-8',capture_output=True,check=True)
            return run.stdout.strip()
        site_path=origin+'/'
        page.goto(site_path)
        expect(page.locator('#start')).to_have_text('用通行密钥登录')
        expect(page.locator('#invite')).to_be_hidden()
        require(not page.evaluate('location.hash') and page.evaluate('isSecureContext'), 'secure Chinese entry, no code field')
        require(post(zh,'start',{'invite':''}).status==401,'anonymous task startup rejected')
        require(post(zh,'start',{'invite':''},cookie=OWNER_COOKIE+'='+'z'*43).status==401,'forged cookie rejected')
        require(post(zh,'owner/register',{'grant':'a'*43}).status==403,'no self-enrollment without administrator grant')
        require(post(zh,'owner/login',{},request_origin=SYNTHETIC_ORIGIN).status==403,'cross-origin POST rejected before challenge')
        first=admin('issue','owner-fixture.example').split('#enroll=',1)[1]
        require(len(first)==43,'administrator CLI generated scoped ephemeral enrollment')
        page.goto(site_path+'#enroll='+first)
        # The new tab-like navigation runs the fragment sanitizer before doing anything else.
        page.reload()
        expect(page.locator('#start')).to_have_text('添加通行密钥')
        require(not page.evaluate('location.hash'),'enrollment fragment discarded before any subsequent request')
        sign_in(page)
        require(len(registry.entries())==1 and registry.grant(first)==b'','first enrollment persisted once and grant consumed')
        active=owner_cookie(zh)
        require(active and active['secure'] and active['httpOnly'] and active['sameSite']=='Strict'
                and active['domain']=='localhost' and active['path']=='/','owner login cookie is site-only, secure and HttpOnly')
        signed_request,received=sent['/api/owner/register-finish']
        require(post(zh,'owner/register-finish',signed_request,cookie=received.get('cookie','')).status==401,
                'registration assertion replay denied even with the original ceremony cookie')
        first_id=registry.entries()[0][0]
        task(page)
        saved_bearer=sent['/api/process'][1]['authorization'][7:]
        require(page.evaluate('document.documentElement.scrollWidth<=innerWidth'),'Chinese 320px task and header fit')
        browser_visitor=browser.new_context(ignore_https_errors=True)
        require(post(browser_visitor,'pulse',{},bearer=saved_bearer).status==401,'task bearer alone cannot activate a room')
        page.locator('#signOut').click()
        expect(page.locator('#start')).to_have_text('用通行密钥登录')
        require(owner_cookie(zh) is None,'explicit sign-out clears the browser credential')
        require(post(zh,'pulse',{},bearer=saved_bearer,cookie=OWNER_COOKIE+'='+active['value']).status==401
                and not site.desk.rooms,'sign-out cancels server-side work and invalidates captured synthetic cookie')
        sign_in(page)
        signed_request,received=sent['/api/owner/login-finish']
        require(post(zh,'owner/login-finish',signed_request,cookie=received.get('cookie','')).status==401,
                'login assertion replay denied')
        require(page.locator('#invite').is_hidden(),'repeat login does not ask for a code')
        backup=admin('issue','owner-fixture.example').split('#enroll=',1)[1]
        en,second,en_sent,en_errors=context_for(browser,site,'en-US',1440)
        second.goto(site_path+'#enroll='+backup)
        expect(second.locator('#start')).to_have_text('Add a passkey')
        sign_in(second)
        require(len(registry.entries())==2 and registry.grant(backup)==b'','independent backup credential verified and enrolled')
        task(second)
        require(second.evaluate('document.documentElement.scrollWidth<=innerWidth'),'English desktop layout fits')
        require(post(zh,'pulse',{},bearer=en_sent['/api/process'][1]['authorization'][7:]).status==401,
                'even another authenticated browser cannot use a foreign task bearer')
        active=owner_cookie(zh)
        fresh_bearer=sent.get('/api/pulse',sent['/api/process'])[1]['authorization'][7:]
        admin('revoke',first_id)
        require(len(registry.entries())==1 and post(zh,'pulse',{},bearer=fresh_bearer,
               cookie=OWNER_COOKIE+'='+active['value']).status==401,'revoked credential immediately loses its existing authorization')
        second.locator('#signOut').click()
        expect(second.locator('#start')).to_have_text('Sign in with a passkey')
        sign_in(second)
        require(len(registry.entries())==1 and second.locator('#source').is_visible(),'backup can sign in after primary is revoked')
        # Credible wrong-origin / unsigned request checks use synthetic local browser data only.
        require(post(en,'owner/logout',{},request_origin=SYNTHETIC_ORIGIN).status==403 and
                owner_cookie(en) is not None,'cross-origin sign-out denied')
        require(post(en,'link',{'mode':'rename','confirm':True}).status==503,
                'owner browser-only release cannot initiate local-tool or remote sessions')
        require(site.desk.model is None and not errors and not en_errors and
                not page.evaluate('localStorage.length || sessionStorage.length'),
                'no model, external browser requests, page exceptions, or persistent browser web storage')
        browser_visitor.close()
        en.close()
        zh.close()
        browser.close()

def migration():
    with TemporaryDirectory(prefix='owner-migration-fixture-',dir=Path.cwd()) as name, site_at(Path(name),True) as (site,registry), sync_playwright() as pw:
        browser=pw.chromium.launch(headless=True)
        ctx,page,sent,errors=context_for(browser,site,'en-US',390)
        page.goto(site.origin+'/')
        expect(page.locator('#start')).to_have_text('Sign in with a passkey')
        expect(page.locator('#invite')).to_be_hidden()
        page.locator('#ownerFallback').click()
        expect(page.locator('#invite')).to_be_visible()
        page.locator('#invite').fill('fixture-existing-invite-only')
        page.locator('#start').click()
        expect(page.locator('#source')).to_be_visible()
        page.locator('#end').click()
        expect(page.locator('#start')).to_have_text('Sign in with a passkey')
        require(page.locator('#invite').is_hidden(),'migration keeps the existing invite as a secondary option only')
        fresh,device,_,other_errors=context_for(browser,site,'en-US',390)
        device.goto(site.origin+'/#enroll='+registry.issue())
        expect(device.locator('#start')).to_have_text('Add a passkey')
        device.locator('#start').click()
        expect(device.locator('#source')).to_be_visible()
        device.locator('#signOut').click()
        expect(device.locator('#start')).to_have_text('Sign in with a passkey')
        device.locator('#start').click()
        expect(device.locator('#source')).to_be_visible()
        require(not errors and not other_errors and device.locator('#invite').is_hidden(),
                'enrollment and return login bypass the preserved legacy invite in migration mode')
        fresh.close()
        ctx.close()
        browser.close()

if __name__=='__main__':
    main()
    migration()

