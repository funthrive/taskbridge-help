"""Remote Bridge Help. Single process, loopback only, fronted by a trusted HTTPS virtual host."""
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from ipaddress import ip_address
from pathlib import Path
from threading import BoundedSemaphore, Event, Thread
import argparse
import json
import os
import re
from hashlib import sha256

from assist import Desk, Refusal, UnavailableGate, config_model, require

def public_name(value):
    if not isinstance(value,str) or len(value)>253 or not re.fullmatch(
            r'(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z](?:[a-z0-9-]{0,61}[a-z0-9])?',
            value):
        raise ValueError('Set a dedicated public hostname, without a scheme, port or path.')
    return value

WEB = Path(__file__).resolve().parent / 'web'
ASSETS = {'/': ('index.html','text/html'), '/style.css': ('style.css','text/css'),
          '/main.js': ('main.js','text/javascript'), '/files.js': ('files.js','text/javascript'), '/icon.svg': ('icon.svg','image/svg+xml')}
ROUTES = {'/api/'+n:n for n in ('start','pulse','chat','plan','process','withdraw','end','link','claim','live','detach','tool')}
CSP = ("default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self'; "
       "connect-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'")


class Handler(BaseHTTPRequestHandler):
    server_version = 'TaskBridge'
    sys_version = ''

    def log_message(self, *args):
        pass

    def reply(self, status, data, mime='application/json'):
        raw = data if isinstance(data,bytes) else json.dumps(data,ensure_ascii=False).encode()
        try:
            self.send_response(status)
            for key,value in (
                ('Content-Type',mime if mime=='application/octet-stream' else mime+'; charset=utf-8'),('Content-Length',str(len(raw))),
                ('Cache-Control','no-store'),('Content-Security-Policy',CSP),
                ('Permissions-Policy','camera=(), microphone=(), display-capture=(), geolocation=()'),
                ('Referrer-Policy','no-referrer'),('X-Frame-Options','DENY'),
                ('X-Content-Type-Options','nosniff'),('Cross-Origin-Resource-Policy','same-origin')):
                self.send_header(key,value)
            if mime=='application/octet-stream':
                self.send_header('Content-Disposition','attachment; filename="TaskBridge-Local.exe"')
            if status==429:
                self.send_header('Retry-After','60')
            self.end_headers()
            self.wfile.write(raw)
        except OSError:
            pass

    def guarded(self, post):
        require(self.headers.get_all('Host') == [self.server.authority], 'wrong_host',421)
        if not post:
            if self.path=='/api/info':
                return self.reply(200,{**self.server.desk.info(),'tool':self.server.checksum})
            require(self.path in ASSETS, 'missing',404)
            name,mime=ASSETS[self.path]
            return self.reply(200,(WEB/name).read_bytes(),mime)
        require(self.headers.get_all('Origin') == [self.server.origin], 'wrong_origin',403)
        require(self.path in ROUTES, 'missing',404)
        require(not self.headers.get_all('Transfer-Encoding') and
                len(self.headers.get_all('Content-Type',[]))==1 and
                self.headers.get_content_type()=='application/json')
        lengths=self.headers.get_all('Content-Length',[])
        require(len(lengths)==1 and re.fullmatch(r'[0-9]{1,7}',lengths[0]))
        n=int(lengths[0])
        require(1<=n<=65536,'too_large',413)
        try:
            body=json.loads(self.rfile.read(n).decode('utf8'))
            require(isinstance(body,dict))
        except (ValueError,RecursionError):
            raise Refusal(400,'invalid') from None
        token=''
        auth=self.headers.get_all('Authorization',[])
        if len(auth)==1 and auth[0].startswith('Bearer '):
            token=auth[0][7:]
        client='loopback'
        if self.server.public:
            real=self.headers.get_all('X-Real-IP',[])
            require(len(real)==1, 'wrong_proxy',403)
            try:
                client=str(ip_address(real[0]))
            except ValueError:
                raise Refusal(403,'wrong_proxy') from None
        if self.path=='/api/link':
            require(self.server.tool is not None,'tool_missing',503)
        reply=self.server.desk.request(ROUTES[self.path],body,token,client)
        if self.path=='/api/tool':
            require(self.server.tool is not None,'tool_missing',503)
            return self.reply(200,self.server.tool,'application/octet-stream')
        if self.path=='/api/start':
            reply['tool']=self.server.checksum
        return self.reply(200,reply)

    def handle_route(self, post):
        try:
            self.guarded(post)
        except Refusal as e:
            self.reply(e.status,{'error':e.code})
        except Exception:
            self.reply(503,{'error':'unavailable'})

    def do_GET(self):
        self.handle_route(False)

    def do_POST(self):
        self.handle_route(True)


