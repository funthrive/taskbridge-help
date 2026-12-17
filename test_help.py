"""Synthetic clients only; neither network providers nor customer accounts."""
from concurrent.futures import ThreadPoolExecutor
from contextlib import closing, contextmanager
from hashlib import sha256
from http.client import HTTPConnection
from pathlib import Path
from socket import socket
from tempfile import TemporaryDirectory
from threading import Event, Thread
from unittest.mock import patch
import json
import os
import shutil
import subprocess
import sys
import unittest

from assist import ApprovedChat, ProviderConnection, Desk, Refusal, UnavailableGate, config_model
from serve import Site


@contextmanager
def service(desk,public=None,package=None):
    with Site(desk=desk,public=public,package=package) as app:
        thread=Thread(target=app.serve_forever,kwargs={'poll_interval':0.025})
        thread.start()
        try:
            yield app
        finally:
            app.shutdown()
            thread.join(2)


@contextmanager
def startup_release():
    # Copy only source into a synthetic release. Do not use any real deployment or binary.
    source=Path(__file__).resolve().parent
    with TemporaryDirectory(prefix='taskbridge-startup-') as name:
        root=Path(name)
        for file in ['assist.py','serve.py','owner.py']:
            shutil.copyfile(source/file,root/file)
        shutil.copytree(source/'web',root/'web')
        (root/'windows').mkdir()
        yield root


def startup_process(root,expected=None,args=()):
    env={k:v for k,v in os.environ.items() if not k.upper().startswith('RB_HELP_')}
    if expected is not None:
        env['RB_HELP_TOOL_SHA256']=expected
    return ([sys.executable,'-X','utf8','-B','-u',str(root/'serve.py'),*args],
            dict(cwd=root,env=env,encoding='utf-8',errors='strict',
                 creationflags=getattr(subprocess,'CREATE_NO_WINDOW',0)))


def record(mode='checklist',text='会议室\n\n场地   \n 住宿'):
    return dict(mode=mode,text=text,goal='',locale='zh')


class FakeModel:
    label='fixture.invalid'
    def __init__(self,output='Synthetic response',hold=False):
        self.output=output
        self.sent=[]
        self.enter=Event()
        self.go=Event()
        if not hold:
            self.go.set()

    def ask(self,prompts,job):
        self.sent.append(prompts)
        self.enter.set()
        self.go.wait(4)
        job.check()
        if isinstance(self.output,Exception):
            raise self.output
        return self.output


class SampleGate:
    def __init__(self,answer=True):
        self.calls=[]
        self.answer=answer
    def approve(self,ticket):
        self.calls.append(ticket)
        if isinstance(self.answer,Exception):
            raise self.answer
        return self.answer


