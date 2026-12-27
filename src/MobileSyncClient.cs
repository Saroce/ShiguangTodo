using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Shiguang {
// Authentication is scoped to one Windows user. Never put the token in Book,
// exported databases, restore points, connect.json or diagnostic messages.
sealed class MobileAccount {
    public string Address,Username,UserId,Token,Baseline,LastSync,Folder;
    internal string Probe;
    public bool Automatic;
    internal bool Connected(){return !String.IsNullOrEmpty(Token);}
    internal MobileAccount Copy(){return (MobileAccount)MemberwiseClone();}
    static string PathFor(string folder){return Path.Combine(folder,"mobile-session.bin");}
    internal static MobileAccount Load(string folder){
        var path=PathFor(folder);
        if(!File.Exists(path))return null;
        if(new FileInfo(path).Length>32*1024*1024)throw new InvalidDataException();
        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
        var state=MobileEndpoint.Json().Deserialize<MobileAccount>(Encoding.UTF8.GetString(bytes));
        if(state==null||String.IsNullOrEmpty(state.UserId)||!MobileEndpoint.ValidName(state.Username)||
            (state.Connected()&&!MobileEndpoint.ValidToken(state.Token)))throw new InvalidDataException();
        state.Address=MobileEndpoint.Address(state.Address);
        if(state.Baseline!=null)MobileCodec.Decode(state.Baseline,Book.New());
        return state;
    }
    internal void Save(string folder){
        var path=PathFor(folder);
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        var bytes=Encoding.UTF8.GetBytes(MobileEndpoint.Json().Serialize(this));
        var protectedBytes=ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser);
        try{
            using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                output.Write(protectedBytes,0,protectedBytes.Length);output.Flush(true);
            }
            if(File.Exists(path))File.Replace(tmp,path,null);
            else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}

sealed class MobileConflict {
    public string key {get;set;}
    public string title {get;set;}
    public string detail {get;set;}
    public string local {get;set;}
    public string remote {get;set;}
}
sealed class MobileReply {
    public bool unchanged {get;set;}
    public string token {get;set;}
    public string userId {get;set;}
    public string username {get;set;}
    public string error {get;set;}
    public string revision {get;set;}
    public Dictionary<string,object> book {get;set;}
    public MobileConflict[] conflicts {get;set;}
    internal string Encoded;
}
sealed class MobileExpired : IOException {
    internal MobileExpired():base("登录已失效，请重新登录。"){}
}

static class MobileEndpoint {
    const int Limit=24*1024*1024;
    static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
    internal static JavaScriptSerializer Json(){
        return new JavaScriptSerializer{MaxJsonLength=Limit,RecursionLimit=24};
    }
    internal static bool ValidName(string name){return Regex.IsMatch(name??"",@"\A[A-Za-z0-9_-]{3,32}\z");}
    internal static bool ValidToken(string token){return Regex.IsMatch(token??"",@"\A[0-9a-f]{64}\z");}
    internal static string Address(string raw){
        var m=Regex.Match((raw??"").Trim(),@"\Ahttps://([0-9.]{7,15}):([0-9]{1,5})/?#([0-9a-fA-F]{32})\z");
        IPAddress ip;int port;
        if(!m.Success||!IPAddress.TryParse(m.Groups[1].Value,out ip)||ip.ToString()!=m.Groups[1].Value||
            !Int32.TryParse(m.Groups[2].Value,out port)||port<1||port>65535)
            throw new InvalidDataException("请粘贴完整的局域网连接串，包含 HTTPS 地址、端口和 # 后的 32 位指纹。");
        var b=ip.GetAddressBytes();
        if(!(ip.Equals(IPAddress.Loopback)||b[0]==10||(b[0]==172&&b[1]>=16&&b[1]<=31)||(b[0]==192&&b[1]==168)))
            throw new InvalidDataException("同步服务地址必须是本机或私有局域网 IP。");
        return "https://"+ip+":"+port+"#"+m.Groups[3].Value.ToLowerInvariant();
    }
    internal static string Fingerprint(byte[] der){
        using(var hash=SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(der),0,16).Replace("-","").ToLowerInvariant();
    }
    static bool Trusted(X509Certificate cert,string pin){
        if(cert==null||Fingerprint(cert.GetRawCertData())!=pin)return false;
        using(var leaf=new X509Certificate2(cert)){
            var now=DateTime.Now;
            return now>=leaf.NotBefore&&now<=leaf.NotAfter;
        }
    }
    static string Read(HttpWebResponse response){
        if(response.ContentLength>Limit)throw new InvalidDataException("同步结果超过 24 MiB。");
        using(var body=response.GetResponseStream())using(var output=new MemoryStream()){
            var bytes=new byte[16384];int count;
            while((count=body.Read(bytes,0,bytes.Length))>0){
                if(output.Length+count>Limit)throw new InvalidDataException("同步结果超过 24 MiB。");
                output.Write(bytes,0,count);
            }
            return Utf8.GetString(output.GetBuffer(),0,(int)output.Length);
        }
    }
    // Only this request trusts the exact certificate fingerprint in the
    // connection string. A process-wide callback would affect unrelated traffic.
    static HttpWebRequest NewRequest(string address,string action,int timeout){
        var parts=Address(address).Split('#');
        // Older .NET Framework application defaults may omit TLS 1.2.
        if(ServicePointManager.SecurityProtocol!=0)ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        var request=(HttpWebRequest)WebRequest.Create(parts[0]+"/v1/"+action);
        request.Method="POST";request.ContentType="application/json; charset=utf-8";
        request.Timeout=request.ReadWriteTimeout=timeout;
        request.Proxy=null;request.AllowAutoRedirect=false;request.KeepAlive=false;
        request.ConnectionGroupName=parts[1];
        request.ServerCertificateValidationCallback=(s,cert,chain,errors)=>Trusted(cert,parts[1]);
        return request;
    }
    // A prior manual launch may still own the port. Check the exact local
    // certificate and the service's unauthenticated response without sending data.
    internal static bool IsLocalService(string address){
        if(!address.StartsWith("https://127.0.0.1:",StringComparison.Ordinal))return false;
        var request=NewRequest(address,"sync",1500);
        request.ContentLength=0;
        try{
            using(request.GetResponse())return false;
        }catch(WebException ex){
            using(var response=ex.Response as HttpWebResponse)
                return response!=null&&response.StatusCode==HttpStatusCode.Unauthorized;
        }
    }
    static MobileReply Post(string address,string action,string token,string body){
        var data=Utf8.GetBytes(body);
        if(data.Length>Limit)throw new InvalidDataException("同步请求超过 24 MiB。");
        var request=NewRequest(address,action,15000);
        if(token!=null){
            if(!ValidToken(token))throw new MobileExpired();
            request.Headers[HttpRequestHeader.Authorization]="Bearer "+token;
        }
        request.ContentLength=data.Length;
        HttpWebResponse response;
        try{
            using(var stream=request.GetRequestStream())stream.Write(data,0,data.Length);
            response=(HttpWebResponse)request.GetResponse();
        }catch(WebException ex){
            response=ex.Response as HttpWebResponse;
            if(response==null){
                if(ex.Status==WebExceptionStatus.TrustFailure||ex.Status==WebExceptionStatus.SecureChannelFailure)
                    throw new IOException("服务证书校验失败，请从同步服务重新核对连接串。");
                throw new IOException("无法连接，请检查同步服务、局域网地址和防火墙。");
            }
        }
        using(response){
            int code=(int)response.StatusCode;
            if(code==401&&token!=null)throw new MobileExpired();
            if(code>=300&&code<400)throw new InvalidDataException("同步服务不允许重定向。");
            MobileReply reply;
            try{reply=Json().Deserialize<MobileReply>(Read(response));}
            catch(Exception){throw new InvalidDataException("无法读取服务响应，请核对连接串和服务版本。");}
            if(reply==null)throw new InvalidDataException("同步服务返回空响应。");
            if(code==409&&action=="sync"&&reply.conflicts!=null&&reply.conflicts.Length>0&&
                !String.IsNullOrEmpty(reply.revision))return reply;
            if(code!=200)throw new IOException(String.IsNullOrEmpty(reply.error)||reply.error.Length>240?
                "同步请求失败（HTTP "+code+"）。":reply.error);
            reply.conflicts=null;
            return reply;
        }
    }
    internal static MobileAccount Login(string address,string username,string password,string invite){
        address=Address(address);
        if(!ValidName(username))throw new InvalidDataException("账号为 3 至 32 位字母、数字、下划线或短横线。");
        if(password==null||password.Length<8||password.Length>128)throw new InvalidDataException("密码长度为 8 至 128 位。");
        string body=invite==null?Json().Serialize(new {username,password}):Json().Serialize(new {username,password,invite});
        var reply=Post(address,invite==null?"login":"register",null,body);
        if(!ValidToken(reply.token)||String.IsNullOrEmpty(reply.userId)||reply.userId.Length>128||
            !ValidName(reply.username)||!String.Equals(username,reply.username,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("无法验证登录结果，请检查同步服务。");
        return new MobileAccount{Address=address,Username=reply.username,UserId=reply.userId,Token=reply.token};
    }
    internal static void Logout(MobileAccount account){
        Post(account.Address,"logout",account.Token,"{}");
    }
    internal static string SyncBody(string baseline,string local,Dictionary<string,string> choices,string revision){
        var serializer=Json();
        return "{\"base\":"+(baseline??"null")+",\"local\":"+local+
            (choices==null?"":",\"choices\":"+serializer.Serialize(choices)+",\"revision\":"+serializer.Serialize(revision))+"}";
    }
    internal static MobileReply Sync(MobileAccount account,string local,Dictionary<string,string> choices,string revision){
        bool idle=account.Probe!=null&&choices==null&&account.Baseline==local;
        var body=idle?Json().Serialize(new {probe=account.Probe}):SyncBody(account.Baseline,local,choices,revision);
        var reply=Post(account.Address,"sync",account.Token,body);
        if(idle&&reply.unchanged&&reply.revision==account.Probe){
            reply.Encoded=local;
            return reply;
        }
        if(reply.conflicts==null){
            if(reply.book==null||String.IsNullOrEmpty(reply.revision))throw new InvalidDataException("同步结果不完整。");
            reply.Encoded=Json().Serialize(reply.book);
        }
        return reply;
    }
}
}
