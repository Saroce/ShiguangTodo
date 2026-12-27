using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Shiguang {
partial class Database {
    [DllImport(Dll,CharSet=CharSet.Ansi)] static extern IntPtr sqlite3_backup_init(IntPtr dest,string destDb,IntPtr source,string sourceDb);
    [DllImport(Dll)] static extern int sqlite3_backup_step(IntPtr backup,int pages);
    [DllImport(Dll)] static extern int sqlite3_backup_finish(IntPtr backup);
    public string BackupWarning {get;private set;}
    DateTime checkedDay;
    int checkedKeep;
    internal void RequestBackupCheck(){checkedDay=DateTime.MinValue;}
    static readonly Regex managed=new Regex(@"^shiguang\.db\.(?:\d{8}|(?:upgrade|restore)\.\d{8}-\d{9}\.[a-f0-9]{8})\.bak$",RegexOptions.CultureInvariant);
    internal static IEnumerable<string> Backups(string path){
        return Directory.EnumerateFiles(path,"shiguang.db.*.bak").Where(f=>managed.IsMatch(Path.GetFileName(f)));
    }
    internal static IEnumerable<string> EmergencyFiles(string folder){
        try{
            return Directory.GetFiles(folder,"应急备份-*.db")
                .Where(f=>String.Equals(Path.GetExtension(f),".db",StringComparison.OrdinalIgnoreCase));
        }catch(IOException){return Enumerable.Empty<string>();}
        catch(UnauthorizedAccessException){return Enumerable.Empty<string>();}
    }
    static string Stamp(DateTime day){return day.ToString("yyyyMMdd",CultureInfo.InvariantCulture);}
    static void CheckDestination(string path){
        string full=Path.GetFullPath(path);
        var name=Path.GetFileName(full);
        if(name.StartsWith("shiguang.db",StringComparison.OrdinalIgnoreCase)||name.Equals("data-folder.txt",StringComparison.OrdinalIgnoreCase)||
            name.IndexOf(':')!=-1||(File.Exists(full)&&(name.StartsWith("应急备份-",StringComparison.Ordinal)||
                (File.GetAttributes(full)&FileAttributes.ReparsePoint)!=0)))
            throw new IOException("请另选备份文件名，避免覆盖拾光数据库或自动备份。");
    }
    static void AtomicFile(string destination,bool overwrite,Action<Database> write){
        string dest=Path.GetFullPath(destination);
        string temp=Path.Combine(Path.GetDirectoryName(dest),"sg-"+Guid.NewGuid().ToString("N")+".tmp");
        try{
            using(var target=new Database(temp,false)){
                write(target);
                if(target.Run("PRAGMA quick_check")!="ok"||target.Run("SELECT 1 FROM state WHERE id=1")!="1")
                    throw new IOException("备份完整性校验未通过。");
            }
            if(overwrite&&File.Exists(dest))File.Replace(temp,dest,null);
            else File.Move(temp,dest);
        }finally{
            if(File.Exists(temp))File.Delete(temp);
        }
    }
    // Copy a consistent SQLite snapshot even if there is a pending journal.
    void Snapshot(string dest,bool overwrite,string dailyStamp=null){
        AtomicFile(dest,overwrite,delegate(Database target){
            var transfer=sqlite3_backup_init(target.db,"main",db,"main");
            if(transfer==IntPtr.Zero)throw new IOException("无法启动备份。"+Marshal.PtrToStringUni(sqlite3_errmsg16(target.db)));
            int result;
            try{result=sqlite3_backup_step(transfer,-1);}
            finally{target.Check(sqlite3_backup_finish(transfer));}
            if(result!=101)throw new IOException("数据库仍在使用，请稍后重试。");
            if(dailyStamp!=null){
                // Only files carrying our own daily stamp are eligible for cleanup.
                target.Run("CREATE TABLE IF NOT EXISTS backup_day(id INTEGER PRIMARY KEY, day TEXT NOT NULL)");
                target.Run("INSERT OR REPLACE INTO backup_day VALUES(1,?)",dailyStamp);
            }
        });
    }
    public void Backup(string dest){
        CheckDestination(dest);
        Snapshot(dest,true);
    }
    public static void Export(Book b,string dest){
        CheckDestination(dest);
        AtomicFile(dest,true,copy=>copy.Store(b));
    }
    string CreateSafetyBackup(string reason){
        var path=file+"."+reason+"."+DateTime.Now.ToString("yyyyMMdd-HHmmssfff",CultureInfo.InvariantCulture)
            +"."+Guid.NewGuid().ToString("N").Substring(0,8)+".bak";
        Snapshot(path,false);
        return path;
    }
    static bool OurDailyFile(string path,string day){
        using(var copy=new Database(path,true)){
            return copy.Run("PRAGMA user_version")==Version.ToString(CultureInfo.InvariantCulture)&&
                copy.Run("SELECT 1 FROM sqlite_master WHERE type='table' AND name='backup_day'")=="1"&&
                copy.Run("SELECT day FROM backup_day WHERE id=1")==day;
        }
    }
    void Prune(DateTime day,int keep){
        if(keep<=0||keep>3650)return;
        var cutoff=day.AddDays(1-keep);
        foreach(var path in Backups(Path.GetDirectoryName(file))){
            var date=Path.GetFileNameWithoutExtension(path).Substring("shiguang.db.".Length);
            DateTime parsed;
            if(!DateTime.TryParseExact(date,"yyyyMMdd",CultureInfo.InvariantCulture,DateTimeStyles.None,out parsed)||parsed>=cutoff)continue;
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)continue;
            if(OurDailyFile(path,date))File.Delete(path);
        }
    }
    void DailyBackup(int keep){
        var today=DateTime.Today;
        if(checkedDay==today&&checkedKeep==keep&&BackupWarning==null)return;
        var stamp=Stamp(today);
        string dest=file+"."+stamp+".bak";
        try{
            if(!File.Exists(dest))Snapshot(dest,false,stamp);
            else using(var existing=new Database(dest,true)){
                if(existing.Run("PRAGMA quick_check")!="ok"||existing.Run("SELECT 1 FROM state WHERE id=1")!="1")
                    throw new IOException("当天的备份文件不完整。请保留原文件并另存一份。");
            }
        }catch(Exception ex){BackupWarning="每日备份未完成。"+ex.Message;return;}
        try{
            Prune(today,keep);
            checkedDay=today;checkedKeep=keep;BackupWarning=null;
        }catch(Exception ex){BackupWarning="每日备份已完成，过期文件清理失败。"+ex.Message;}
    }
    public static Book ReadBackup(string path){
        using(var copy=new Database(path,true)){
            if(copy.Run("PRAGMA quick_check")!="ok"||copy.Run("SELECT 1 FROM state WHERE id=1")!="1")
                throw new IOException("文件不完整，或没有可恢复的拾光数据。");
            return copy.Load();
        }
    }
    static bool ValidDate(string key,string format="yyyy-MM-dd"){
        DateTime when;
        return DateTime.TryParseExact(key,format,CultureInfo.InvariantCulture,DateTimeStyles.None,out when)&&
            when.Year>1&&when.Year<9999;
    }
    static readonly int[] reminders={-1,0,5,10,15,30,60};
    static void ValidateBook(Book b){
        if(b==null||b.Categories==null||b.Categories.Count==0||b.Windows==null||b.Pins==null||
           b.BackupDays<0||b.BackupDays>3650||b.TimerMode<0||b.TimerMode>2||
           b.Categories.Any(c=>c==null||String.IsNullOrWhiteSpace(c.Id)||c.Id=="todo"||c.Id=="calendar"||
               String.IsNullOrWhiteSpace(c.Name)||c.Goal<0||!Regex.IsMatch(c.Color??"",@"\A#[0-9a-fA-F]{6}\z")))
            throw new IOException("数据库中的分类或设置不完整。");
        var categories=new HashSet<string>(b.Categories.Select(c=>c.Id));
        if(!SmartList.ValidLists(b))throw new IOException("数据库中的智能清单无效。");
        if(!Habit.ValidList(b.Habits))throw new IOException("数据库中的习惯或打卡记录无效。");
        if(b.Rhythm==null||!b.Rhythm.Valid())throw new IOException("数据库中的番茄钟设置无效。");
        if(categories.Count!=b.Categories.Count||b.Pins.Any(id=>!categories.Contains(id))||b.Pins.Distinct().Count()!=b.Pins.Count)
            throw new IOException("数据库中的分类或固定便签引用无效。");
        if(Double.IsNaN(b.Glass)||b.Glass<0||b.Glass>1||b.Windows.Values.Any(w=>w==null||
           Double.IsInfinity(w.W+w.H+w.X+w.Y)||Double.IsNaN(w.W+w.H+w.X+w.Y)||w.H<0||w.W<0||w.Mode<0||w.Mode>2))
            throw new IOException("数据库中的窗口参数无效。");
        var ids=new HashSet<string>();
        bool running=false;
        foreach(var group in Groups(b)){
            if(group==null)throw new IOException("数据库中的任务、模板或回收站列表缺失。");
            foreach(var t in group){
                if(t==null||String.IsNullOrWhiteSpace(t.Id)||!ids.Add(t.Id)||t.Title==null||t.Note==null||
                   t.History==null||t.History.Any(x=>x==null)||t.Seconds==null||!categories.Contains(t.Cat)||
                   t.Status<0||t.Status>3||t.Start< -1||t.Start>=1440||t.Estimate<0||t.Estimate>1440||
                   t.Priority<0||t.Priority>1||Array.IndexOf(reminders,t.Remind)<0||
                   (t.DueDay!=null&&!ValidDate(t.DueDay))||!TagRules.Valid(t.Tags)||
                   t.Steps==null||t.Steps.Count>200||t.Steps.Any(s=>s==null||String.IsNullOrWhiteSpace(s.Title)||s.Title.Length>120)||
                   (t.Inbox&&(t.Start!=-1||t.Remind!=-1||t.Series!=null))||(group==b.Templates&&t.ParentId!=null)||
                   (t.FocusDay!=null&&!ValidDate(t.FocusDay))||t.SnoozeUtc<0||t.SnoozeUtc>DateTime.MaxValue.Ticks||
                   t.LastReminderUtc<0||t.LastReminderUtc>DateTime.MaxValue.Ticks||
                   t.TimerMode<0||t.TimerMode>2||t.ExtraSeconds<0||t.ExtraSeconds>Book.MaxExtraSeconds||
                   (t.Pomodoro!=null&&(t.Running==0||!t.Pomodoro.Valid()))||
                   !ValidDate(t.Day)||(t.Original!=null&&!ValidDate(t.Original)))
                    throw new IOException("数据库中的任务、模板或回收站记录无效。");
                if(group==b.Trash ? !ValidDate(t.DeletedAt,"s") : t.DeletedAt!=null)
                    throw new IOException("回收站记录缺少删除时间或与任务状态不一致。");
                if((t.StartedAt!=null&&!ValidDate(t.StartedAt,"s"))||(t.DoneAt!=null&&!ValidDate(t.DoneAt,"s"))||
                   (t.Running!=0&&(running||group!=b.Items||t.Status!=1||t.Running<new DateTime(1900,1,1).Ticks||
                       t.Running>DateTime.MaxValue.AddDays(-2).Ticks)))
                    throw new IOException("数据库中的计时记录或起止时间无效。");
                if(t.Running!=0)running=true;
                foreach(var p in t.Seconds){
                    if(!ValidDate(p.Key)||p.Value<0||p.Value>TimeSpan.MaxValue.Ticks/TimeSpan.TicksPerSecond)
                        throw new IOException("数据库中的用时无效。");
                }
            }
        }
        // A parent can be in the recycle bin, but cannot be a template or another child.
        var parents=new HashSet<string>(b.Items.Concat(b.Trash).Where(t=>t.ParentId==null).Select(t=>t.Id));
        if(b.Items.Concat(b.Trash).Any(t=>t.ParentId!=null&&!parents.Contains(t.ParentId)))
            throw new IOException("数据库中的子任务关联无效。");
    }
    public string Restore(Book current,Book restored){
        ValidateBook(current);
        ValidateBook(restored);
        // Retention belongs to this machine. A shorter value from an old
        // backup must never silently prune the local rollback history.
        restored.BackupDays=current.BackupDays;
        Store(current);
        string safety=CreateSafetyBackup("restore");
        Store(restored);
        return safety;
    }
}
}