class HTTPTests(unittest.TestCase):
    def setUp(self):
        self.desk=Desk()
        self.app=self.enterContext(service(self.desk))

    def call(self,action,body=None,token='',status=200,*,app=None,modify=None):
        site=app or self.app
        path='/api/'+action
        headers={'Content-Type':'application/json','Host':site.authority,'Origin':site.origin}
        if token:
            headers['Authorization']='Bearer '+token
        headers.update(modify or {})
        raw=json.dumps(body or {}).encode('utf8')
        with closing(HTTPConnection('127.0.0.1',site.server_port,timeout=3)) as conn:
            # Send headers/data as one write, including the intentional pre-body rejections.
            packet=('POST '+path+' HTTP/1.1\r\n'+''.join(k+': '+v+'\r\n' for k,v in headers.items())
                    +'Content-Length: '+str(len(raw))+'\r\nConnection: close\r\n\r\n').encode()+raw
            conn.connect();conn.sock.sendall(packet)
            response=conn.response_class(conn.sock)
            response.begin()
            self.assertEqual(response.status,status)
            self.assertEqual(response.getheader('Cache-Control'),'no-store')
            self.assertIn("connect-src 'self'",response.getheader('Content-Security-Policy'))
            data=json.load(response)
            response.close()
            return data

    def start(self):
        return self.call('start',{'invite':''})['session']

    def test_admission_and_origin(self):
        with self.assertRaises(ValueError):
            Site(public="support.example.com")
        with service(Desk(access='non-secret-fixture-code-2026'),public="support.example.com") as app:
            proxy={'X-Real-IP':'192.0.2.25'}
            self.call('start',{'invite':'wrong'},status=401,app=app,modify=proxy)
            self.call('start',{'invite':'non-secret-fixture-code-2026'},status=403,app=app)
            self.call('start',{'invite':'non-secret-fixture-code-2026'},app=app,modify=proxy)
        self.call('start',{'invite':''},status=403,modify={'Origin':'https://invalid.example'})
        self.call('start',{'invite':''},status=421,modify={'Host':'wrong.invalid'})
        self.call('plan',record(),status=401)
        self.call('process',{},'a'*43,status=401)
        self.call('command',{},status=404)
        self.call('upload',{},status=404)
        self.call('start',{'invite':'','endpoint':'not-allowed'},status=400)

    def packed(self,desk=None):
        return self.enterContext(service(desk or self.desk,package=b'synthetic-bytes'))

    def test_device_scope_single_use_lease(self):
        self.desk.gate=SampleGate()
        token=self.start()
        app=self.packed()
        req=dict(mode='rename',confirm=True)
        self.call('link',req,token,503)
        self.call('link',req,status=401,app=app)
        self.call('tool',status=401,app=app)
        self.call('link',dict(mode='translate',confirm=True),token,400,app=app)
        self.call('link',dict(mode='rename',confirm=False),token,409,app=app)
        self.assertFalse(self.desk.gate.calls)
        code=self.call('link',req,token,app=app)['code']
        self.assertEqual(len(self.desk.gate.calls),1)
        self.assertTrue(self.call('pulse',{},token)['pending'])
        self.call('plan',record(),token,409)
        self.call('claim',dict(code=code,mode='empty'),status=401)
        self.call('claim',dict(code=code,mode='rename',path='forbidden'),status=400)
        claim=dict(code=code,mode='rename')
        device=self.call('claim',claim)['device']
        self.call('claim',claim,status=401)
        self.assertTrue(self.call('pulse',{},token)['paired'])
        self.assertEqual(self.call('live',{},device),{'live':True})
        self.call('live',{'path':'forbidden'},device,400)
        self.call('live',{},token,401)
        self.call('pulse',{},device,401)
        self.call('tool',{},device,401,app=app)
        self.call('detach',{},device)
        self.call('live',{},device,401)
        self.assertFalse(self.call('pulse',{},token)['paired'])
        self.call('plan',record(),token)

    def test_device_expiry_withdrawal_and_access_gate(self):
        now=[10.]
        self.desk.clock=lambda: now[0]
        app=self.packed()
        token=self.start()
        req=dict(mode='empty',confirm=True)
        for answer,status in [(False,403),(TimeoutError(),503),(1,403)]:
            self.desk.gate=SampleGate(answer)
            self.call('link',req,token,status,app=app)
            self.assertFalse(self.call('pulse',{},token)['pending'])
        self.desk.gate=SampleGate()
        code=self.call('link',req,token,app=app)['code']
        for _ in range(9):
            now[0]+=10
            self.call('pulse',{},token)
        self.call('claim',dict(code=code,mode='empty'),status=401)
        for action in ('withdraw','end','timeout'):
            token=self.start()
            code=self.call('link',req,token,app=app)['code']
            device=self.call('claim',dict(code=code,mode='empty'))['device']
            if action=='timeout':
                now[0]+=self.desk.lease
            else:
                self.call(action,{},token)
            self.call('live',{},device,401)

    def test_concurrent_withdrawal_during_link_approval(self):
        entered,go=Event(),Event()
        class Hold:
            def approve(self,_):
                entered.set()
                return go.wait(3)
        self.desk.gate=Hold()
        app=self.packed()
        token=self.start()
        with ThreadPoolExecutor(1) as pool:
            reply=pool.submit(self.call,'link',dict(mode='rename',confirm=True),token,409,app=app)
            self.assertTrue(entered.wait(1))
            try:
                self.call('withdraw',{},token)
            finally:
                go.set()
            self.assertEqual(reply.result()['error'],'cancelled')
        self.assertFalse(self.call('pulse',{},token)['pending'])

    def test_lost_device_is_unlinked_while_browser_remains(self):
        now=[100.]
        self.desk.clock=lambda: now[0]
        app=self.packed()
        token=self.start()
        req=dict(mode='rename',confirm=True)
        code=self.call('link',req,token,app=app)['code']
        device=self.call('claim',dict(code=code,mode='rename'))['device']
        now[0]+=13
        self.assertFalse(self.call('pulse',{},token)['paired'])
        self.call('live',{},device,401)
        self.call('link',req,token,app=app)

    def test_prepare_has_no_countdown_and_renew_needs_no_download(self):
        now=[400.]
        self.desk.clock=lambda: now[0]
        self.desk.gate=SampleGate()
        app=self.packed()
        token=self.start()
        def advance(seconds):
            for _ in range(seconds):
                now[0]+=1
                if _%10==0:
                    self.call('pulse',{},token)

        advance(100)
        self.assertFalse(self.call('pulse',{},token)['pending'])
        self.assertFalse(self.desk.gate.calls)
        req=dict(mode='rename',confirm=True)
        first=self.call('link',req,token,app=app)
        self.assertEqual(first['seconds'],90)
        # Copying or pasting never claims the code.
        advance(90)
        self.call('claim',dict(code=first['code'],mode='rename'),status=401)
        retry=self.call('link',req,token,app=app)
        self.assertNotEqual(retry['code'],first['code'])
        self.assertEqual(retry['seconds'],90)
        device=self.call('claim',dict(code=retry['code'],mode='rename'))['device']
        self.assertTrue(self.call('live',{},device)['live'])
        self.assertEqual(len(self.desk.gate.calls),2)
        self.call('end',{},token)
        self.call('live',{},device,401)

    def test_pair_attempts_limited(self):
        for _ in range(10):
            self.call('claim',dict(code='A'*20,mode='rename'),status=401)
        self.call('claim',dict(code='A'*20,mode='rename'),status=429)

    def test_rate_cap(self):
        for index in range(8):
            self.start()
        self.call('start',{'invite':''},status=429)
        self.assertEqual(len(self.desk.rooms),8)

    def test_no_model_paths_and_formatting(self):
        token=self.start()
        self.assertEqual(self.desk.info()['provider'],'')
        self.call('chat',dict(text='hi',locale='zh',consent=True),token,503)
        self.call('plan',record('summary'),token,503)
        for mode,desired in [('checklist','☐ 会议室\n☐ 场地\n☐ 住宿'),('paragraphs','会议室\n\n场地\n\n住宿')]:
            preview=self.call('plan',record(mode),token)
            self.assertFalse(preview['paid'])
            self.assertEqual(preview['provider'],'')
            self.call('process',dict(id=preview['id'],confirm=False),token,409)
            answer=self.call('process',dict(id=preview['id'],confirm=True),token)
            self.assertEqual(answer['text'],desired)
            self.call('process',dict(id=preview['id'],confirm=True),token,409)
        self.call('end',{},token)
        self.assertFalse(self.desk.rooms)
        self.call('pulse',{},token,401)

    def test_bad_inputs(self):
        token=self.start()
        for value in ['',None,'  ','abc\x00def','\ud800','a'*8001,[]]:
            self.call('plan',record(text=value),token,400)
        self.call('plan',record('run'),token,400)
        self.call('plan',{**record(),'goal':'arbitrary'},token,400)
        self.call('plan',{**record(),'path':'.'},token,400)

    def test_isolation_and_stale_confirmation(self):
        a,b=self.start(),self.start()
        x=self.call('plan',record(),a)
        cmd={'id':x['id'],'confirm':True}
        self.call('process',cmd,b,409)
        self.call('plan',record('paragraphs'),a)
        self.call('process',cmd,a,409)
        y=self.call('plan',record(),b)
        self.call('withdraw',{},b)
        self.call('process',dict(id=y['id'],confirm=True),b,409)
        self.assertEqual(sum(r.plan is not None for r in self.desk.rooms.values()),1)

    def test_chat_consent_and_confirmation_isolation(self):
        model=self.desk.model=FakeModel()
        gate=self.desk.gate=SampleGate()
        token=self.start()
        request=dict(text='discussion only',locale='en',consent=False)
        self.call('chat',request,token,409)
        self.assertEqual(model.sent,[])
        self.call('chat',{**request,'consent':True},token)
        self.assertEqual(len(model.sent),1)
        p=self.call('plan',{**record('rewrite','private source'),'goal':'summary goal'},token)
        self.assertEqual(gate.calls,[])
        self.assertEqual(len(model.sent),1)
        self.assertNotIn('private source',repr(model.sent))
        self.call('process',dict(id=p['id'],confirm=True),token)
        self.assertEqual(len(gate.calls),1)
        self.assertEqual(set(vars(gate.calls[0])),{'id','mode','characters'})
        self.assertNotIn('private source',repr(gate.calls[0]))
        self.assertIn('private source',repr(model.sent[1]))
        self.assertNotIn('discussion only',repr(model.sent[1]))
        room=next(iter(self.desk.rooms.values()))
        self.assertFalse(room.chat)
        self.assertIsNone(room.plan)
        self.assertIsNone(room.work)

    def test_gate_reject_timeout_and_bad_return_do_not_invoke_model(self):
        self.desk.model=FakeModel()
        token=self.start()
        for gate,status in [(SampleGate(False),403),(SampleGate(1),403),(SampleGate(TimeoutError()),503),(UnavailableGate(),503)]:
            self.desk.gate=gate
            p=self.call('plan',record('summary'),token)
            request=dict(id=p['id'],confirm=True)
            self.call('process',request,token,status)
            self.call('process',request,token,409)
        self.assertFalse(self.desk.model.sent)

    def test_provider_errors_are_not_disclosed(self):
        self.desk.model=FakeModel(RuntimeError('example secret value'))
        token=self.start()
        p=self.call('plan',record('summary'),token)
        res=self.call('process',dict(id=p['id'],confirm=True),token,502)
        self.assertEqual(res,{'error':'ai_unavailable'})
        self.desk.model=FakeModel('   ')
        p=self.call('plan',record('rewrite'),token)
        self.call('process',dict(id=p['id'],confirm=True),token,502)

    def test_withdrawal_during_process_disposes_late_reply(self):
        model=self.desk.model=FakeModel(hold=True)
        token=self.start()
        p=self.call('plan',record('summary'),token)
        req=dict(id=p['id'],confirm=True)
        with ThreadPoolExecutor(max_workers=1) as pool:
            future=pool.submit(self.call,'process',req,token,409)
            self.assertTrue(model.enter.wait(2))
            self.call('process',req,token,409)
            self.call('withdraw',{},token)
            fresh=self.call('plan',record('paragraphs'),token)
            model.go.set()
            self.assertEqual(future.result(),{'error':'cancelled'})
            self.assertEqual(len(model.sent),1)
            self.assertTrue(self.call('process',dict(id=fresh['id'],confirm=True),token)['text'])

    def test_expiry_during_processing(self):
        now=[0]
        self.desk.clock=lambda:now[0]
        model=self.desk.model=FakeModel(hold=True)
        token=self.start()
        p=self.call('plan',record('summary'),token)
        with ThreadPoolExecutor(max_workers=1) as pool:
            future=pool.submit(self.call,'process',dict(id=p['id'],confirm=True),token,409)
            self.assertTrue(model.enter.wait(2))
            now[0]=18
            self.desk.expire()
            model.go.set()
            self.assertEqual(future.result(),{'error':'cancelled'})
            self.assertFalse(self.desk.rooms)
            self.call('pulse',{},token,401)


