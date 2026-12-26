using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace Shiguang {
partial class App {
    void DatabaseTests(){Database.CheckStorage(root,Assert);}
}
partial class Database {
    internal static void CheckStorage(string testRoot,Action<bool,string> check){
        var dir=Path.Combine(testRoot,"db-"+Guid.NewGuid().ToString("N"));
        var b=Book.New();
        var key=Book.Key(DateTime.Today);
        var a=new Entry{Title="跨日 ' 计划 🌊",Day=key,Cat=b.Categories[0].Id};
        var c=new Entry{Title="另一条",Day=key,Cat=a.Cat};
        b.Items.AddRange(new[]{a,c});
        var old=Path.Combine(dir,"old.db");
        using(var d=new Database(dir)){
            d.Run("CREATE TABLE state(id INTEGER PRIMARY KEY,data TEXT NOT NULL)");
            // A real v1 document had neither history nor trash/templates.
            string json=d.codec.Serialize(new {Items=new object[]{new {a.Id,a.Title,a.Day,a.Cat},
                new {c.Id,c.Title,c.Day,c.Cat,Series="weekly",Original=Book.Key(DateTime.Today.AddDays(-1))}},b.Categories});
            d.Run("INSERT INTO state VALUES(1,?)",json);
            d.Backup(old);
            b=d.Load();
            check(b.Trash.Count==0&&b.Items.Count==2&&b.Items[0].History.Count==0,"v1 defaults and Unicode are readable");
            check(b.Items[1].Customized&&!b.Items[0].Customized,"legacy rescheduled repeat is protected against bulk edits");
            a=b.Items[0];c=b.Items[1];a.Record("修改前");a.Seconds[key]=10;
            b.Templates.Add(a.PlanFor(DateTime.Today));b.Trash.Add(new Entry{Day=key,Cat=c.Cat,DeletedAt=DateTime.Now.ToString("s")});
            d.Save(b);
            check(d.BackupWarning==null&&ReadBackup(Backups(dir).Single(x=>x.Contains(".upgrade."))).Items[0].Logged==0,
                "upgrade keeps a verified untouched legacy copy");
            bool protectedOldReader=false;
            try{d.Run("SELECT data FROM state WHERE id=1");}catch(IOException){protectedOldReader=true;}
            check(protectedOldReader,"legacy reader cannot silently overwrite the new schema");
            var daily=Path.Combine(dir,"shiguang.db."+Stamp(DateTime.Today)+".bak");
            check(ReadBackup(daily).Items[0].Logged==10&&ReadBackup(daily).Trash.Count==1,"daily snapshot contains all groups");
            var first=d.Run("SELECT rowid FROM entries WHERE id=?",c.Id);
            a.History[0]="原地改动";a.Seconds[key]=20;b.Glass=.75;
            b.Windows["todo"]=new Place{X=7,Y=11,W=420,H=400};
            d.SavePreferences(b);
            var before=d.Load();
            check(before.Windows["todo"].X==7&&before.Glass==.75&&before.Items[0].Logged==10,
                "preference save does not flush unsaved task edits");
            d.Save(b);
            var after=d.Load();
            check(after.Items[0].Logged==20&&after.Items[0].History[0]=="原地改动"&&after.Templates.Count==1&&
                first==d.Run("SELECT rowid FROM entries WHERE id=?",c.Id),"in-place history/time diff writes only the changed row");
            // Keep the dirty comparison in sync with every future public Entry field.
            foreach(var field in typeof(Entry).GetFields()){
                var copy=a.Copy();
                if(field.FieldType==typeof(string))field.SetValue(copy,"test-"+field.Name);
                else if(field.FieldType==typeof(bool))field.SetValue(copy,!(bool)field.GetValue(a));
                else if(field.FieldType==typeof(int))field.SetValue(copy,(int)field.GetValue(a)+1);
                else if(field.FieldType==typeof(long))field.SetValue(copy,(long)field.GetValue(a)+1);
                else if(field.FieldType==typeof(List<string>))copy.History.Add("new");
                else if(field.FieldType==typeof(Dictionary<string,long>))copy.Seconds[key]++;
                if(Same(copy,a))throw new Exception("Incremental persistence missing field "+field.Name);
            }
            check(true,"dirty detection covers all persisted task fields");
            d.Run("CREATE TRIGGER deny_insert BEFORE INSERT ON entries BEGIN SELECT RAISE(ABORT,'read only'); END");
            b.Dark=!b.Dark;b.Items.Remove(c);a.Title="重试";
            bool failed=false;
            try{d.Save(b);}catch(IOException){failed=true;}
            using(var separate=new Database(dir)){
                var untouched=separate.Load();
                check(failed&&untouched.Dark!=b.Dark&&untouched.Items.Count==2&&untouched.Items[0].Title!=a.Title,
                    "failed transaction rolls back preferences, deletes and upserts together");
            }
            d.Run("DROP TRIGGER deny_insert");
            d.Save(b);
            check(d.Load().Items.Single().Title==a.Title,"failed write can be retried without discarding edits");
            b.Items.Insert(0,c);
            b.Items.Insert(1,new Entry{Title="插入",Day=key,Cat=c.Cat});
            d.Save(b);
            check(d.Load().Items.Select(x=>x.Id).SequenceEqual(b.Items.Select(x=>x.Id)),"reordering and insertion retain the exact sequence");
            var unsaved=Path.Combine(dir,"未保存.db");
            a.Note="救援";Export(b,unsaved);
            check(ReadBackup(unsaved).Items.Last().Note=="救援"&&d.Load().Items.Last().Note!="救援","rescue export includes pending edits");
            var emergency=Path.Combine(dir,"应急备份-20260101000000.db");
            Export(b,emergency);
            check(EmergencyFiles(dir).Single()==emergency,"emergency backup discovery uses the specified home");
            var restored=ReadBackup(old);
            b.BackupDays=90;restored.BackupDays=7;
            var safety=d.Restore(b,restored);
            check(restored.BackupDays==90&&d.Load().BackupDays==90,"restore retains the local backup retention period");
            check(d.Load().Items.Count==2&&ReadBackup(safety).Items.Last().Note=="救援","restore creates a current rollback point");
            d.Restore(restored,ReadBackup(safety));
            check(d.Load().Items.Count==3&&d.Load().Items.Last().Note=="救援","restoration can be reversed");
            var expiration=Stamp(DateTime.Today.AddDays(-31));
            var expired=Path.Combine(dir,"shiguang.db."+expiration+".bak");
            var legacyCopy=Path.Combine(dir,"shiguang.db."+Stamp(DateTime.Today.AddDays(-32))+".bak");
            d.Snapshot(expired,false,expiration);
            File.Copy(old,legacyCopy);
            d.Prune(DateTime.Today,30);
            check(!File.Exists(expired)&&File.Exists(legacyCopy)&&File.Exists(safety)&&File.Exists(daily),
                "retention deletes only expired daily files stamped by this version");
            var bad=Path.Combine(dir,"broken.db");
            File.WriteAllText(bad,"invalid");
            bool rejected=false;
            try{ReadBackup(bad);}catch(IOException){rejected=true;}
            check(rejected&&d.Load().Items.Count==3,"invalid backup rejected without changing the live database");
            int protectedCopies=0;
            foreach(var path in new[]{d.file,daily,safety,emergency}){
                try{Export(b,path);}catch(IOException){protectedCopies++;}
                try{d.Backup(path);}catch(IOException){protectedCopies++;}
            }
            check(protectedCopies==8&&ReadBackup(daily).Items[0].Logged==10&&ReadBackup(safety).Items.Last().Note=="救援",
                "manual and rescue copies cannot overwrite live, daily or safety databases");
            var invalid=Path.Combine(dir,"invalid-legacy.db");
            using(var damaged=new Database(invalid,false)){
                damaged.Run("CREATE TABLE state(id INTEGER PRIMARY KEY,data TEXT NOT NULL)");
                damaged.Run("INSERT INTO state VALUES(1,?)",d.codec.Serialize(new {b.Categories}));
                bool refused=false;
                try{damaged.Save(b);}catch(IOException){refused=true;}
                check(refused&&damaged.Run("PRAGMA user_version")=="0","an incomplete legacy document is never replaced with an empty plan");
                var changes=new Action<Book>[]{
                    x=>x.Trash[0].DeletedAt=null,
                    x=>x.Trash[0].Id=x.Items[0].Id,
                    x=>x.Trash[0].Cat="missing",
                    x=>x.Templates[0].Cat="missing",
                    x=>x.Templates[0].History.Add(null),
                    x=>x.Templates=null,
                    x=>x.Items[0].Seconds[key]=long.MaxValue,
                    x=>x.Items[0].Running=long.MaxValue,
                    x=>x.Items[0].DoneAt="broken",
                    x=>x.Items[0].Remind=24,
                    x=>x.Pins.Add("missing")
                };
                foreach(var change in changes){
                    var broken=ReadBackup(safety);
                    change(broken);
                    damaged.Run("UPDATE state SET data=? WHERE id=1",d.codec.Serialize(broken));
                    bool invalidRejected=false;
                    try{ReadBackup(invalid);}catch(IOException){invalidRejected=true;}
                    if(!invalidRejected)throw new Exception("Unsafe backup accepted: "+change.Method.Name);
                }
                check(true,"invalid timers, categories, templates and duplicate trash entries cannot be restored");
            }
        }
        var blank=Directory.CreateDirectory(Path.Combine(dir,"blank")).FullName;
        var emptyFile=Path.Combine(blank,"shiguang.db");
        File.WriteAllBytes(emptyFile,new byte[0]);
        bool refusedBlank=false;
        try{using(var empty=new Database(blank))empty.Save(b);}catch(IOException){refusedBlank=true;}
        check(refusedBlank&&new FileInfo(emptyFile).Length==0,"an existing empty file is not silently initialized");
        var blocked=Path.Combine(dir,"blocked");
        using(var d=new Database(blocked)){
            var dest=Path.Combine(blocked,"shiguang.db."+Stamp(DateTime.Today)+".bak");
            Directory.CreateDirectory(dest);
            d.Save(b);
            check(!String.IsNullOrEmpty(d.BackupWarning)&&d.Load().Items.Count==3,"backup failure does not lose the committed transaction");
            Directory.Delete(dest);
            d.Save(b);
            check(d.BackupWarning==null&&File.Exists(dest),"daily backup is retried and warning cleared");
        }
    }
}
}
