"""Optional owner-only Passkey admission for TaskBridge Help."""
import argparse
import base64
from contextlib import closing
from dataclasses import dataclass
from hashlib import sha256
from http.cookies import SimpleCookie, CookieError
import json
import os
from pathlib import Path
import re
import secrets
import sqlite3
from threading import RLock
from time import monotonic, time

from assist import Refusal, require

OWNER_COOKIE = '__Host-taskbridge-owner'
CEREMONY_COOKIE = '__Host-taskbridge-ceremony'
TOKEN = re.compile(r'[A-Za-z0-9_-]{43}')
CHALLENGE_SECONDS = 120
ENROLLMENT_SECONDS = 300
SESSION_SECONDS = 12 * 3600

def b64(data):
    return base64.urlsafe_b64encode(data).decode('ascii').rstrip('=')

def unb64(data, limit=8192):
    require(isinstance(data,str) and 1<=len(data)<=limit and re.fullmatch(r'[A-Za-z0-9_-]+',data))
    try:
        raw=base64.b64decode(data+'='*(-len(data)%4),altchars=b'-_',validate=True)
        require(b64(raw)==data)
        return raw
    except ValueError:
        raise Refusal(400,'invalid') from None

def cookie(headers, name):
    rows=headers.get_all('Cookie', [])
    if len(rows)!=1 or len(rows[0])>8192:
        return ''
    # Never allow a duplicated security cookie to win by parser order.
    if len(re.findall(r'(?:^|;)\s*'+re.escape(name)+r'\s*=',rows[0]))!=1:
        return ''
    values=SimpleCookie()
    try:
        values.load(rows[0])
    except CookieError:
        return ''
    value=values[name].value if name in values else ''
    return value if TOKEN.fullmatch(value) else ''

def cookie_set(name, value, age):
    if value and not TOKEN.fullmatch(value):
        raise ValueError('Invalid generated session identifier.')
    return f'{name}={value}; Path=/; Secure; HttpOnly; SameSite=Strict; Max-Age={age}'

def token_hash(value):
    return sha256(value.encode('ascii')).digest()