class StartupTests(unittest.TestCase):
    payload=b'Synthetic bytes; not an executable.'

    def setUp(self):
        self.release=self.enterContext(startup_release())
        self.file=self.release/'windows'/'TaskBridge-Local.exe'
        self.expected=sha256(self.payload).hexdigest()

    def launch(self, expected=None, *args):
        command,kwargs=startup_process(self.release,expected,args)
        return subprocess.run(command,**kwargs,capture_output=True,timeout=8)

    def reject(self,result,reason):
        self.assertEqual(result.returncode,2,result.stderr)
        self.assertIn(reason,result.stderr)
        self.assertEqual(result.stdout,'')  # Never announces a listening server.
        self.assertNotIn(str(self.release),result.stderr)
        self.assertNotIn(self.expected,result.stderr)
        self.assertNotIn('Traceback',result.stderr)

    def test_real_launcher_requires_readable_correct_package_when_enabled(self):
        self.reject(self.launch(self.expected),'windows/TaskBridge-Local.exe is missing')
        self.file.mkdir()  # Existing path is not a readable package.
        self.reject(self.launch(self.expected),'windows/TaskBridge-Local.exe could not be read')
        self.file.rmdir()
        self.file.touch()
        self.reject(self.launch(self.expected),'windows/TaskBridge-Local.exe is empty')
        self.file.write_bytes(b'A different release')
        self.reject(self.launch(self.expected),'SHA-256 does not match RB_HELP_TOOL_SHA256')
        self.reject(self.launch(self.expected,'--check-config'),'SHA-256 does not match RB_HELP_TOOL_SHA256')

    def test_bad_hash_is_diagnosed_without_echoing_environment_values(self):
        fake='DO-NOT-ECHO-synthetic-invalid-setting'
        for bad in [fake,'F'*64,'f'*63,' '*64,'f'*64+'\n']:
            with self.subTest(bad=bad):
                error=self.launch(bad)
                self.reject(error,'RB_HELP_TOOL_SHA256 must be 64 lowercase hexadecimal')
                self.assertNotIn(bad.strip() or fake,error.stderr)

    def test_preflight_distinguishes_disabled_from_matching_final_bytes(self):
        for value in (None,''):
            for stray in (False,True):
                with self.subTest(value=value,stray=stray):
                    if stray:
                        self.file.write_bytes(b'Not suitable for distribution')
                    else:
                        self.file.unlink(missing_ok=True)
                    checked=self.launch(value,'--check-config')
                    self.assertEqual(checked.returncode,0,checked.stderr)
                    self.assertIn('browser-only, no Windows package',checked.stdout)
                    self.assertNotIn('http://',checked.stdout)
        self.file.write_bytes(self.payload)
        checked=self.launch(self.expected,'--check-config')
        self.assertEqual(checked.returncode,0,checked.stderr)
        self.assertIn('Windows package SHA-256 matches',checked.stdout)
        self.assertNotIn(self.expected,checked.stdout)
        self.assertNotIn('http://',checked.stdout)

    def test_preflight_does_not_bind_the_port(self):
        with closing(socket()) as held:
            held.bind(('127.0.0.1',0))
            held.listen(1)
            checked=self.launch(None,'--check-config','--port',str(held.getsockname()[1]))
        self.assertEqual(checked.returncode,0,checked.stderr)
        self.assertIn('browser-only',checked.stdout)

    def test_preflight_does_not_bypass_launch_configuration(self):
        self.reject(self.launch(None,'--check-config','--public-host','https://bad.example'),'dedicated public hostname')
        self.reject(self.launch(None,'--check-config','--public-host','support.example.com'),'private admission code')
        self.reject(self.launch(None,'--check-config','--port','70000'),'loopback port')


