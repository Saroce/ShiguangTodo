using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

namespace Shiguang {
public class Category {
    public string Id = Guid.NewGuid().ToString("N"), Name, Color;
    public int Goal; // weekly minutes
}
public class Entry {
    public string Id=Guid.NewGuid().ToString("N"), Title="", Cat, Day, Original, Note="", Series, StartedAt, DoneAt;
    public int Start=-1, Estimate=30, Status, Priority, Remind=-1;
    public bool Notified, Customized;
    public int Order;
    public string DeletedAt, DeleteGroup;
    public List<string> History=new List<string>();
    public Entry Copy(){
        var other=(Entry)MemberwiseClone();
        other.Seconds=new Dictionary<string,long>(Seconds);
        other.History=new List<string>(History);
        return other;
    }
    public void Record(string message){Record(message,DateTime.Now);}
    public void Record(string message,DateTime at){
        History.Add(at.ToString("yyyy-MM-dd HH:mm:ss")+"   "+message);
    }
    public Entry PlanFor(DateTime d){
        return new Entry{Title=Title,Cat=Cat,Day=Book.Key(d),Original=Book.Key(d),Start=Start,
            Estimate=Estimate,Remind=Remind,Note=Note,Priority=Priority};
    }
    public long Running; // UTC ticks
    public Dictionary<string,long> Seconds = new Dictionary<string,long>();
    public long Logged { get {return Seconds.Values.Sum();} }
    public bool IsOverdue(DateTime now) {
        return Status<2&&Running==0&&Book.Date(Day)<now.Date;
    }
    public long DeadlineUtc() {
        // Earlier versions could have logged part of the budget before this run.
        return Running==0||Estimate<=0 ? long.MaxValue :
            Running+Math.Max(0,Estimate*60L-Logged)*TimeSpan.TicksPerSecond;
    }
    public long Elapsed(DateTime now) {
        return Running==0 ? 0 : Math.Max(0,(Math.Min(now.ToUniversalTime().Ticks,DeadlineUtc())-Running)/TimeSpan.TicksPerSecond);
    }
    internal void FinishTimer(DateTime now) {
        if(Running==0)return;
        long end=Math.Max(Running,Math.Min(now.ToUniversalTime().Ticks,DeadlineUtc()));
        StartedAt=new DateTime(Running,DateTimeKind.Utc).ToLocalTime().ToString("s");
        DoneAt=new DateTime(end,DateTimeKind.Utc).ToLocalTime().ToString("s");
        // Split whole elapsed seconds at local midnight without losing a second to rounding.
        end=(Running/TimeSpan.TicksPerSecond+Elapsed(now))*TimeSpan.TicksPerSecond;
        DateTime cursor=new DateTime(Running/TimeSpan.TicksPerSecond*TimeSpan.TicksPerSecond,DateTimeKind.Utc);
        while(cursor.Ticks<end) {
            var local=cursor.ToLocalTime();
            long next=Math.Min(end,local.Date.AddDays(1).ToUniversalTime().Ticks);
            string key=Book.Key(local);
            if(!Seconds.ContainsKey(key)) Seconds[key]=0;
            Seconds[key]+=(next-cursor.Ticks)/TimeSpan.TicksPerSecond;
            cursor=new DateTime(next,DateTimeKind.Utc);
        }
        Running=0;
    }
    public Entry Snapshot(DateTime now) {
        if(Running==0)return this;
        var copy=(Entry)MemberwiseClone();
        copy.Seconds=new Dictionary<string,long>(Seconds);
        copy.FinishTimer(now);return copy;
    }
}
public class Place {
    public double X,Y,W,H;
    public int Mode=0;
    public bool Locked, Hidden;
}
public class Book {
    public List<Entry> Items=new List<Entry>();
    public List<Entry> Trash=new List<Entry>(), Templates=new List<Entry>();
    public bool NotifyFinish=true, SoundFinish, CarryPrompt=true;
    public int BackupDays=30;
    public string LastCarryPrompt;
    internal Book SettingsSnapshot(){
        var b=(Book)MemberwiseClone();
        b.Items=new List<Entry>();b.Trash=new List<Entry>();b.Templates=new List<Entry>();
        return b;
    }
    // Share one lookup during a refresh. Never cache across edits or timer ticks.
    ILookup<string,Entry> days;
    internal void Render(Action render){
        var previous=days;
        try{days=Items.ToLookup(x=>x.Day);render();}
        finally{days=previous;}
    }
    internal ILookup<string,Entry> ByDay(){return days??Items.ToLookup(x=>x.Day);}
    public List<Category> Categories=new List<Category>();
    public Dictionary<string,Place> Windows=new Dictionary<string,Place>();
    public double Glass=.89;
    public bool Fold, Dark;
    public List<string> Pins=new List<string>();
    public static string Key(DateTime d){return d.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);}
    public static DateTime Date(string key){return DateTime.ParseExact(key,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);}
    public static DateTime Monday(DateTime d){return d.Date.AddDays(-(((int)d.DayOfWeek+6)%7));}
    public static Book New(){
        Book b=new Book();
        b.Categories.Add(new Category{Name="工作",Color="#398FE6",Goal=1080});
        b.Categories.Add(new Category{Name="学习",Color="#35B98B",Goal=480});
        b.Categories.Add(new Category{Name="生活",Color="#F5994D",Goal=240});
        return b;
    }
    public Category Cat(string id){return Categories.FirstOrDefault(c=>c.Id==id);}
    // A manually selected "进行中" also occupies the single active slot.
    // Prefer a live timer if an older database contains both kinds of entry.
    public Entry ActiveTask(){
        return Items.FirstOrDefault(t=>t.Running!=0)??Items.FirstOrDefault(t=>t.Status==1);
    }
    public bool CanActivate(Entry e){
        var active=ActiveTask();
        return active==null||active==e;
    }
    public IEnumerable<Entry> ForDay(DateTime day,string cat=null){
        var key=Key(day);
        var entries=days!=null?days[key]:Items.Where(e=>e.Day==key);
        return entries.Where(e=>cat==null || cat==e.Cat)
          .OrderBy(e=>e.Status>=2?3:e.Running!=0?0:e.Status==1?1:2)
          .ThenBy(e=>e.Order==0?int.MaxValue:e.Order)
          .ThenByDescending(e=>e.Priority).ThenBy(e=>e.Start<0?1441:e.Start);
    }
    public bool StartTimer(Entry e,DateTime now){
        if(e.Status>=2||e.Running!=0||!CanActivate(e)||(e.Estimate>0&&e.Logged>=e.Estimate*60L))return false;
        e.Status=1;e.StartedAt=e.DoneAt=null;e.Running=now.ToUniversalTime().Ticks;
        e.Record("开始计时",now);
        return true;
    }
    public bool CompleteDue(DateTime now){
        long utc=now.ToUniversalTime().Ticks;
        bool changed=false;
        foreach(var e in Items){
            if(e.Running==0||utc<e.DeadlineUtc())continue;
            SetStatus(e,2,now);
            changed=true;
        }
        return changed;
    }
    public void SetStatus(Entry e,int state,DateTime now){
        if(state==1&&!CanActivate(e))return;
        if(e.Running!=0){
            if(state!=2)return;
            e.FinishTimer(now);
            e.Record("计时结束   "+e.StartedAt.Replace("T"," ")+" 至 "+e.DoneAt.Replace("T"," "),DateTime.ParseExact(e.DoneAt,"s",System.Globalization.CultureInfo.InvariantCulture));
        }
        else if(e.Status!=state){
            if(state!=2){
                if(e.StartedAt!=null&&e.DoneAt!=null&&!e.History.Any(x=>x.Contains(e.StartedAt.Replace("T"," "))))
                    e.Record("原计时   "+e.StartedAt+" 至 "+e.DoneAt,now);
                e.StartedAt=e.DoneAt=null;
            }else e.DoneAt=now.ToString("s");
            e.Record(new[]{"未开始","进行中","已完成","已取消"}[state],now);
        }
        e.Status=state;
    }
    public bool NeedsSettlement(Entry e,int minutes,DateTime now){
        return e.Running!=0&&minutes>0&&(e.Logged+e.Elapsed(now))>=minutes*60L;
    }
    public void ChangeEstimate(Entry e,int minutes,DateTime now){
        // Always settle against the original deadline before assigning a shorter budget.
        if(e.Running!=0&&(now.ToUniversalTime().Ticks>=e.DeadlineUtc()||NeedsSettlement(e,minutes,now)))
            SetStatus(e,2,now);
        e.Estimate=minutes;
    }
    public void Repeat(Entry e,int rule,DateTime until){
        if(rule==0)return;
        e.Series=Guid.NewGuid().ToString("N");
        var start=Date(e.Day);
        for(int i=1;;i++){
            DateTime day=rule==4?start.AddMonths(i):start.AddDays(rule==3?7*i:i);
            if(day>until)break;
            if(rule==2 && (day.DayOfWeek==DayOfWeek.Saturday || day.DayOfWeek==DayOfWeek.Sunday))continue;
            var copy=e.PlanFor(day);copy.Series=e.Series;Items.Add(copy);
        }
    }
}
public class Report {
    public List<Entry> Plans;
    public Dictionary<string,Dictionary<string,long>> Daily = new Dictionary<string,Dictionary<string,long>>();
    public int Done, Count, Planned;
    public long Total;
    public long ByCat(string id){return Daily.Values.Sum(d=>d.ContainsKey(id)?d[id]:0L);}
    public Report(Book b,DateTime from,DateTime to,string cat,DateTime now){
        var all=b.Items.Where(x=>cat==null||x.Cat==cat).ToList();
        for(var d=from.Date;d<=to.Date;d=d.AddDays(1))Daily[Book.Key(d)]=new Dictionary<string,long>();
        Plans=all.Where(t=>Daily.ContainsKey(t.Day)&&t.Status!=3).ToList();
        Planned=Plans.Sum(t=>t.Estimate);Done=Plans.Count(t=>t.Status==2);Count=Plans.Count;
        foreach(var t in all)foreach(var p in t.Snapshot(now).Seconds){
            Dictionary<string,long> day;
            if(!Daily.TryGetValue(p.Key,out day))continue;
            if(!day.ContainsKey(t.Cat))day[t.Cat]=0;
            day[t.Cat]+=p.Value;Total+=p.Value;
        }
    }
}
}
