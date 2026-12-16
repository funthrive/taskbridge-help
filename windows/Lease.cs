using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Web.Script.Serialization;

namespace BridgeFiles {
#if TESTS
  // No development-only loopback override exists in release builds.
  static class BuildOrigin { public const string Https="https://support.example.com"; }
#endif
  // The server only answers whether this single, user-approved lease is live.
  // No file names, paths, plans or machine identifiers enter these requests.
  sealed class Lease : IDisposable {
    readonly string origin=BuildOrigin.Https;
    string bearer="";
    readonly object monitor=new object();
    public Lease(){}
#if TESTS
    public Lease(string local){
      if(!Regex.IsMatch(local,@"^http://127\.0\.0\.1:\d+$"))throw new Exception("loopback only");
      origin=local;
    }
#endif
    Dictionary<string,object> Post(string path,object body){
      var codec=new JavaScriptSerializer{MaxJsonLength=1024, RecursionLimit=3};
      byte[] payload=Encoding.UTF8.GetBytes(codec.Serialize(body));
      var req=(HttpWebRequest)WebRequest.Create(origin+"/api/"+path);
      req.AllowAutoRedirect=false;
      req.Method="POST";req.ContentType="application/json";
      req.Headers["Origin"]=origin;
      req.Accept="application/json";req.ContentLength=payload.Length;
      req.UseDefaultCredentials=false;req.Timeout=4000;req.ReadWriteTimeout=4000;
      req.ServicePoint.Expect100Continue=false;
      if(origin.StartsWith("http://127."))req.Proxy=null;
      if(bearer!="")req.Headers[HttpRequestHeader.Authorization]="Bearer "+bearer;
      try {
        using(var s=req.GetRequestStream())s.Write(payload,0,payload.Length);
        using(var rep=(HttpWebResponse)req.GetResponse()){
          if(rep.StatusCode!=HttpStatusCode.OK||rep.ContentLength>1024||
            !rep.ContentType.StartsWith("application/json",StringComparison.OrdinalIgnoreCase))
            throw new Stop("连接响应无效。","The connection response was invalid.");
          using(var stream=rep.GetResponseStream()){
            byte[] buffer=new byte[1025];int n=0,t;
            while(n<buffer.Length&&(t=stream.Read(buffer,n,buffer.Length-n))>0)n+=t;
            if(n>1024)throw new Stop("连接响应无效。","The connection response was invalid.");
            return codec.Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(buffer,0,n));
          }
        }
      }catch(WebException e){
        var response=e.Response as HttpWebResponse;
        int status=response==null?0:(int)response.StatusCode;
        if(e.Response!=null)e.Response.Close();
        if(path=="claim"&&(status==401||status==403))
          throw new Stop("连接码过期、已用过或与模式不符。工具和所选目录不用重来。","The code expired, has been used, or does not match the mode. Keep this app and folder open.");
        if(path=="claim"&&status==429)
          throw new Stop("尝试太频繁，请稍后重试。","Too many attempts. Wait a moment before trying again.");
        throw new Stop("无法连接。请检查网页是否仍在线、连接码和模式是否匹配。","Could not connect. Keep the web page online and check the mode and code.");
      }
    }
    public void Claim(string code,bool empty){
      if(!Regex.IsMatch(code,"^[A-Fa-f0-9]{20}$"))throw new Stop("请从网页复制 20 位一次性连接码。","Copy the 20-character one-time code from the website.");
      lock(monitor){
        var r=Post("claim",new {code=code,mode=empty?"empty":"rename"});
        if(r==null||r.Count!=1||!r.ContainsKey("device")||!Regex.IsMatch(r["device"] as string??"","^[A-Za-z0-9_-]{43}$"))
          throw new Stop("无法核对本次授权。","Could not verify this authorization.");
        bearer=(string)r["device"];
      }
    }
    public bool Live(){
      lock(monitor){
        if(bearer=="")return false;
        try{
          var r=Post("live",new {});
          if(r!=null&&r.Count==1&&r.ContainsKey("live")&&r["live"] is bool&&(bool)r["live"])return true;
        }catch{}
        bearer="";return false;
      }
    }
    public void Dispose(){
      lock(monitor){
        if(bearer!=""){
          try{Post("detach",new {});}catch{}
          bearer="";
        }
      }
    }
  }
}
