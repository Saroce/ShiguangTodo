using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Shiguang {
sealed class MobileConnection {
    public string url {get;set;}
    public string invite {get;set;}
    public string[] addresses {get;set;}
    public string[] qrs {get;set;}
}

// Windows owns only the Node process it started. A server launched separately
// (including one from an earlier release) keeps its own lifetime and credentials.
sealed class MobileService : IDisposable {
    const int DefaultPort=43861;
    readonly object gate=new object();
    readonly string folder,host,prefix;
    readonly int port;
    Process child;
    bool disposed;

    internal MobileService():this(Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData),"ShiguangSync"),"0.0.0.0",DefaultPort){}
    internal MobileService(string folder,string host,int port){
        this.folder=Path.GetFullPath(folder);this.host=host;this.port=port;
        prefix="https://127.0.0.1:"+port+"#";
    }
    internal bool Local(string address){
        return String.IsNullOrEmpty(address)||address.StartsWith(prefix,StringComparison.Ordinal);
    }
    internal MobileConnection ReadConnection(){
        try{
            var path=Path.Combine(folder,"connect.json");
            if(!File.Exists(path)||new FileInfo(path).Length>512*1024)return null;
            var item=MobileEndpoint.Json().Deserialize<MobileConnection>(File.ReadAllText(path));
            item.url=MobileEndpoint.Address(item.url);
            var pin=item.url.Split('#')[1];
            foreach(var address in item.addresses)
                if(MobileEndpoint.Address(address).Split('#')[1]!=pin)return null;
            return item;
        }catch(Exception){return null;}
    }
    static string Runtime(){
        string app=AppDomain.CurrentDomain.BaseDirectory;
        var paths=new List<string>{Path.Combine(app,"同步服务"),Path.Combine(app,"sync-server")};
        paths.AddRange((Environment.GetEnvironmentVariable("PATH")??"").Split(Path.PathSeparator));
        foreach(string value in paths){
            var dir=value.Trim().Trim('"');
            if(dir.Length<3||dir[1]!=':'||dir[2]!='\\')continue;
            string exe;
            try{exe=Path.Combine(dir,"node.exe");}catch(ArgumentException){continue;}
            if(!File.Exists(exe))continue;
            var v=FileVersionInfo.GetVersionInfo(exe);
            if(v.FileMajorPart>=24||v.FileMajorPart==23&&v.FileMinorPart>=4||
                v.FileMajorPart==22&&v.FileMinorPart>=13)return exe;
        }
        throw new IOException("未找到可用的 Node.js。请安装 Node.js 22.13 或更新的长期支持版后重新打开拾光。");
    }
    // Keep the PEM layout used by start.ps1. Never replace an existing key or
    // import a certificate into the Windows trust store.
    static void EnsureCertificate(string dir){
        string file=Path.Combine(dir,"local.pem");
        if(File.Exists(file)||!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("SG_CERT")))return;
        using(var rsa=new RSACng(2048)){
            var request=new CertificateRequest("CN=Shiguang Todo Sync",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
            var now=DateTimeOffset.UtcNow;
            using(var cert=request.CreateSelfSigned(now.AddDays(-1),now.AddYears(5))){
                var format=Base64FormattingOptions.InsertLineBreaks;
                var pem=String.Join("\n",new[]{"-----BEGIN PRIVATE KEY-----",
                    Convert.ToBase64String(rsa.Key.Export(CngKeyBlobFormat.Pkcs8PrivateBlob),format),
                    "-----END PRIVATE KEY-----","-----BEGIN CERTIFICATE-----",
                    Convert.ToBase64String(cert.RawData,format),"-----END CERTIFICATE-----",""});
                string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
                try{
                    File.WriteAllText(tmp,pem,Encoding.ASCII);
                    try{File.Move(tmp,file);}catch(IOException){if(!File.Exists(file))throw;}
                }finally{if(File.Exists(tmp))File.Delete(tmp);}
            }
        }
    }
    static readonly string[] Scripts={"server.js","connect.js","merge.js"};
    static void Extract(string dir){
        Directory.CreateDirectory(dir);
        foreach(var name in Scripts){
            using(var source=typeof(MobileService).Assembly.GetManifestResourceStream("mobile."+name)){
                if(source==null)throw new IOException("当前版本缺少内置同步服务，请重新安装互通版。");
                using(var dest=new FileStream(Path.Combine(dir,name),FileMode.CreateNew,FileAccess.Write))
                    source.CopyTo(dest);
            }
        }
    }
    static void Cleanup(string dir){
        try{
            foreach(var name in Scripts)File.Delete(Path.Combine(dir,name));
            Directory.Delete(dir,false);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    MobileConnection Verify(MobileConnection info,string expected){
        if(info==null||!Local(info.url))throw new IOException("未能读取本机同步地址，请检查同步目录权限。");
        if(!String.IsNullOrEmpty(expected)&&expected!=info.url)
            throw new IOException("本机服务证书已变化。请核实后退出同步账号并重新登录。");
        return info;
    }
    internal MobileConnection Ensure(string expected){
        if(!Local(expected))return null;
        lock(gate){
            if(disposed)throw new ObjectDisposedException("MobileService");
            if(child!=null&&!child.HasExited)return Verify(ReadConnection(),expected);
            StopOwned();
            var existing=ReadConnection();
            if(existing!=null&&Local(existing.url)&&MobileEndpoint.IsLocalService(existing.url))
                return Verify(existing,expected);
            var runtime=Runtime();
            Directory.CreateDirectory(folder);
            EnsureCertificate(folder);
            // All three modules are loaded before READY. Run from a private,
            // unique staging directory and discard only those files afterwards.
            string dir=Path.Combine(folder,"run-"+Guid.NewGuid().ToString("N"));
            try{
                Extract(dir);
                var info=new ProcessStartInfo(runtime,"\""+Path.Combine(dir,"server.js")+"\" \""+folder+
                    "\" "+host+" "+port+" --managed"){
                    WorkingDirectory=folder,UseShellExecute=false,CreateNoWindow=true,
                    WindowStyle=ProcessWindowStyle.Hidden,RedirectStandardInput=true,
                    RedirectStandardOutput=true,RedirectStandardError=true
                };
                info.EnvironmentVariables.Remove("NODE_OPTIONS");
                info.EnvironmentVariables.Remove("NODE_PATH");
                var process=Process.Start(info);
                child=process;
                var errors=process.StandardError.ReadToEndAsync();
                var ready=process.StandardOutput.ReadLineAsync();
                if(!ready.Wait(10000))throw new IOException("本机同步服务启动超时，请稍后重试。");
                if(ready.Result!="SHIGUANG_READY"){
                    var reason=errors.Wait(1000)?errors.Result:"";
                    if(reason.Contains("SHIGUANG_ERROR EADDRINUSE"))
                        throw new IOException("同步端口 "+port+" 已被占用，请稍后重试。");
                    throw new IOException("本机同步服务启动失败，请检查证书有效期、系统时间和数据目录权限。");
                }
                return Verify(ReadConnection(),expected);
            }catch{StopOwned();throw;}
            finally{Cleanup(dir);}
        }
    }
    void StopOwned(){
        var process=child;child=null;
        if(process==null)return;
        try{
            if(!process.HasExited){
                // The server also gets EOF if Windows closes this app abruptly.
                try{process.StandardInput.Close();}catch(IOException){}
                if(!process.WaitForExit(3000))process.Kill();
            }
        }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        finally{process.Dispose();}
    }
    internal void Stop(){lock(gate)StopOwned();}
    public void Dispose(){lock(gate){disposed=true;StopOwned();}}
}
}
