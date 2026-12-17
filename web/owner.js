'use strict';
const ownerAuth=(()=>{
  let grant='';
  if(location.hash.startsWith('#enroll=')){
    const value=location.hash.slice(8);
    if(/^[A-Za-z0-9_-]{43}$/.test(value))grant=value;
    // Never leave an enrollment link in browser history or reference it from a request URL.
    history.replaceState(null,'',location.pathname);
  }
  const decode=value=>Uint8Array.from(atob(value.replace(/-/g,'+').replace(/_/g,'/')),c=>c.charCodeAt(0));
  const encode=value=>value==null?null:btoa(String.fromCharCode(...new Uint8Array(value)))
        .replace(/\+/g,'-').replace(/\//g,'_').replace(/=+$/,'');
  function options(source,register){
    const cls=window.PublicKeyCredential;
    const parse=register?cls.parseCreationOptionsFromJSON:cls.parseRequestOptionsFromJSON;
    if(parse)return parse.call(cls,source);
    const publicKey={...source,challenge:decode(source.challenge)};
    if(register){
      publicKey.user={...source.user,id:decode(source.user.id)};
      if(source.excludeCredentials)publicKey.excludeCredentials=source.excludeCredentials.map(row=>({...row,id:decode(row.id)}));
    }else if(source.allowCredentials){
      publicKey.allowCredentials=source.allowCredentials.map(row=>({...row,id:decode(row.id)}));
    }
    return publicKey;
  }
  function serialize(credential,register){
    if(credential.toJSON)return credential.toJSON();
    const response=credential.response;
    const key={id:credential.id,rawId:encode(credential.rawId),type:credential.type,response:{
      clientDataJSON:encode(response.clientDataJSON),
    }};
    if(register){
      key.response.attestationObject=encode(response.attestationObject);
      key.response.transports=response.getTransports?.()??[];
    }else{
      key.response.authenticatorData=encode(response.authenticatorData);
      key.response.signature=encode(response.signature);
      key.response.userHandle=encode(response.userHandle);
    }
    return key;
  }
  return {
    get grant(){return !!grant;},
    async authenticate(post){
      if(!window.isSecureContext||!navigator.credentials||!window.PublicKeyCredential){
        throw new Error('ownerUnsupported');
      }
      const register=!!grant, path=register?'register':'login';
      try{
        const {publicKey}=await post(path,register?{grant}:{});
        const credential=await navigator.credentials[register?'create':'get']({publicKey:options(publicKey,register)});
        if(!credential)throw new Error('passkey_cancel');
        await post(path+'-finish',{credential:serialize(credential,register)});
        grant='';
      }catch(error){
        if(error.message==='owner_grant')grant='';
        if(error.name==='NotAllowedError'||error.name==='AbortError')throw new Error('passkey_cancel');
        if(error.name==='InvalidStateError')throw new Error('passkey_registered');
        throw error;
      }
    }
  };
})();
