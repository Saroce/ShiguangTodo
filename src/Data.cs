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
    public string Id=Guid.NewGuid().ToString("N"), Title="", Cat, Day, Original, Note="", Series, DoneAt;
    public int Start=-1, Estimate=30, Status, Priority, Remind=-1;
    public bool Notified;
    public long Running; // UTC ticks
    public Dictionary<string,long> Seconds = new Dictionary<string,long>();
    public long Logged { get {return Seconds.Values.Sum();} }
    public long Elapsed(DateTime now) {
        return Running==0 ? 0 : Math.Max(0,(now.ToUniversalTime().Ticks-Running)/TimeSpan.TicksPerSecond);
    }
    public void Pause(DateTime now) {
        if(Running==0)return;
        long end=Running+Elapsed(now)*TimeSpan.TicksPerSecond;
        DateTime cursor=new DateTime(Running,DateTimeKind.Utc);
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
        copy.Pause(now);return copy;
    }
}
public class Place {
    public double X,Y,W,H;
    public int Mode=0;
    public bool Locked, Hidden;
}
public class Book {
    public List<Entry> Items=new List<Entry>();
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
    public IEnumerable<Entry> ForDay(DateTime day,string cat=null){
        var key=Key(day);
        return Items.Where(e=>e.Day==key && (cat==null || cat==e.Cat))
          .OrderBy(e=>e.Status>=2?3:e.Running!=0?0:e.Status==1?1:2)
          .ThenByDescending(e=>e.Priority).ThenBy(e=>e.Start<0?1441:e.Start);
    }
    public void ToggleTimer(Entry e,DateTime now){
        bool start=e.Running==0;
        foreach(var t in Items.Where(x=>x.Running!=0))t.Pause(now);
        if(start){e.Status=1;e.DoneAt=null;e.Running=now.ToUniversalTime().Ticks;}
    }
    public void SetStatus(Entry e,int state,DateTime now){
        if(state!=1)e.Pause(now);
        if(state!=2)e.DoneAt=null;
        else if(e.Status!=2)e.DoneAt=now.ToString("s");
        e.Status=state;
    }
    public void Repeat(Entry e,int rule,DateTime until){
        if(rule==0)return;
        e.Series=Guid.NewGuid().ToString("N");
        var start=Date(e.Day);
        for(int i=1;;i++){
            DateTime day=rule==4?start.AddMonths(i):start.AddDays(rule==3?7*i:i);
            if(day>until)break;
            if(rule==2 && (day.DayOfWeek==DayOfWeek.Saturday || day.DayOfWeek==DayOfWeek.Sunday))continue;
            Items.Add(new Entry{Title=e.Title,Cat=e.Cat,Day=Key(day),Original=Key(day),Start=e.Start,
                Estimate=e.Estimate,Remind=e.Remind,Series=e.Series,Note=e.Note,Priority=e.Priority});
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
// The entire personal dataset is one atomic, versioned SQLite document. No user text in SQL.
class Database : IDisposable {
    const string Dll="winsqlite3.dll";
    [DllImport(Dll,CharSet=CharSet.Unicode)] static extern int sqlite3_open16(string name,out IntPtr db);
    [DllImport(Dll)] static extern int sqlite3_close(IntPtr db);
    [DllImport(Dll,CharSet=CharSet.Unicode)] static extern int sqlite3_prepare16_v2(IntPtr db,string sql,int size,out IntPtr stmt,IntPtr tail);
    [DllImport(Dll,CharSet=CharSet.Unicode)] static extern int sqlite3_bind_text16(IntPtr stmt,int i,string value,int size,IntPtr copy);
    [DllImport(Dll)] static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Dll)] static extern IntPtr sqlite3_column_text16(IntPtr stmt,int i);
    [DllImport(Dll)] static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(Dll)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
    IntPtr db;
    string file;
    JavaScriptSerializer codec = new JavaScriptSerializer{MaxJsonLength=128*1024*1024};
    public Database(string path){
        Directory.CreateDirectory(path);file=Path.Combine(path,"shiguang.db");
        try{
            Check(sqlite3_open16(file,out db));
            Run("CREATE TABLE IF NOT EXISTS state(id INTEGER PRIMARY KEY, data TEXT NOT NULL)");
        }catch{Dispose();throw;}
    }
    void Check(int code){if(code!=0)throw new IOException("SQLite "+code+" "+Marshal.PtrToStringUni(sqlite3_errmsg16(db)));}
    string Run(string sql,string value=null){
        IntPtr stmt;
        Check(sqlite3_prepare16_v2(db,sql,-1,out stmt,IntPtr.Zero));
        try {
            if(value!=null)Check(sqlite3_bind_text16(stmt,1,value,-1,new IntPtr(-1)));
            int rc=sqlite3_step(stmt);
            if(rc==100)return Marshal.PtrToStringUni(sqlite3_column_text16(stmt,0));
            if(rc!=101)Check(rc);return null;
        }finally{sqlite3_finalize(stmt);}
    }
    public Book Load(){
        var json=Run("SELECT data FROM state WHERE id=1");
        return json==null?Book.New():codec.Deserialize<Book>(json);
    }
    public void Save(Book b){
        Run("INSERT OR REPLACE INTO state VALUES(1,?)",codec.Serialize(b));
        string dest=file+"."+DateTime.Today.ToString("yyyyMMdd")+".bak";
        if(!File.Exists(dest))File.Copy(file,dest);
    }
    public void Backup(string dest){File.Copy(file,dest,true);}
    public void VerifyCopy(Database copy){
        const string sql="SELECT data FROM state WHERE id=1";
        string state=Run(sql);
        if(state==null||copy.Run("PRAGMA quick_check")!="ok"||copy.Run(sql)!=state)
            throw new IOException("新数据库校验未通过。");
        copy.Load();
        copy.Run("BEGIN IMMEDIATE");copy.Run("ROLLBACK");
    }
    public void Dispose(){if(db!=IntPtr.Zero){sqlite3_close(db);db=IntPtr.Zero;}}
}
}
