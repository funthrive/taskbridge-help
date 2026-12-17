"""Remote Bridge Help. Single process, loopback only, fronted by a trusted HTTPS virtual host."""
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from ipaddress import ip_address
from pathlib import Path
from threading import BoundedSemaphore, Event, Thread
import argparse
import json
import os
import re
import sqlite3
from hashlib import sha256

from assist import Desk, Refusal, UnavailableGate, config_model, fields, require
from owner import (CEREMONY_COOKIE, OWNER_COOKIE, SESSION_SECONDS, OwnerPasskeys,
                   OwnerRegistry, cookie, cookie_set, token_hash)

def public_name(value):
    if not isinstance(value,str) or len(value)>253 or not re.fullmatch(
            r'(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z](?:[a-z0-9-]{0,61}[a-z0-9])?',
            value):
        raise ValueError('Set a dedicated public hostname, without a scheme, port or path.')
    return value

WEB = Path(__file__).resolve().parent / 'web'
ASSETS = {'/': ('index.html','text/html'), '/style.css': ('style.css','text/css'),
          '/main.js': ('main.js','text/javascript'), '/files.js': ('files.js','text/javascript'), '/icon.svg': ('icon.svg','image/svg+xml'),
          '/owner.js': ('owner.js','text/javascript')}
ROUTES = {'/api/'+n:n for n in ('start','pulse','chat','plan','process','withdraw','end','link','claim','live','detach','tool')}
OWNER_ROUTES={'/api/owner/'+n:n for n in ('register','login','register-finish','login-finish','logout')}
LOCAL_ROUTES={'/api/'+n for n in ('link','claim','live','detach','tool')}
CSP = ("default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self'; "
       "connect-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'none'")