class ProviderTests(unittest.TestCase):
    def test_provider_refuses_nonpublic_before_open(self):
        for ip in ['10.5.1.2','127.0.0.1','fd00::23','::1','169.254.100.22','224.0.0.1','ff00::1']:
            with patch('socket.getaddrinfo',return_value=[(0,0,0,'',(ip,443))]), \
                 patch('socket.create_connection') as dial:
                with self.assertRaises(OSError):
                    ProviderConnection('model.example.com',timeout=1).connect()
                dial.assert_not_called()

    def test_tls_name_stays_bound_to_vetted_address(self):
        with patch('socket.getaddrinfo',return_value=[(0,0,0,'',('8.8.4.4',443))]), \
             patch('socket.create_connection') as dial, \
             patch('ssl.SSLContext.wrap_socket') as wrap:
            dial.return_value.getpeername.return_value=('8.8.4.4',443)
            c=ProviderConnection('model.example.com',timeout=3)
            c.connect()
            dial.assert_called_once_with(('8.8.4.4',443),3)
            wrap.assert_called_once_with(dial.return_value,server_hostname='model.example.com')


    def test_requires_dedicated_opt_in(self):
        with patch.dict(os.environ,{'RB_HELP_MODEL_APPROVAL':'off'}):
            self.assertIsNone(config_model())

    def test_approved_host_and_tls_are_fixed(self):
        for url in ['http://example.com/v1/chat/completions','https://university.internal/v1/chat/completions',
                    'https://127.0.0.1/v1/chat/completions','https://example.com/v1/chat/completions?x',
                    'https://another.example.com/v1/chat/completions','https://example.com/missing']:
            with self.assertRaises(ValueError):
                ApprovedChat(url,'synthetic','unused','example.com')


if __name__=='__main__':
    unittest.main()
