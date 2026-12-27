// Compiled with the production Windows sources by win-e2e.js. No UI or user profile.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Shiguang {
static class WinE2E {
    static void Check(bool ok,string description){
        if(!ok)throw new Exception(description);
    }
    static Book Fixture(){
        var b=Book.New();
        b.GlobalQuickAdd=true;b.Dark=true;b.BackupDays=7;b.UsePomodoro=true;
        b.Rhythm.Focus=1;b.Rhythm.Short=1;
        var start=new DateTime(2026,7,14,23,59,30,DateTimeKind.Local).AddTicks(127);
        var task=new Entry{Title="电脑任务 📅",Cat=b.Categories[0].Id,Day=Book.Key(start),Estimate=2};
        task.Steps.Add(new CheckStep{Title="读一页"});
        b.Items.Add(task);
        Check(b.StartTimer(task,start,true)&&task.SkipBreak(start.AddSeconds(65)),"Windows timer setup");
        return b;
    }
    static Book Install(MobileAccount account,Database db,Book old,MobileReply reply){
        Check(reply.conflicts==null,"unexpected sync conflict");
        var incoming=MobileCodec.Decode(reply.Encoded,old);
        db.ApplyMobile(old,incoming);
        var saved=db.Load();
        Check(saved.Dark&&saved.GlobalQuickAdd&&saved.BackupDays==7,"desktop preferences lost");
        account.Baseline=MobileCodec.Encode(saved);
        return saved;
    }
    static void Run(string dir,TextReader input,TextWriter output){
        var config=MobileEndpoint.Json().Deserialize<Dictionary<string,string>>(input.ReadLine());
        string address=config["address"];
        Check(address.StartsWith("https://127.0.0.1:",StringComparison.Ordinal),"loopback only");
        string wrong=address.Substring(0,address.Length-1)+(address.EndsWith("f")?"0":"f");
        bool rejected=false;
        try{MobileEndpoint.Login(wrong,config["username"],config["password"],config["invite"]);}
        catch(IOException){rejected=true;}
        Check(rejected,"Windows accepted the incorrect pin");
        var account=MobileEndpoint.Login(address,config["username"],config["password"],config["invite"]);
        using(var db=new Database(dir)){
            var b=Fixture();
            db.Save(b);
            var first=MobileEndpoint.Sync(account,MobileCodec.Encode(b),null,null);
            b=Install(account,db,b,first);
            output.WriteLine(account.Baseline);

            b.Items[0].Note="电脑离线备注";
            Check(input.ReadLine()=="merge","missing mobile edit");
            var second=MobileEndpoint.Sync(account,MobileCodec.Encode(b),null,null);
            b=Install(account,db,b,second);
            var desktop=b.Items.Single(e=>e.Title=="电脑任务 📅");
            var phone=b.Items.Single(e=>e.Title=="手机任务 🌙");
            Check(desktop.Status==2&&desktop.Steps.Single().Done&&desktop.Note=="电脑离线备注"&&
                desktop.Seconds["2026-07-14"]==30&&desktop.Seconds["2026-07-15"]==90,"cross-device timer settlement");
            Check(b.ActiveTask()==phone&&phone.Pomodoro.Skips.Single().Wall==65&&phone.SnoozeUtc>0&&
                b.ChildrenOfTask(phone.Id).Single().Inbox&&b.Templates.Count==1&&b.Trash.Count==1&&
                b.Habits.Single().Days.Single()=="2026-07-15"&&b.SmartLists.Single().Category==phone.Cat,
                "Android records did not survive SQLite");
            output.WriteLine(account.Baseline);

            desktop.Title="电脑改名";
            Check(input.ReadLine()=="conflict","missing concurrent edit");
            var local=MobileCodec.Encode(b);
            var conflict=MobileEndpoint.Sync(account,local,null,null);
            Check(conflict.conflicts!=null&&conflict.conflicts.Length==1,"expected a single conflict");
            var choice=new Dictionary<string,string>{{conflict.conflicts[0].key,"remote"}};
            var solved=MobileEndpoint.Sync(account,local,choice,conflict.revision);
            b=Install(account,db,b,solved);
            Check(b.Items.Any(e=>e.Title=="手机改名"),"conflict selection was lost");
            account.Probe=solved.revision;
            var clean=MobileEndpoint.Sync(account,account.Baseline,null,null);
            Check(clean.unchanged&&clean.Encoded==account.Baseline&&clean.revision==solved.revision,"no-op sync changed revision");
            MobileEndpoint.Logout(account);
            bool expired=false;
            try{MobileEndpoint.Sync(account,account.Baseline,null,null);}
            catch(MobileExpired){expired=true;}
            Check(expired,"Windows logout left a valid session");
            output.WriteLine(account.Baseline);
        }
    }
    public static int Main(){
        var utf8=new UTF8Encoding(false,true);
        using(var input=new StreamReader(Console.OpenStandardInput(),utf8))
        using(var output=new StreamWriter(Console.OpenStandardOutput(),utf8){AutoFlush=true}){
            try{
                Run(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"windows-db"),input,output);
                return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
    }
}
}
