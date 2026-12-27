using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    void MobileSyncTests(){
        var pin=new string('a',32);
        var address="https://127.0.0.1:43861#"+pin;
        Assert(MobileEndpoint.Address(address)==address&&
            MobileEndpoint.Address("https://192.168.1.8:1234/#"+pin.ToUpperInvariant()).EndsWith("#"+pin)&&
            MobileEndpoint.Fingerprint(Encoding.ASCII.GetBytes("abc"))=="ba7816bf8f01cfea414140de5dae2223",
            "sync certificate fingerprint and canonical LAN addresses");
        foreach(var s in new[]{"https://192.168.1.1:1234","http://127.0.0.1:1234#"+pin,
            "https://172.32.0.1:1234#"+pin,"https://10.0.0.1:65536#"+pin,"https://127.0.0.1:443/x#"+pin,
            "https://localhost:443#"+pin,"https://127.1:443#"+pin,address+"1"}){
            try{MobileEndpoint.Address(s);throw new Exception("unsafe sync address accepted");}
            catch(InvalidDataException){}
        }
        Assert(true,"sync refuses missing pins, external networks, aliases, paths and plaintext HTTP");
        var dir=Path.Combine(root,"mobile-sync-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var book=Book.New();
        var item=new Entry{Title="同步前",Day="2026-10-28",Cat=book.Categories[0].Id};
        book.Items.Add(item);
        var wire=MobileCodec.Encode(book);
        var a=new MobileAccount{Address=address,Username="offline_test",UserId="id",Token=new string('3',64),
            Baseline=wire,Automatic=true,Folder=dir};
        a.Save(dir);
        var saved=MobileAccount.Load(dir);
        var bytes=File.ReadAllBytes(Path.Combine(dir,"mobile-session.bin"));
        Assert(saved.Token==a.Token&&saved.Automatic&&saved.Baseline==wire&&!Encoding.UTF8.GetString(bytes).Contains(a.Token),
            "Windows current-user protected session persists token and merge baseline without plaintext");
        saved.Token=null;saved.Automatic=false;saved.Save(dir);
        saved=MobileAccount.Load(dir);
        Assert(!saved.Connected()&&!saved.Automatic&&saved.Baseline==wire,
            "logout removes bearer token and retains the baseline for same-account login");
        var request=MobileEndpoint.SyncBody(wire,wire,new Dictionary<string,string>{{"a\"b","local"}},"42");
        var raw=(Dictionary<string,object>)MobileEndpoint.Json().DeserializeObject(request);
        Assert(raw["base"] is Dictionary<string,object>&&raw["local"] is Dictionary<string,object>&&
            (string)((Dictionary<string,object>)raw["choices"])["a\"b"]=="local"&&(string)raw["revision"]=="42",
            "conflict choices are escaped and bound to the reviewed server revision");
        var previous=data;
        var sent=MobileCodec.Decode(wire,book);
        sent.Items.Add(new Entry{Title="发送后又删除",Day=item.Day,Cat=item.Cat});
        var payload=MobileCodec.Encode(sent);
        sent.Items[0].Note="另一端的新记录";
        var staged=AcceptedMobile(a,payload,MobileCodec.Encode(sent),true);
        Assert(previous==data&&a.Baseline==wire&&staged.Baseline==payload&&staged.LastSync==null,
            "in-flight edits keep the local book and stage the acknowledged payload for the next merge");
        var addresses=new[]{address.Replace("127.0.0.1","192.168.10.123"),address.Replace("127.0.0.1","10.0.0.5")};
        var config=MobileEndpoint.Json().Deserialize<MobileConnection>(
            MobileEndpoint.Json().Serialize(new {url=address,invite="TESTONLY",addresses}));
        var panel=PhoneConnectionPanel(a,config);
        Shot(panel,"mobile-pairing",486,202);
        var selector=ChildrenOf<ComboBox>(panel).Single();
        var text=ChildrenOf<TextBox>(panel).Single(t=>t.IsReadOnly);
        Assert(text.Text==addresses[0]&&text.Text!=config.url,"pairing shows a phone LAN address instead of loopback");
        selector.SelectedIndex=1;
        Assert(text.Text==addresses[1]&&!text.Text.Contains(config.invite),"adapter selection changes only the shareable address");
        Database.CheckMobileWrite(dir,book,Assert);
    }
}
partial class Database {
    internal static void CheckMobileWrite(string dir,Book book,Action<bool,string> check){
        using(var db=new Database(dir)){
            db.Save(book);
            var incoming=MobileCodec.Decode(MobileCodec.Encode(book),book);
            incoming.Items[0].Title="收到的更改";
            db.Run("CREATE TRIGGER deny_mobile BEFORE INSERT ON entries BEGIN SELECT RAISE(ABORT,'test'); END");
            bool denied=false;
            try{db.ApplyMobile(book,incoming);}catch(IOException){denied=true;}
            check(denied&&db.Load().Items.Single().Title=="同步前","failed sync write leaves the local SQLite book intact");
            db.Run("DROP TRIGGER deny_mobile");
            db.ApplyMobile(book,incoming);
            var backup=db.file+".before-sync.bak";
            check(db.Load().Items.Single().Title=="收到的更改"&&ReadBackup(backup).Items.Single().Title=="同步前",
                "sync saves validated remote edits and a readable rolling rollback point");
            db.ApplyMobile(incoming,book);
            check(ReadBackup(backup).Items.Single().Title=="收到的更改",
                "next sync replaces only the dedicated rollback copy");
        }
    }
}
}