class Site(ThreadingHTTPServer):
    daemon_threads=True
    request_queue_size=48

    def __init__(self, port=0, *, desk=None, public=None, package=None):
        self.desk=desk or Desk()
        if public and not self.desk.access:
            raise ValueError('A private admission code is required for the public hostname.')
        self.public=bool(public_name(public)) if public else False
        self.tool=package
        self.checksum=sha256(package).hexdigest() if package else ''
        self.slots=BoundedSemaphore(32)
        self.stop_event=Event()
        super().__init__(('127.0.0.1',port),Handler)
        self.authority=public if self.public else '127.0.0.1:'+str(self.server_port)
        self.origin=('https://' if self.public else 'http://')+self.authority
        self.watch=Thread(target=self.expire,daemon=True)
        self.watch.start()

    def expire(self):
        while not self.stop_event.wait(0.5):
            self.desk.expire()

    def process_request(self, request, client_address):
        if not self.slots.acquire(blocking=False):
            self.shutdown_request(request)
            return
        request.settimeout(6)
        try:
            super().process_request(request,client_address)
        except BaseException:
            self.slots.release()
            raise

    def process_request_thread(self, request, client_address):
        try:
            super().process_request_thread(request,client_address)
        finally:
            self.slots.release()

    def handle_error(self, *args):
        pass

    def server_close(self):
        self.stop_event.set()
        self.desk.stop()
        if hasattr(self,'watch'):
            self.watch.join(timeout=1)
        super().server_close()


class ToolPackageError(ValueError):
    """Operator-only error messages. Never include environment values or resolved paths."""


def load_tool_package(release_root, expected):
    if not expected:
        return None
    if not re.fullmatch(r'[0-9a-f]{64}',expected):
        raise ToolPackageError('RB_HELP_TOOL_SHA256 must be 64 lowercase hexadecimal characters, or empty for browser-only mode.')
    package_path=release_root/'windows'/'TaskBridge-Local.exe'
    try:
        package=package_path.read_bytes()
    except (FileNotFoundError,NotADirectoryError):
        raise ToolPackageError('The Windows tool is enabled but windows/TaskBridge-Local.exe is missing. Check the package and checksum for this release.') from None
    except OSError:
        raise ToolPackageError('The Windows tool is enabled but windows/TaskBridge-Local.exe could not be read. Check the release file and permissions.') from None
    if not package:
        raise ToolPackageError('windows/TaskBridge-Local.exe is empty. Restore the verified package or choose a browser-only release.')
    if sha256(package).hexdigest()!=expected:
        raise ToolPackageError('The Windows tool SHA-256 does not match RB_HELP_TOOL_SHA256. Restore the reviewed release and its matching tool.env.')
    return package


def main():
    parser=argparse.ArgumentParser()
    parser.add_argument('--port',type=int,default=0)
    parser.add_argument('--public-host',metavar='HOSTNAME',
                        help='Use behind the dedicated HTTPS reverse proxy only (still loopback).')
    parser.add_argument('--check-config',action='store_true',
                        help='Check the local launch configuration and package without listening or contacting a model.')
    args=parser.parse_args()
    if args.public_host is not None:
        try:
            public_name(args.public_host)
        except ValueError as e:
            parser.error(str(e))
    access=os.environ.get('RB_HELP_INVITE','')
    if (access or args.public_host) and not re.fullmatch(r'[!-~]{20,160}',access):
        parser.error('A strong private admission code is required for this mode.')
    gate=None if os.environ.get('RB_HELP_BILLING','off')=='off' else UnavailableGate()
    try:
        package=load_tool_package(WEB.parent,os.environ.get('RB_HELP_TOOL_SHA256',''))
    except ToolPackageError as e:
        parser.error(str(e))
    try:
        desk=Desk(model=config_model(),gate=gate,access=access)
        if not 0<=args.port<=65535:
            parser.error('Set a loopback port from 0 through 65535.')
        if args.check_config:
            tool='Windows package SHA-256 matches' if package is not None else 'browser-only, no Windows package'
            print('TaskBridge Help configuration OK: '+tool+'.')
            return
        with Site(args.port,desk=desk,public=args.public_host,package=package) as site:
            print('TaskBridge Help: '+site.origin+'/',flush=True)
            try:
                site.serve_forever()
            except KeyboardInterrupt:
                pass
    except (ValueError,OSError):
        parser.error('The site could not start. Check the loopback port and approved provider configuration.')


if __name__=='__main__':
    main()