class Handler(BaseHTTPRequestHandler):
    server_version = 'TaskBridge'
    sys_version = ''

    def log_message(self, *args):
        pass

    def reply(self, status, data, mime='application/json', *, cookies=()):
        raw = data if isinstance(data,bytes) else json.dumps(data,ensure_ascii=False).encode()
        try:
            self.send_response(status)
            for key,value in (
                ('Content-Type',mime if mime=='application/octet-stream' else mime+'; charset=utf-8'),('Content-Length',str(len(raw))),
                ('Cache-Control','no-store'),('Content-Security-Policy',CSP),
                ('Permissions-Policy','camera=(), microphone=(), display-capture=(), geolocation=(), '
                 'publickey-credentials-create=(self), publickey-credentials-get=(self)'),
                ('Referrer-Policy','no-referrer'),('X-Frame-Options','DENY'),
                ('X-Content-Type-Options','nosniff'),('Cross-Origin-Resource-Policy','same-origin')):
                self.send_header(key,value)
            for value in cookies:
                self.send_header('Set-Cookie',value)
            if mime=='application/octet-stream':
                self.send_header('Content-Disposition','attachment; filename="TaskBridge-Local.exe"')
            if status==429:
                self.send_header('Retry-After','60')
            self.end_headers()
            self.wfile.write(raw)
        except OSError:
            pass

    def authenticate_owner(self, action, body, client):
        owner=self.server.owner
        require(owner is not None,'missing',404)
        current=cookie(self.headers,OWNER_COOKIE)
        ceremony=cookie(self.headers,CEREMONY_COOKIE)
        if action=='logout':
            fields(body)
            self.server.desk.revoke_principal(owner.logout(current))
            return self.reply(200,{'loggedOut':True},cookies=(cookie_set(OWNER_COOKIE,'',0),
                                                             cookie_set(CEREMONY_COOKIE,'',0)))
        with self.server.desk.lock:
            self.server.desk.limited('owner-'+action,client,10 if action.startswith('login') else 6)
        if action in ('register','login'):
            fields(body,*(['grant'] if action=='register' else []))
            data,value=owner.options('create' if action=='register' else 'get',body.get('grant',''),ceremony)
            return self.reply(200,{'publicKey':data},cookies=(cookie_set(CEREMONY_COOKIE,value,120),))
        fields(body,'credential')
        require(isinstance(body['credential'],dict))
        # Create and assertion use separate one-shot challenges. Rotate any prior session.
        identifier=owner.finish('create' if action=='register-finish' else 'get',ceremony,body['credential'],current)
        if current:
            self.server.desk.revoke_principal(token_hash(current))
        return self.reply(200,{'signedIn':True},cookies=(cookie_set(CEREMONY_COOKIE,'',0),
                                                         cookie_set(OWNER_COOKIE,identifier,SESSION_SECONDS)))

    def guarded(self, post):
        require(self.headers.get_all('Host') == [self.server.authority], 'wrong_host',421)
        if not post:
            if self.path=='/api/info':
                data={**self.server.desk.info(),'tool':self.server.checksum}
                if self.server.owner:
                    data.update(owner=True,signedIn=bool(self.server.owner.principal(cookie(self.headers,OWNER_COOKIE))))
                return self.reply(200,data)
            require(self.path in ASSETS, 'missing',404)
            name,mime=ASSETS[self.path]
            return self.reply(200,(WEB/name).read_bytes(),mime)
        require(self.headers.get_all('Origin') == [self.server.origin], 'wrong_origin',403)
        require(self.path in ROUTES or self.path in OWNER_ROUTES, 'missing',404)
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
        if self.path in OWNER_ROUTES:
            return self.authenticate_owner(OWNER_ROUTES[self.path],body,client)
        principal=b''
        if self.server.owner:
            principal=self.server.owner.principal(cookie(self.headers,OWNER_COOKIE))
            require(principal or self.server.owner_migration,'owner_required',401)
            require(self.path not in LOCAL_ROUTES,'tool_missing',503)
        if self.path=='/api/link':
            require(self.server.tool is not None,'tool_missing',503)
        reply=self.server.desk.request(ROUTES[self.path],body,token,client,principal)
        if self.path=='/api/tool':
            require(self.server.tool is not None,'tool_missing',503)
            return self.reply(200,self.server.tool,'application/octet-stream')
        if self.path=='/api/start':
            reply['tool']=self.server.checksum
            if self.server.owner:
                reply.update(owner=True,signedIn=bool(principal))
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

    def __init__(self, port=0, *, desk=None, public=None, package=None,
                 owner_registry=None, owner_migration=False):
        self.desk=desk or Desk()
        self.owner_migration=bool(owner_migration)
        if self.owner_migration and not owner_registry:
            raise ValueError('Owner migration requires an initialized Passkey registry.')
        if owner_registry and (not public or bool(self.desk.access)!=self.owner_migration or package):
            raise ValueError('Owner mode requires a dedicated HTTPS host and no Windows package; only migration may retain the invite.')
        if public and not self.desk.access and not owner_registry:
            raise ValueError('A private admission code is required for the public hostname.')
        self.owner=None
        self.public=bool(public_name(public)) if public else False
        self.tool=package
        self.checksum=sha256(package).hexdigest() if package else ''
        self.slots=BoundedSemaphore(32)
        self.stop_event=Event()
        super().__init__(('127.0.0.1',port),Handler)
        self.authority=public if self.public else '127.0.0.1:'+str(self.server_port)
        self.origin=('https://' if self.public else 'http://')+self.authority
        if owner_registry:
            try:
                self.owner=OwnerPasskeys(owner_registry,origin=self.origin,rp=self.authority)
            except BaseException:
                super().server_close()
                raise
        self.watch=Thread(target=self.expire,daemon=True)
        self.watch.start()

    def expire(self):
        while not self.stop_event.wait(0.5):
            self.desk.expire()
            if self.owner:
                try:
                    self.desk.expire_principals(self.owner.approved)
                except (OSError,sqlite3.Error):
                    self.desk.expire_principals(set)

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
    parser.add_argument('--owner-state',type=Path,metavar='DIR',
                        help='Use the initialized private owner Passkey registry instead of invitation-code mode.')
    parser.add_argument('--owner-migration',action='store_true',
                        help='Temporary: preserve the existing invite as a secondary route while the owner enrolls a Passkey.')
    parser.add_argument('--check-config',action='store_true',
                        help='Check the local launch configuration and package without listening or contacting a model.')
    args=parser.parse_args()
    if args.public_host is not None:
        try:
            public_name(args.public_host)
        except ValueError as e:
            parser.error(str(e))
    access=os.environ.get('RB_HELP_INVITE','')
    if args.owner_migration and not args.owner_state:
        parser.error('Owner migration requires --owner-state.')
    if args.owner_state and (not args.public_host or bool(access)!=args.owner_migration or os.environ.get('RB_HELP_TOOL_SHA256')):
        parser.error('Owner mode requires a dedicated HTTPS host and no Windows package. Only migration may retain the invite.')
    if (not args.owner_state or args.owner_migration) and (access or args.public_host) and not re.fullmatch(r'[!-~]{20,160}',access):
        parser.error('A strong private admission code is required for this mode.')
    registry=None
    if args.owner_state:
        try:
            registry=OwnerRegistry(args.owner_state)
            OwnerPasskeys(registry,origin='https://'+args.public_host,rp=args.public_host)
        except (ImportError,ValueError,OSError,sqlite3.Error):
            parser.error('Check the optional Passkey dependency and the initialized private owner registry.')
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
            print('TaskBridge Help configuration OK: '+tool+(', owner Passkey' if registry else '')+'.')
            return
        with Site(args.port,desk=desk,public=args.public_host,package=package,
                  owner_registry=registry,owner_migration=args.owner_migration) as site:
            print('TaskBridge Help: '+site.origin+'/',flush=True)
            try:
                site.serve_forever()
            except KeyboardInterrupt:
                pass
    except (ValueError,OSError):
        parser.error('The site could not start. Check the loopback port and approved provider configuration.')


if __name__=='__main__':
    main()
