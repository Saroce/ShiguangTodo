using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;

namespace Shiguang {
partial class App {
    void CheckRhythmArithmetic(){
        // Cross-check the fast clock against a second-by-second walk through varied cycles.
        var random=new Random(414);
        for(int sample=0;sample<24;sample++){
            var r=new PomodoroRhythm{Focus=random.Next(1,5),Short=random.Next(1,4),Long=random.Next(4,7),Rounds=random.Next(1,6)};
            var run=new PomodoroRun{Rhythm=r};
            int round=1,left=r.Focus*60,worked=0;
            bool rest=false;
            for(int wall=0;wall<5000;wall++){
                if(rest&&random.Next(170)==0){
                    if(!run.Skip(wall))throw new Exception("break skipped at wrong time");
                    rest=false;round++;left=r.Focus*60;
                }
                var p=run.Phase(wall);
                if(p.Round!=round||p.Rest!=rest||p.Remaining!=left||p.Worked!=worked)
                    throw new Exception("Pomodoro phase mismatch at "+wall);
                if(!rest&&run.WallForFocus(++worked)!=wall+1)throw new Exception("Pomodoro forecast mismatch at "+wall);
                if(--left!=0)continue;
                if(rest){round++;left=r.Focus*60;}
                else left=(round%r.Rounds==0?r.Long:r.Short)*60;
                rest=!rest;
            }
            if(!run.Valid())throw new Exception("skips did not validate");
        }
        Assert(true,"120000 simulated seconds agree on rounds, skipped breaks, forecasts and accumulated focus");
    }
    void PomodoroChecks(){
        CheckRhythmArithmetic();
        var old=data;var oldDb=db;var oldFilter=filter;
        try{
            data=Book.New();filter=null;db=new Database(Path.Combine(root,"pomodoro-"+Guid.NewGuid().ToString("N")));
            var start=new DateTime(2026,12,23,23,34,0,DateTimeKind.Local);
            Func<int,Entry> create=minutes=>{
                var e=new Entry{Title="整理资料",Day=Book.Key(start),Cat=data.Categories[0].Id,Estimate=minutes};
                data.Items.Add(e);return e;
            };
            var first=create(50);
            Assert(!data.UsePomodoro&&data.StartTimer(first,start,true)&&!data.UsePomodoro&&
                first.DeadlineUtc()==start.AddMinutes(55).ToUniversalTime().Ticks,
                "one-off Pomodoro adds only the intervening break to the forecast");
            var rest=start.AddMinutes(27);
            var phase=first.PomodoroPhase(rest);
            Assert(phase.Label=="短休息"&&phase.Remaining==180&&phase.Worked==1500&&
                !data.StartTimer(create(15),rest)&&!data.StartTimer(data.Items.Last(),rest,true),
                "break keeps the single timer slot while task time stands still");
            var report=new Report(data,start,rest,null,rest);
            Assert(report.Total==1500&&report.Daily[Book.Key(rest)].Count==0&&first.Logged==0,
                "a new calendar day containing only rest has no logged time");
            var frame=TimerPanel(first,data.Categories[0].Color,rest);
            Shot(frame,"pomodoro-break",306,74);
            Assert(ChildrenOf<TextBlock>(frame).Any(t=>t.Text=="03:00")&&ChildrenOf<TextBlock>(frame).Any(t=>t.Text=="任务剩余 25:00"),
                "timer card distinguishes break countdown from task balance");
            data.UsePomodoro=true;
            data.Rhythm=new PomodoroRhythm{Focus=2,Short=1,Long=3,Rounds=2};
            db.Save(data);data=db.Load();first=data.Items.First();
            Assert(first.Pomodoro.Rhythm.Focus==25&&data.Rhythm.Focus==2&&data.UsePomodoro&&first.Elapsed(rest)==1500,
                "a restart during a break uses the original rhythm instead of new preferences");
            var prior=first.Copy();
            Assert(first.SkipBreak(rest)&&!first.SkipBreak(rest)&&first.PomodoroPhase(rest).Round==2&&
                !first.PomodoroPhase(rest).Rest&&first.Elapsed(rest)==1500&&prior.Pomodoro.Skips.Count==0&&
                first.DeadlineUtc()==start.AddMinutes(52).ToUniversalTime().Ticks,
                "skip advances the forecast, changes no worked time, and detaches undo state");
            db.Save(data);data=db.Load();first=data.Items.First();
            Assert(first.Pomodoro.Skips.Count==1&&first.Elapsed(rest.AddMinutes(1))==1560,
                "in-place break skips survive incremental save and reload");
            var backup=Path.Combine(root,"pomodoro-check.db");Database.Export(data,backup);
            var copy=Database.ReadBackup(backup);
            Assert(copy.Items[0].PomodoroPhase(rest).Round==2&&copy.Items[0].DeadlineUtc()==first.DeadlineUtc(),
                "backup preserves the active focus phase and projected finish");
            var invalid=first.Copy();invalid.Pomodoro.Skips[0]=new SkippedBreak{Wall=2,Offset=180};
            Assert(!invalid.Pomodoro.Valid()&&first.Pomodoro.Valid(),"impossible skips are rejected without modifying the original");
            Assert(!data.CompleteDue(start.AddMinutes(52).AddTicks(-1))&&data.CompleteDue(start.AddDays(3))&&
                first.Logged==3000&&first.Seconds[first.Day]==1500&&first.Seconds[Book.Key(rest)]==1500&&
                first.DoneAt==start.AddMinutes(52).ToString("s")&&first.Pomodoro==null,
                "late settlement splits only focused seconds at midnight and stops at the correct instant");
            var rows=ExportRows(start,rest,rest.AddDays(1)).Where(s=>s.StartsWith("用时,")).ToList();
            Assert(rows.Count==2&&rows.All(line=>line.Contains(",,1500,"))&&
                new EstimateHistory(data.Items,first.Cat,null).Match(first.Title).Suggested==50,
                "export and historical estimates agree on focused seconds across two dates");
            var slot=WeekSlots(data,null,Book.Monday(start),rest.AddDays(1));
            Assert(slot[2].Single().Continues&&slot[3].Single().Continuation&&
                Math.Abs(slot[3].Single().Height-26*WeekMinute)<.01,
                "weekly footprint includes the two minutes of rest while worked time excludes them");

            var task=create(5);
            data.TimerMode=Book.KeepTiming;data.StartTimer(task,start);
            Assert(task.PomodoroPhase(start.AddMinutes(6)).Label=="长休息"&&task.Elapsed(start.AddMinutes(6))==240&&
                task.DeadlineUtc()==start.AddMinutes(9).ToUniversalTime().Ticks,
                "long rest replaces the short one after the chosen number of rounds");
            var tail=start.AddMinutes(8).AddSeconds(33);
            data.Dark=true;ApplyTheme();var panel=TimerPanel(task,data.Categories[0].Color,tail);
            Shot(panel,"pomodoro-focus-dark",306,74);
            Assert(task.PomodoroPhase(tail).Remaining==87&&TimerDisplay(task,tail)=="剩余 00:27",
                "an overtime policy keeps the round clock independent of the remaining task budget");
            var automatic=task.Copy();automatic.TimerMode=Book.AutoFinish;
            Assert(automatic.PomodoroPhase(tail).Remaining==27&&automatic.PomodoroPhase(tail).Duration==60,
                "the final auto-finish focus round is capped by the remaining estimate");
            Assert(!data.CompleteDue(start.AddMinutes(11))&&task.InOvertime(start.AddMinutes(11))&&
                TimerDisplay(task,start.AddMinutes(11))=="超时 01:00",
                "overtime advances only for active focus time");
            data.SetStatus(task,2,start.AddMinutes(11));
            Assert(task.Logged==360&&task.History.Last().Contains("休息 5 分钟"),
                "manual finish during a break settles only preceding focus sessions");
            data.TimerMode=Book.AskAtZero;
            task=create(2);data.StartTimer(task,start);
            var late=start.AddSeconds(130);
            Assert(AwaitingChoice(task,late)&&task.Elapsed(late)==120,"ask-at-zero reaches the deadline before the rest");
            ChooseOvertime(task,TimerChoice.Extend,late);
            Assert(task.ExtraSeconds==900&&task.Elapsed(new DateTime(task.DeadlineUtc(),DateTimeKind.Utc))==1020,
                "extension means fifteen extra focus minutes, excluding intervening breaks");
            data.SetStatus(task,2,late);
            data.TimerMode=Book.AutoFinish;
            task=create(0);data.StartTimer(task,start);
            Assert(!data.CompleteDue(start.AddDays(2))&&task.Elapsed(start.AddDays(2))==86400&&
                task.Snapshot(start.AddDays(2)).Logged==86400,"open-ended cycles continue across two midnights until manual finish");
            data.ChangeEstimate(task,3,start.AddMinutes(5));
            Assert(task.Status==2&&task.Logged==240&&task.Estimate==3,
                "shortening an active estimate settles the original focus interval first");
            task=create(30);task.Seconds[task.Day]=28*60;
            data.StartTimer(task,start);Assert(task.DeadlineUtc()==start.AddMinutes(2).ToUniversalTime().Ticks,
                "already logged time reduces the remaining focus budget");
            data.SetStatus(task,2,start.AddMinutes(1));
            task=create(30);data.StartTimer(task,start,false);
            Assert(task.Pomodoro==null&&task.Elapsed(rest)==1620,"one-off continuous timing overrides a Pomodoro default");
        }finally{
            if(db!=oldDb)db.Dispose();db=oldDb;data=old;filter=oldFilter;ClearUndo();ApplyTheme();
        }
    }
    void PomodoroDialogChecks(){
        var saved=data;
        try{
            data=saved.SettingsSnapshot();Open(3);main.UpdateLayout();
            Func<FrameworkElement,string,Button> find=(parent,title)=>ChildrenOf<Button>(parent)
                .Single(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text==title);
            WithDialog(w=>{
                w.UpdateLayout();
                var fields=ChildrenOf<TextBox>(w).ToList();var save=find(w,"保存节奏");
                fields[0].Text="0";Assert(!save.IsEnabled,"Pomodoro editor rejects zero length focus");
                fields[0].Text="2";fields[1].Text="5";fields[2].Text="2";
                Assert(!save.IsEnabled,"long rest cannot be shorter than short rest");
                fields[1].Text="1";fields[3].Text="2";EditorPreview(w,"pomodoro-settings");
                save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            });
            find(main,"设置番茄钟").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            main.UpdateLayout();
            var mode=ChildrenOf<ComboBox>(main).Single(c=>AutomationProperties.GetName(c)=="默认计时方式");
            mode.SelectedIndex=1;
            Assert(db.Load().UsePomodoro&&db.Load().Rhythm.Focus==2,"default timer and rhythm save from settings");
            var task=new Entry{Title="检查番茄钟",Day=Book.Key(DateTime.Today),Cat=data.Categories[0].Id};
            data.Items.Add(task);Open(0);main.UpdateLayout();
            ChildrenOf<Button>(main).Single(b=>Equals(b.ToolTip,"开始番茄钟")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(task.Pomodoro!=null&&task.Pomodoro.Rhythm.Focus==2,"play button starts the selected rhythm");
            task.Running=DateTime.UtcNow.AddSeconds(-127).Ticks;Changed();main.UpdateLayout();
            find(main,"跳过休息").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(!task.PomodoroPhase(DateTime.Now).Rest&&db.Load().Items.Single().Pomodoro.Skips.Count==1,
                "a break can be skipped directly on the active task card");
            UndoChange();task=data.Items.Single();
            Assert(task.PomodoroPhase(DateTime.Now).Rest&&task.Pomodoro.Skips.Count==0,"undo restores the prior break without double counting");
            ChangeStatus(task,2);
            Assert(task.Logged==120,"checking off during the break keeps the focused minutes");
            ChangeStatus(task,0);main.UpdateLayout();
            StatusMenu(main,task);
            activeMenu.Items.OfType<MenuItem>().Single(m=>AutomationProperties.GetName(m)=="用连续计时开始")
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert(task.Running!=0&&task.Pomodoro==null&&data.UsePomodoro,"task menu overrides the default for just one run");
        }finally{
            data=saved;ClearUndo();observedRun=null;Open(0);Changed();
        }
    }
}
}