class OwnerRegistry:
    """Local registry. Only public credential material and hashes of issued grants are persisted."""
    def __init__(self, folder, *, initialize=False):
        folder=Path(folder)
        if initialize:
            folder.mkdir(mode=0o700,parents=False,exist_ok=True)
        if not folder.is_dir():
            raise ValueError('Use a dedicated owner state directory.')
        # A dedicated systemd StateDirectory for a DynamicUser may be exposed by
        # an administrator-managed alias. Only the actual directory is examined.
        folder=folder.resolve(strict=True)
        self.path=folder/'passkeys.sqlite'
        if self.path.is_symlink() or (not initialize and not self.path.is_file()):
            raise ValueError('Initialize the owner registry with the local administrator CLI before starting.')
        if os.name!='nt' and folder.stat().st_mode & 0o077:
            raise ValueError('The owner registry directory must not be accessible to other users.')
        with closing(self.connect(create=initialize)) as db, db:
            if initialize:
                db.executescript("""
                    CREATE TABLE IF NOT EXISTS identity (singleton INTEGER PRIMARY KEY CHECK(singleton=1), handle BLOB NOT NULL);
                    CREATE TABLE IF NOT EXISTS grants (digest BLOB PRIMARY KEY, expires INTEGER NOT NULL);
                    CREATE TABLE IF NOT EXISTS credentials (
                        id BLOB PRIMARY KEY, public_key BLOB NOT NULL, counter INTEGER NOT NULL,
                        alias TEXT UNIQUE NOT NULL, added INTEGER NOT NULL
                    );
                """)
                db.execute('INSERT OR IGNORE INTO identity VALUES(1,?)',(secrets.token_bytes(32),))
            self.handle=db.execute('SELECT handle FROM identity WHERE singleton=1').fetchone()[0]
        if os.name!='nt' and self.path.stat().st_mode & 0o077:
            raise ValueError('The registry file must not be accessible to other users.')

    def connect(self, *, create=False):
        return sqlite3.connect(self.path.resolve().as_uri()+('?mode=rwc' if create else '?mode=rw'),uri=True,timeout=3)

    def issue(self):
        value=secrets.token_urlsafe(32)
        with closing(self.connect()) as db, db:
            # Reissuing via verified admin access explicitly invalidates any earlier link.
            db.execute('DELETE FROM grants')
            db.execute('INSERT INTO grants VALUES(?,?)',(token_hash(value),int(time())+ENROLLMENT_SECONDS))
        return value

    def grant(self, value):
        if not isinstance(value,str) or not TOKEN.fullmatch(value):
            return b''
        key=token_hash(value)
        with closing(self.connect()) as db:
            row=db.execute('SELECT expires FROM grants WHERE digest=?',(key,)).fetchone()
        return key if row and row[0]>=int(time()) else b''

    def ids(self):
        with closing(self.connect()) as db:
            return {row[0] for row in db.execute('SELECT id FROM credentials')}

    def entries(self):
        with closing(self.connect()) as db:
            return list(db.execute('SELECT alias,added FROM credentials ORDER BY added,alias'))

    def register(self, grant, verified):
        with closing(self.connect()) as db, db:
            db.execute('BEGIN IMMEDIATE')
            # Both the grant consumption and the storage commit, or neither does.
            row=db.execute('SELECT expires FROM grants WHERE digest=?',(grant,)).fetchone()
            require(row and row[0]>=int(time()),'owner_grant',403)
            require(db.execute('SELECT count(*) FROM credentials').fetchone()[0]<6,'owner_cap',409)
            require(db.execute('SELECT 1 FROM credentials WHERE id=?',(verified.credential_id,)).fetchone() is None,
                    'passkey_registered',409)
            alias=sha256(verified.credential_id).hexdigest()[:16]
            db.execute('INSERT INTO credentials VALUES(?,?,?,?,?)',(verified.credential_id,
                       verified.credential_public_key,verified.sign_count,alias,int(time())))
            db.execute('DELETE FROM grants WHERE digest=?',(grant,))

    def credential(self, credential_id):
        with closing(self.connect()) as db:
            return db.execute('SELECT public_key,counter FROM credentials WHERE id=?',(credential_id,)).fetchone()

    def update(self, credential_id, old, new):
        with closing(self.connect()) as db, db:
            count=db.execute('UPDATE credentials SET counter=? WHERE id=? AND counter=?',(new,credential_id,old)).rowcount
            require(count==1,'passkey_rejected',401)

    def revoke(self, alias):
        with closing(self.connect()) as db, db:
            return db.execute('DELETE FROM credentials WHERE alias=?',(alias,)).rowcount==1

@dataclass(frozen=True)
class Pending:
    action: str
    challenge: bytes
    expiry: float
    grant: bytes

