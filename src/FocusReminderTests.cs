using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    void FocusReminderChecks(){
        var original=data;var originalDb=db;
        var today=DateTime.Today;
        var dir=Path.Combine(root,"daily-"+Guid.NewGuid().ToString("N"));
        try{
            data=Book.New();db=new Database(dir);
            var cat=data.Categories[0].Id;
            for(int i=0;i<4;i++){
                var day=Book.Key(today.AddDays(i-1));
                data.Items.Add(new Entry{Day=day,Original=day,Title="待办 "+(i+1),Cat=cat});
            }
            var tasks=data.Items.ToArray();
            Assert(SetFocus(tasks[0],true,today)&&SetFocus(tasks[1],true,today)&&SetFocus(tasks[2],true,today)&&
                !SetFocus(tasks[3],true,today)&&!SetFocus(tasks[0],true,today),
                "focus is capped at three unique tasks irrespective of their planned dates");
            Assert(db.Load().Items.Count(t=>t.FocusDay==Book.Key(today))==3&&FocusedOn(today.AddDays(1)).Length==0&&
                tasks.All(t=>t.Day==t.Original)&&new Report(data,today,today,null,today).Count==1,
                "daily focus persists, resets at midnight and does not change the plan or duplicate report entries");
            Assert(tasks[0].PlanFor(today).FocusDay==null,"repeat and template creation do not inherit focus");
            ChangeStatus(tasks[1],2);
            Assert(FocusedOn(today).Length==3&&FocusedOn(today).Last()==tasks[1]&&!SetFocus(tasks[3],true,today),
                "completing a focus task keeps progress and its slot until explicitly removed");
            ChangeStatus(tasks[2],3);
            Assert(tasks[2].FocusDay==null&&SetFocus(tasks[3],true,today),"cancellation makes room for another focus task");
            UndoChange();UndoChange();
            Assert(FocusedOn(today).Length==3&&data.Items[3].FocusDay==null,"undoing focus changes restores the prior selection");
            Archive(new[]{data.Items[0]},today);Changed();Recover(data.Trash.ToArray());Changed();
            Assert(FocusedOn(today).Length==2&&data.Items.Last().FocusDay==null,"recovery cannot overflow the focus limit");

            ClearUndo();data=Book.New();cat=data.Categories[0].Id;
            var at=new DateTime(2026,12,26,23,59,0,DateTimeKind.Local);
            var task=new Entry{Day=Book.Key(at),Cat=cat,Title="待办提醒",Start=23*60+59,Remind=0,Estimate=1};
            data.Items.Add(task);
            var active=new Entry{Day=task.Day,Cat=cat,Title="持续计时",Estimate=0};
            data.Items.Add(active);data.StartTimer(active,at.AddMinutes(-1));
            long started=active.Running;
            SetFocus(task,true,at);
            Assert(!task.ReminderDue(at.AddSeconds(-1))&&task.ReminderDue(at)&&!task.ReminderDue(at.AddMinutes(16)),
                "ordinary reminders retain their initial delivery window");
            CheckReminders(at);UndoChange();task=data.Items[0];
            Assert(task.Notified&&!task.ReminderDue(at)&&RecentReminders(at).Single()==task,
                "undo of an unrelated edit cannot send the same notification twice");
            Assert(Snooze(task,5,at)&&!task.ReminderDue(at.AddSeconds(299))&&task.ReminderDue(at.AddMinutes(5))&&
                task.Start==1439&&task.Day==Book.Key(at)&&active.Running==started,
                "a five minute snooze crosses midnight without moving a plan or interrupting a timer");
            var late=at.AddDays(2);
            db.Dispose();db=new Database(dir);data=db.Load();task=data.Items[0];
            Assert(task.ReminderDue(late)&&data.Items[1].Running==started&&task.PlanFor(at).SnoozeUtc==0,
                "pending snooze survives restart beyond the original time window and is not copied");
            CheckReminders(late);
            Assert(!task.ReminderDue(late)&&RecentReminders(late).Single()==task&&
                db.Load().Items[0].LastReminderUtc==late.ToUniversalTime().Ticks,
                "overdue snooze is sent once and recency uses actual delivery time");
            Snooze(task,15,late);
            Assert(!task.ReminderDue(late.AddMinutes(14))&&task.ReminderDue(late.AddMinutes(15))&&
                Snooze(task,0,late)&&!task.ReminderDue(late.AddMinutes(15)),"cancel prevents a second 15-minute alert");
            Snooze(task,15,late);ShiftTasks(new[]{task},late.AddDays(1));
            Assert(task.SnoozeUtc==0&&!task.Notified&&task.LastReminderUtc==0&&!task.ReminderDue(late.AddMinutes(16)),
                "rescheduling resets delivery and clears the pending snooze");
            UndoChange();task=data.Items[0];
            var changed=task.Copy();changed.Remind=5;
            var later=task.Copy();
            ApplySeries(task,changed,new[]{later});
            Assert(later.SnoozeUtc==0&&!later.Notified&&later.Remind==5,"series reminder edits reset pending alerts on later tasks");
            Archive(new[]{task},late);Changed();
            Assert(RecentReminders(late).Length==0&&!task.ReminderDue(late.AddMinutes(16))&&task.SnoozeUtc==0,
                "deleted tasks leave no pending alert");
            UndoChange();task=data.Items[0];data.SetStatus(task,2,late);
            Assert(task.SnoozeUtc==0&&!task.ReminderDue(late.AddMinutes(15))&&!Snooze(task,5,late),
                "a completed task rejects stale snooze actions");

            var recycled=new Entry{Day=Book.Key(at),Cat=cat,Title="恢复后提醒",Start=1439,Remind=0};
            data.Items.Add(recycled);
            Archive(new[]{recycled},at);Changed();Recover(data.Trash.ToArray());Changed();
            CheckReminders(at);UndoChange();Recover(data.Trash.ToArray());Changed();
            Assert(data.Items.Last().Notified&&!data.Items.Last().ReminderDue(at.AddMinutes(1)),
                "undoing and repeating a restore cannot replay a delivered alert");
        }finally{
            if(db!=originalDb)db.Dispose();
            db=originalDb;data=original;ClearUndo();ApplyTheme();
        }
    }
    void FocusReminderDialogChecks(){
        var today=DateTime.Today;
        var task=new Entry{Day=Book.Key(today.AddDays(1)),Title="整理下周的资料",Note="项目文档",
            Cat=data.Categories[0].Id,Start=630,Remind=15};
        var other=new Entry{Day=Book.Key(today),Title="阅读笔记",Cat=data.Categories[1].Id,Start=900,Remind=0};
        data.Items.Add(task);data.Items.Add(other);Changed();
        Action<Window,string> click=(w,title)=>{
            w.UpdateLayout();
            ChildrenOf<Button>(w).First(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text==title)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        WithDialog(w=>{
            w.UpdateLayout();
            var input=ChildrenOf<TextBox>(w).Single();
            input.Text="项目文档";
            click(w,"加入");input.Clear();
            EditorPreview(w,"today-focus");
        });
        ManageFocus();
        Assert(FocusedOn(today).Single()==task&&task.Day==Book.Key(today.AddDays(1))&&refreshFocus==null,
            "focus picker finds another date by note");
        task.MarkNotified(DateTime.UtcNow.Ticks);
        other.MarkNotified(DateTime.UtcNow.Ticks);
        WithDialog(w=>{
            EditorPreview(w,"reminders");
            click(w,"5 分钟后");
            click(w,"15 分钟后");
            EditorPreview(w,"snoozed");
        });
        OpenReminders();
        var waiting=db.Load().Items.Where(t=>t.SnoozeUtc>0).ToArray();
        Assert(waiting.Length==2&&waiting.Max(t=>t.SnoozeUtc)-waiting.Min(t=>t.SnoozeUtc)>TimeSpan.FromMinutes(9).Ticks,
            "two alerts are independently snoozed and both choices persist");
        WithDialog(w=>click(w,"取消稍后提醒"));OpenReminders();
        Assert(db.Load().Items.Count(t=>t.SnoozeUtc>0)==1&&refreshReminders==null,
            "tray reminder center can cancel one pending alert without affecting another");
        var start=DateTime.Now;
        task.Estimate=1;other.Estimate=1;
        data.StartTimer(task,start);
        WithDialog(w=>{
            TickTimers(start.AddMinutes(1));w.UpdateLayout();
            Assert(task.Status==2&&ChildrenOf<TextBlock>(w).Any(t=>t.Text.StartsWith("✓")&&t.Text.EndsWith(task.Title)),
                "focus dialog reflects automatic completion without reopening");
        });
        ManageFocus();
        data.StartTimer(other,start);
        WithDialog(w=>{
            TickTimers(start.AddMinutes(1));w.UpdateLayout();
            Assert(ChildrenOf<TextBlock>(w).Any(t=>t.Text=="暂无提醒"),
                "automatic completion removes stale actions from the open reminder dialog");
        });
        OpenReminders();
        data.Items.Remove(task);data.Items.Remove(other);ClearUndo();Changed();
    }
}
}
