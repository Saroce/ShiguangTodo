// Exercise the very same embedded service and HTTPS client shipped in the Windows EXE.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

static class ManagedE2E {
    static readonly BindingFlags View=BindingFlags.Public|BindingFlags.NonPublic;
    static Type service,endpoint;
    static string folder,config;
    static int port;
    static object Call(object instance,string method,params object[] args){
        var type=instance as Type;
        var flags=View|BindingFlags.InvokeMethod|(type==null?BindingFlags.Instance:BindingFlags.Static);
        return (type??instance.GetType()).InvokeMember(method,flags,null,type==null?instance:null,args);
    }
    static IDisposable Create(){
        return (IDisposable)Activator.CreateInstance(service,View|BindingFlags.Instance,null,
            new object[]{folder,"127.0.0.1",port},null);
    }
    static void Ensure(object owner,string expected){
        Call(owner,"Ensure",expected);
    }
    static void Check(bool ok,string message){
        if(!ok)throw new Exception(message);
    }
    static Dictionary<string,object> Pairing(){
        var data=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(config));
        Check(((string)data["url"]).StartsWith("https://127.0.0.1:"+port+"#"),"Expected a loopback-only service");
        return data;
    }
    static void CheckStopped(){
        Check(SpinWait.SpinUntil(()=>{
            using(var probe=new TcpClient()){
                try{probe.Connect(IPAddress.Loopback,port);return false;}
                catch(SocketException ex){return ex.SocketErrorCode==SocketError.ConnectionRefused;}
            }
        },5000),"Owned server stayed open after shutdown");
    }
    static void Occupied(){
        var listener=new TcpListener(IPAddress.Loopback,0);
        listener.ExclusiveAddressUse=true;
        listener.Start();
        try{
            port=((IPEndPoint)listener.LocalEndpoint).Port;
            bool blocked=false;
            using(var host=Create()){
                try{Ensure(host,null);}
                catch(TargetInvocationException ex){
                    if(!(ex.InnerException is IOException))throw;
                    blocked=true;
                }
            }
            Check(blocked&&!File.Exists(config),"An occupied port must not be reported as ready");
            Console.WriteLine("PASS  Occupied loopback port refused");
        }finally{listener.Stop();}
    }
    static object Read(object instance,string key){
        return instance.GetType().InvokeMember(key,View|BindingFlags.Instance|BindingFlags.GetProperty|BindingFlags.GetField,
            null,instance,null);
    }
    static void Run(Assembly app){
        service=app.GetType("Shiguang.MobileService",true);
        endpoint=app.GetType("Shiguang.MobileEndpoint",true);
        folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"隔离 服务");
        Check(!Directory.Exists(folder),"Use the test runner with an isolated directory");
        Directory.CreateDirectory(folder);
        config=Path.Combine(folder,"connect.json");
        Occupied();
        string url,password=Guid.NewGuid().ToString("N");
        object account,local;
        const string name="host_test";
        using(var owner=Create()){
            Check(!(bool)Call(owner,"Local","https://192.168.44.20:"+port+"#"+new string('a',32)),
                "A remote sync account should not start this computer's service");
            Parallel.For(0,4,i=>Ensure(owner,null));
            var first=Pairing();
            url=(string)first["url"];
            string invite=(string)first["invite"];
            Check(!String.IsNullOrEmpty(invite),"First start did not provide an invitation");
            Ensure(owner,url);
            Check((string)Pairing()["invite"]==invite,"Repeated startup replaced the pending invitation");
            string wrong=url.Substring(0,url.Length-1)+(url.EndsWith("a")?"b":"a");
            bool rejected=false;
            try{Ensure(owner,wrong);}catch(TargetInvocationException ex){rejected=ex.InnerException is IOException;}
            Check(rejected,"An unexpected certificate must not replace the saved pin");
            account=Call(endpoint,"Login",url,name,password,invite);
            local=Call(app.GetType("Shiguang.MobileCodec",true),"Encode",Call(app.GetType("Shiguang.Book",true),"New"));
            var initial=Call(endpoint,"Sync",account,local,null,null);
            Check((string)Read(initial,"revision")=="1","Initial sync was not persisted");
            Console.WriteLine("PASS  Concurrent automatic startup, registration and initial sync");
            using(var borrower=Create()){
                Ensure(borrower,url);
                Call(borrower,"Stop");
            }
            var login=Call(endpoint,"Login",url,name,password,null);
            Call(endpoint,"Logout",login);
            Console.WriteLine("PASS  A second instance reused the listener without taking ownership");
            Call(owner,"Stop");
            CheckStopped();
        }
        // A leftover connection file must not suppress startup or restore an old invite.
        File.WriteAllText(config,new JavaScriptSerializer().Serialize(new{
            url,invite="BAD00000",addresses=new string[0],qrs=new string[0]}));
        using(var next=Create()){
            Ensure(next,url);
            var current=Pairing();
            Check((string)current["url"]==url&&(string)current["invite"]=="","Stale connection file or changed pin");
            var login=Call(endpoint,"Login",url,name,password,null);
            Check((string)Read(account,"UserId")==(string)Read(login,"UserId"),"Account changed after restart");
            var result=Call(endpoint,"Sync",account,local,null,null);
            Check((string)Read(result,"revision")=="1","Old session did not recover the original snapshot");
            Call(endpoint,"Logout",login);
            Call(endpoint,"Logout",account);
        }
        CheckStopped();
        Console.WriteLine("PASS  Restart preserved the certificate, account and old session, then disposed the listener");
    }
    public static int Main(string[] args){
        try{Run(Assembly.LoadFrom(args[0]));return 0;}
        catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