class OwnerPasskeys:
    def __init__(self, registry, *, origin, rp, clock=monotonic):
        # Opt-in: stock installations need no WebAuthn dependency.
        import webauthn
        from webauthn.helpers import exceptions, structs
        self.library, self.structs, self.errors=webauthn,structs,exceptions
        self.origin,self.rp,self.registry,self.clock=origin,rp,registry,clock
        self.lock=RLock()
        self.pending={}
        self.sessions={}

    def _expire(self):
        now=self.clock()
        self.pending={k:v for k,v in self.pending.items() if v.expiry>now}
        self.sessions={k:v for k,v in self.sessions.items() if v[1]>now}

    def approved(self):
        with self.lock:
            valid_ids=self.registry.ids()
            self._expire()
            self.sessions={k:v for k,v in self.sessions.items() if v[0] in valid_ids}
            return set(self.sessions)

    def principal(self, value):
        if not value:
            return b''
        key=token_hash(value)
        with self.lock:
            self._expire()
            row=self.sessions.get(key)
            if row and not self.registry.credential(row[0]):
                self.sessions.pop(key,None)
                return b''
            return key if row else b''

    def logout(self, value):
        key=token_hash(value) if value else b''
        if key:
            with self.lock:
                self.sessions.pop(key,None)
        return key

    def options(self, action, grant='', previous=''):
        lib,s=self.library,self.structs
        grant=self.registry.grant(grant) if action=='create' else b''
        require(action!='create' or grant,'owner_grant',403)
        if action=='create':
            credentials=self.registry.ids()
            options=lib.generate_registration_options(
                rp_id=self.rp,rp_name='TaskBridge Help',user_id=self.registry.handle,user_name='Owner',
                user_display_name='TaskBridge owner',timeout=90000,
                attestation=s.AttestationConveyancePreference.NONE,
                authenticator_selection=s.AuthenticatorSelectionCriteria(
                    resident_key=s.ResidentKeyRequirement.REQUIRED,
                    user_verification=s.UserVerificationRequirement.REQUIRED),
                exclude_credentials=[s.PublicKeyCredentialDescriptor(id=item) for item in credentials])
        else:
            # Discoverable credentials allow the browser to find a passkey without account input.
            # Do not expose existing credential IDs to unauthenticated requests.
            require(bool(self.registry.ids()),'passkey_missing',401)
            options=lib.generate_authentication_options(
                rp_id=self.rp,user_verification=s.UserVerificationRequirement.REQUIRED,timeout=90000)
        ceremony=secrets.token_urlsafe(32)
        with self.lock:
            self._expire()
            if previous:
                self.pending.pop(token_hash(previous),None)
            require(len(self.pending)<128,'busy',503)
            self.pending[token_hash(ceremony)]=Pending(
                action,options.challenge,self.clock()+CHALLENGE_SECONDS,grant)
        return json.loads(lib.options_to_json(options)),ceremony

    def finish(self, action, value, response, previous=''):
        require(value,'passkey_rejected',401)
        with self.lock:
            self._expire()
            # Pop before verification so a successful or failed ceremony cannot be replayed.
            pending=self.pending.pop(token_hash(value),None)
            require(pending and pending.action==action,'passkey_rejected',401)
            try:
                response_data=response['response']
                raw=unb64(response_data['clientDataJSON'],4096)
                client=json.loads(raw)
                require(isinstance(client,dict) and client.get('crossOrigin', False) is False and
                        client.get('topOrigin',self.origin)==self.origin,'passkey_rejected',401)
                lib=self.library
                verify=dict(credential=response,expected_challenge=pending.challenge,
                            expected_rp_id=self.rp,expected_origin=self.origin,require_user_verification=True)
                if action=='create':
                    checked=lib.verify_registration_response(**verify)
                    self.registry.register(pending.grant,checked)
                else:
                    identifier=unb64(response['rawId'],2048)
                    row=self.registry.credential(identifier)
                    require(row is not None,'passkey_rejected',401)
                    require(secrets.compare_digest(unb64(response_data['userHandle'],128),
                            self.registry.handle),'passkey_rejected',401)
                    checked=lib.verify_authentication_response(
                        **verify,credential_public_key=row[0],credential_current_sign_count=row[1])
                    require(secrets.compare_digest(checked.credential_id,identifier),'passkey_rejected',401)
                    self.registry.update(identifier,row[1],checked.new_sign_count)
                require(checked.user_verified,'passkey_rejected',401)
            except Refusal:
                raise
            except (KeyError,TypeError,ValueError,self.errors.WebAuthnException,RecursionError):
                raise Refusal(401,'passkey_rejected') from None
            if previous:
                self.sessions.pop(token_hash(previous),None)
            require(len(self.sessions)<128,'busy',503)
            session=secrets.token_urlsafe(32)
            self.sessions[token_hash(session)]=(checked.credential_id,self.clock()+SESSION_SECONDS)
            return session

def main():
    parser=argparse.ArgumentParser(description='Manage a dedicated TaskBridge owner registry from the server shell.')
    parser.add_argument('--state',required=True,type=Path)
    commands=parser.add_subparsers(dest='command',required=True)
    commands.add_parser('init')
    issue=commands.add_parser('issue')
    issue.add_argument('hostname')
    commands.add_parser('list')
    revoke=commands.add_parser('revoke')
    revoke.add_argument('alias')
    args=parser.parse_args()
    if hasattr(os,'umask'):
        os.umask(0o077)
    try:
        registry=OwnerRegistry(args.state,initialize=args.command=='init')
        if args.command=='init':
            print('Owner registry initialized.')
        elif args.command=='issue':
            from serve import public_name
            host=public_name(args.hostname)
            print(f'https://{host}/#enroll={registry.issue()}')
        elif args.command=='list':
            for alias,added in registry.entries():
                print(alias,added)
        elif not re.fullmatch(r'[0-9a-f]{16}',args.alias) or not registry.revoke(args.alias):
            parser.error('Passkey not found.')
        else:
            print('Passkey revoked; its login sessions are invalid.')
    except (OSError,sqlite3.Error,ValueError) as e:
        if isinstance(e,ValueError):
            parser.error(str(e))
        parser.error('Could not open the private owner registry.')

if __name__=='__main__':
    main()

