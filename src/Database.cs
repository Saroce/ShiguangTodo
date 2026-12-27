using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;

namespace Shiguang {
// One transaction covers settings, tasks, trash and templates. Keep a detached
// baseline: the editor mutates entries and their dictionaries in place.
partial class Database : IDisposable {
    const string Dll="winsqlite3.dll";
    // Keep the v2 tables. Older readers cannot account for breaks in an active
    // Pomodoro timer and would silently drop habit history on a settings write.
    const int Version=4;
    [DllImport(Dll,CharSet=CharSet.Unicode)] static extern int sqlite3_open16(string name,out IntPtr db);
    [DllImport(Dll)] static extern int sqlite3_open_v2(byte[] name,out IntPtr db,int flags,IntPtr vfs);
    [DllImport(Dll)] static extern int sqlite3_close(IntPtr db);
    [DllImport(Dll,CharSet=CharSet.Unicode)] static extern int sqlite3_prepare16_v2(IntPtr db,string sql,int size,out IntPtr stmt,IntPtr tail);
    [DllImport(Dll,CharSet=CharSet.Unicode)] static extern int sqlite3_bind_text16(IntPtr stmt,int i,string value,int size,IntPtr copy);
    [DllImport(Dll)] static extern int sqlite3_bind_int64(IntPtr stmt,int i,long value);
    [DllImport(Dll)] static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Dll)] static extern IntPtr sqlite3_column_text16(IntPtr stmt,int i);
    [DllImport(Dll)] static extern long sqlite3_column_int64(IntPtr stmt,int i);
    [DllImport(Dll)] static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(Dll)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
    IntPtr db;
    readonly string file;
    readonly bool newFile;
    readonly JavaScriptSerializer codec=new JavaScriptSerializer{MaxJsonLength=128*1024*1024};
    sealed class Row {
        public long Position;
        public Entry Entry;
        public Row(long pos,Entry entry){Position=pos;Entry=entry.Copy();}
    }
    static List<Entry>[] Groups(Book b){return new[]{b.Items,b.Trash,b.Templates};}
    Dictionary<string,Row>[] saved;
    string savedSettings;
    bool legacy,upgradeBackedUp;
    public Database(string path):this(Path.Combine(Directory.CreateDirectory(path).FullName,"shiguang.db"),false){}
    Database(string path,bool readOnly){
        file=Path.GetFullPath(path);
        newFile=!readOnly&&!File.Exists(file);
        try{
            if(readOnly)Check(sqlite3_open_v2(Encoding.UTF8.GetBytes(file+"\0"),out db,1,IntPtr.Zero));
            else Check(sqlite3_open16(file,out db));
            Run("PRAGMA trusted_schema=OFF");
            Run("PRAGMA busy_timeout=300");
        }catch{Dispose();throw;}
    }
    void Check(int code){
        if(code==0)return;
        throw new IOException("SQLite "+code+" "+(db==IntPtr.Zero?"无法打开数据库":Marshal.PtrToStringUni(sqlite3_errmsg16(db))));
    }
    IntPtr Prepare(string sql){
        if(db==IntPtr.Zero)throw new ObjectDisposedException("Database");
        IntPtr stmt;
        Check(sqlite3_prepare16_v2(db,sql,-1,out stmt,IntPtr.Zero));
        return stmt;
    }
    static string Text(IntPtr stmt,int column){return Marshal.PtrToStringUni(sqlite3_column_text16(stmt,column));}
    bool Next(IntPtr stmt){
        int rc=sqlite3_step(stmt);
        if(rc==100)return true;
        if(rc!=101)Check(rc);
        return false;
    }
    string Run(string sql,params object[] args){
        IntPtr stmt=Prepare(sql);
        try {
            for(int i=0;i<args.Length;i++){
                var text=args[i] as string;
                if(text!=null)Check(sqlite3_bind_text16(stmt,i+1,text,-1,new IntPtr(-1)));
                else Check(sqlite3_bind_int64(stmt,i+1,Convert.ToInt64(args[i])));
            }
            return Next(stmt)?Text(stmt,0):null;
        }finally{sqlite3_finalize(stmt);}
    }
    void Transaction(Action action){
        Run("BEGIN IMMEDIATE");
        try{action();Run("COMMIT");}
        catch{try{Run("ROLLBACK");}catch(IOException){}throw;}
    }
    public Book Load(){
        int version=int.Parse(Run("PRAGMA user_version"));
        if(version<0||version>Version)throw new IOException("数据库版本不受支持，请使用新版拾光 Todo。");
        var rows=new[]{new Dictionary<string,Row>(),new Dictionary<string,Row>(),new Dictionary<string,Row>()};
        if(version<2){
            bool empty=Run("SELECT count(*) FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%'")=="0";
            string json=empty?null:Run("SELECT data FROM state WHERE id=1");
            if(json==null&&(!newFile||!empty))
                throw new IOException("已有数据库缺少计划记录，未覆盖原文件。请从备份恢复。");
            Book old;
            if(json==null)old=Book.New();
            else{
                var fields=codec.DeserializeObject(json) as IDictionary<string,object>;
                if(fields==null||!fields.ContainsKey("Items")||!fields.ContainsKey("Categories"))
                    throw new IOException("旧数据库缺少任务列表或分类，未覆盖原文件。");
                old=codec.ConvertToType<Book>(fields);
                ValidateBook(old);
                foreach(var e in old.Items){
                    if(!String.IsNullOrEmpty(e.Series)&&!String.IsNullOrEmpty(e.Original)&&e.Day!=e.Original)
                        e.Customized=true;
                }
            }
            saved=rows;savedSettings=null;legacy=json!=null;
            return old;
        }
        string settings=Run("SELECT settings FROM state WHERE id=1");
        if(settings==null)throw new IOException("数据缺少设置记录。");
        var b=codec.Deserialize<Book>(settings);
        if(b==null)throw new IOException("数据缺少有效设置。");
        var groups=Groups(b);
        if(groups.Any(x=>x==null||x.Count!=0))throw new IOException("任务集合格式有误。");
        var stmt=Prepare("SELECT bucket, id, position, body FROM entries ORDER BY bucket, position");
        try{
            while(Next(stmt)){
                long bucket=sqlite3_column_int64(stmt,0),position=sqlite3_column_int64(stmt,2);
                var e=codec.Deserialize<Entry>(Text(stmt,3));
                if(bucket<0||bucket>=groups.Length||position<=0||position>long.MaxValue-1024||
                   e==null||String.IsNullOrEmpty(e.Id)||e.Id!=Text(stmt,1)||
                   e.Seconds==null||e.History==null||e.Tags==null||e.Steps==null||e.Steps.Any(s=>s==null))
                    throw new IOException("任务索引与内容不一致。");
                groups[bucket].Add(e);rows[bucket].Add(e.Id,new Row(position,e));
            }
        }finally{sqlite3_finalize(stmt);}
        ValidateBook(b);
        saved=rows;savedSettings=settings;legacy=version<Version;
        return b;
    }
    // Compare model fields without serializing unchanged tasks. DatabaseTests
    // exercises each persisted field, including in-place collection edits.
    static bool Same(Entry a,Entry b){
        if(a.Id!=b.Id||a.Title!=b.Title||a.Cat!=b.Cat||a.Day!=b.Day||a.Original!=b.Original||
           a.Note!=b.Note||a.Series!=b.Series||a.StartedAt!=b.StartedAt||a.DoneAt!=b.DoneAt||
           a.Start!=b.Start||a.Estimate!=b.Estimate||a.Status!=b.Status||a.Priority!=b.Priority||
           a.Remind!=b.Remind||a.Notified!=b.Notified||a.Running!=b.Running||a.Order!=b.Order||
           a.FocusDay!=b.FocusDay||a.SnoozeUtc!=b.SnoozeUtc||a.LastReminderUtc!=b.LastReminderUtc||
           a.Inbox!=b.Inbox||a.DueDay!=b.DueDay||a.ParentId!=b.ParentId||
           a.Steps.Count!=b.Steps.Count||!a.Tags.SequenceEqual(b.Tags)||
           a.TimerMode!=b.TimerMode||a.ExtraSeconds!=b.ExtraSeconds||!PomodoroRun.Same(a.Pomodoro,b.Pomodoro)||
           a.Customized!=b.Customized||a.DeleteGroup!=b.DeleteGroup||a.DeletedAt!=b.DeletedAt||
           a.History.Count!=b.History.Count||a.Seconds.Count!=b.Seconds.Count)return false;
        for(int i=0;i<a.History.Count;i++)if(a.History[i]!=b.History[i])return false;
        for(int i=0;i<a.Steps.Count;i++)
            if(a.Steps[i].Title!=b.Steps[i].Title||a.Steps[i].Done!=b.Steps[i].Done)return false;
        long seconds;
        foreach(var pair in a.Seconds)if(!b.Seconds.TryGetValue(pair.Key,out seconds)||pair.Value!=seconds)return false;
        return true;
    }
    void WriteSettings(string settings){
        Run("INSERT OR REPLACE INTO state(id,settings) VALUES(1,?)",settings);
    }
    void Store(Book b){
        if(saved==null)Load();
        var settings=codec.Serialize(b.SettingsSnapshot());
        var groups=Groups(b);
        var next=new Dictionary<string,Row>[groups.Length];
        var dirty=new List<KeyValuePair<int,Row>>();
        var removed=new List<KeyValuePair<int,string>>();
        for(int i=0;i<groups.Length;i++){
            next[i]=new Dictionary<string,Row>(groups[i].Count);
            long prev=0,last=0;
            foreach(var row in saved[i].Values)last=Math.Max(last,row.Position);
            foreach(var entry in groups[i]){
                Row old;
                saved[i].TryGetValue(entry.Id,out old);
                // Gaps preserve the existing sort order on deletions and most insertions.
                long pos=old!=null&&old.Position>prev?old.Position:checked(prev+(prev>=last?1024:1));
                if(old==null||pos!=old.Position||!Same(old.Entry,entry)){
                    old=new Row(pos,entry);
                    dirty.Add(new KeyValuePair<int,Row>(i,old));
                }
                next[i].Add(entry.Id,old);prev=pos;
            }
            foreach(var id in saved[i].Keys)if(!next[i].ContainsKey(id))
                removed.Add(new KeyValuePair<int,string>(i,id));
        }
        if(!legacy&&settings==savedSettings&&dirty.Count==0&&removed.Count==0)return;
        if(legacy&&!upgradeBackedUp){CreateSafetyBackup("upgrade");upgradeBackedUp=true;}
        Transaction(delegate{
            if(savedSettings==null){
                // Old executables must fail at SELECT data, never silently open an empty list.
                Run("DROP TABLE IF EXISTS state");
                Run("CREATE TABLE state(id INTEGER PRIMARY KEY, settings TEXT NOT NULL)");
                Run("CREATE TABLE entries(bucket INTEGER NOT NULL,id TEXT NOT NULL,position INTEGER NOT NULL,body TEXT NOT NULL,PRIMARY KEY(bucket,id))");
            }
            if(legacy||savedSettings==null)Run("PRAGMA user_version="+Version);
            if(settings!=savedSettings)WriteSettings(settings);
            foreach(var p in removed)Run("DELETE FROM entries WHERE bucket=? AND id=?",p.Key,p.Value);
            foreach(var p in dirty){
                var row=p.Value;
                Run("INSERT OR REPLACE INTO entries(bucket,id,position,body) VALUES(?,?,?,?)",
                    p.Key,row.Entry.Id,row.Position,codec.Serialize(row.Entry));
            }
        });
        saved=next;savedSettings=settings;legacy=false;
    }
    public void Save(Book b){
        Store(b);
        DailyBackup(b.BackupDays);
    }
    public void SavePreferences(Book b){
        if(legacy||savedSettings==null){Save(b);return;}
        var prefs=codec.Deserialize<Book>(savedSettings);
        prefs.Windows=b.Windows;prefs.Glass=b.Glass;
        string value=codec.Serialize(prefs);
        if(value!=savedSettings){
            Transaction(()=>WriteSettings(value));
            savedSettings=value;
        }
        DailyBackup(prefs.BackupDays);
    }
    public void VerifyCopy(Database copy){
        if(savedSettings==null||copy.Run("PRAGMA quick_check")!="ok")throw new IOException("新数据库校验未通过。");
        copy.Load();
        if(copy.savedSettings!=savedSettings)throw new IOException("数据库设置不一致。");
        for(int i=0;i<saved.Length;i++){
            if(saved[i].Count!=copy.saved[i].Count)throw new IOException("数据库条目数不一致。");
            foreach(var pair in saved[i]){
                Row other;
                if(!copy.saved[i].TryGetValue(pair.Key,out other)||other.Position!=pair.Value.Position||!Same(other.Entry,pair.Value.Entry))
                    throw new IOException("数据库条目校验未通过。");
            }
        }
        copy.Transaction(delegate{});
    }
    public void Dispose(){if(db!=IntPtr.Zero){sqlite3_close(db);db=IntPtr.Zero;}}
}
}
