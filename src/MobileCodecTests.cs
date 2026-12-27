using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace Shiguang {
partial class App {
    void MobileCodecTests(){MobileCodecChecks.Run(root,Assert);}
}

static class MobileCodecChecks {
    static Dictionary<string,object> First(Dictionary<string,object> root,string name){
        return (Dictionary<string,object>)((object[])root[name])[0];
    }
    static bool Refused(string json,Book current){
        try{MobileCodec.Decode(json,current);return false;}
        catch(InvalidDataException){return true;}
        catch(IOException){return true;}
    }
    internal static void Run(string testRoot,Action<bool,string> check){
        var b=Book.New();
        var cat=b.Categories[0].Id;
        b.TimerMode=Book.KeepTiming;b.UsePomodoro=true;b.Rhythm.Focus=1;
        b.Dark=true;b.Glass=.73;b.GlobalQuickAdd=true;b.BackupDays=91;b.LastCarryPrompt="private";
        var start=new DateTime(2026,7,14,23,59,30,DateTimeKind.Local).AddTicks(127);
        var day=Book.Key(start);
        var task=new Entry{Title="快速添加 🌕",Cat=cat,Day=day,Original=day,FocusDay=day,
            Note="多行\n<文字> \"粘贴\"",Start=1439,Remind=5,DueDay="2026-07-15",
            Tags=new List<string>{"音乐","Work"},Steps=new List<CheckStep>{new CheckStep{Title="第 1 步",Done=true}}};
        b.Items.Add(task);
        task.Seconds[day]=17;
        b.Items.Add(new Entry{Title="子任务",ParentId=task.Id,Inbox=true,Day=day,Cat=cat});
        b.Templates.Add(task.PlanFor(start));
        b.Trash.Add(new Entry{Day=day,Cat=cat,Title="回收",DeletedAt=start.ToString("s")});
        b.Habits.Add(new Habit{Title="步行",Since=day,WeeklyGoal=4,Days=new List<string>{day}});
        b.SmartLists.Add(new SmartList{Name="今日",Category=cat,Plan=1,Tags=new List<string>{"音乐"}});
        if(!b.StartTimer(task,start,true)||!task.SkipBreak(start.AddSeconds(65)))
            throw new Exception("mobile timer fixture");
        task.LastReminderUtc=task.Running+1;task.SnoozeUtc=task.Running+2;
        var wire=MobileCodec.Encode(b);
        var serializer=new JavaScriptSerializer();
        var fields=(Dictionary<string,object>)serializer.DeserializeObject(wire);
        var row=First(fields,"Items");
        check(fields.Count==9&&!fields.ContainsKey("Windows")&&!wire.Contains("private")&&
            !fields.ContainsKey("GlobalQuickAdd")&&!fields.ContainsKey("Dark")&&!fields.ContainsKey("BackupDays")&&
            !row.ContainsKey("Logged")&&typeof(Entry).GetFields().All(f=>row.ContainsKey(f.Name)),
            "mobile wire carries all entry fields and no desktop preferences or computed properties");
        check(new[]{"Running","LastReminderUtc","SnoozeUtc"}.All(k=>row[k] is string)&&
            (string)row["Running"]==task.Running.ToString()&&row["ExtraSeconds"] is int,
            "mobile UTC ticks travel as exact strings, including sub-millisecond precision");
        var local=Book.New();
        var old=local.Categories[0].Id;
        local.Categories[0].Name="旧分类";
        var place=new Place{X=31,Y=78};
        local.Categories.Add(b.Categories[0]);local.Pins.AddRange(new[]{cat,old});
        local.Windows[cat]=place;local.Windows[old]=new Place();local.Windows["todo"]=new Place();
        local.BackupDays=6;local.Glass=.5;local.NotifyFinish=false;
        var result=MobileCodec.Decode(wire,local);
        check(result.Pins.SequenceEqual(new[]{cat})&&result.Windows[cat]==place&&!result.Windows.ContainsKey(old)&&
            result.Windows.ContainsKey("todo")&&local.Pins.Count==2&&local.Windows.ContainsKey(old)&&
            !result.Dark&&!result.GlobalQuickAdd&&result.BackupDays==6&&result.Glass==.5&&!result.NotifyFinish,
            "mobile import preserves local preferences and live window bindings without mutating the preview source");
        var fresh=Book.New();
        var prior=fresh.Categories[0].Id;
        fresh.Pins.Add(prior);fresh.Windows[prior]=place;
        var aligned=MobileCodec.Decode(wire,fresh);
        check(aligned.Pins.Single()==cat&&aligned.Windows[cat]==place&&!aligned.Windows.ContainsKey(prior)&&
            fresh.Windows[prior]==place&&fresh.Pins.Single()==prior,
            "first sync remaps a desktop pin when equivalent built-in categories adopt another device's IDs");
        check(MobileCodec.Encode(result)==wire&&result.Items[0].Pomodoro.Skips.Single().Wall==65&&
            result.Items[0].Elapsed(start.AddSeconds(70))==65&&result.Items[0].SnoozeUtc==task.SnoozeUtc,
            "mobile round trip preserves task links, tags, steps, habits, smart lists and skipped breaks");
        var revision=MobileCodec.Revision(wire);
        result.Items[1].Title="编辑";
        check(revision.Length==64&&revision==MobileCodec.Revision(MobileCodec.Encode(b))&&
            revision!=MobileCodec.Revision(MobileCodec.Encode(result)),"mobile revision changes with shared data only");

        var changes=new Action<Dictionary<string,object>>[]{
            x=>x.Remove("Items"),x=>x["BackupDays"]=0,x=>x["TimerMode"]="1",
            x=>First(x,"Items").Remove("Id"),x=>First(x,"Items").Remove("Steps"),
            x=>First(x,"Items")["Running"]=task.Running,x=>First(x,"Items")["SnoozeUtc"]="1e3",
            x=>First(x,"Items")["LastReminderUtc"]="9999999999999999999",
            x=>First(x,"Items")["Id"]="__proto__",x=>First(x,"Items")["Cat"]="absent",
            x=>First(x,"Items")["Priority"]=false,x=>First(x,"Items")["Title"]="x\0y",
            x=>First(x,"Items")["Title"]=new string('x',121),x=>First(x,"Items")["Extra"]=1,
            x=>First(x,"Templates")["Id"]=task.Id,x=>First(x,"Templates")["Status"]=1,
            x=>First(x,"Trash")["DeletedAt"]=null,x=>First(x,"Habits")["Days"]=new[]{day,day},
            x=>First(x,"SmartLists")["State"]=9,x=>First(x,"Categories")["Goal"]=10081,
            x=>((Dictionary<string,object>)((object[])x["Items"])[1])["Status"]=1,
            x=>((Dictionary<string,object>)((object[])x["Items"])[1])["ParentId"]="orphan",
            x=>First(x,"Items")["Seconds"]=new Dictionary<string,long>{{day,-1}}
        };
        foreach(var change in changes){
            var broken=(Dictionary<string,object>)serializer.DeserializeObject(wire);
            change(broken);
            if(!Refused(serializer.Serialize(broken),local))throw new Exception("unsafe mobile payload: "+change.Method.Name);
        }
        check(Refused("",local)&&Refused("{",local)&&Refused("[]",local)&&local.Pins.Count==2&&local.Items.Count==0,
            "malformed, incomplete or conflicting mobile payloads do not touch the local book");
        var focus=Book.New();
        for(int i=0;i<4;i++)focus.Items.Add(new Entry{Title="重点",Day=day,Cat=focus.Categories[0].Id,FocusDay=day});
        bool refused=false;
        try{MobileCodec.Encode(focus);}catch(InvalidDataException ex){refused=ex.Message.Contains(day);}
        check(refused,"invalid preexisting focus limits identify the affected day before upload");
        var dir=Path.Combine(testRoot,"mobile-codec-"+Guid.NewGuid().ToString("N"));
        using(var db=new Database(dir)){
            db.Save(result);
            check(MobileCodec.Encode(db.Load())==MobileCodec.Encode(result),
                "mobile data persists through the Windows SQLite validation and reopen path");
        }
    }
}
}
