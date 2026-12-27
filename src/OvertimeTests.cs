using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    void OvertimeChecks(){
        var saved=data;var savedDb=db;
        try{
            data=Book.New();
            db=new Database(Path.Combine(root,"overtime-"+Guid.NewGuid().ToString("N")));
            var start=new DateTime(2026,12,22,23,50,0,DateTimeKind.Local);
            var cat=data.Categories[0];
            var e=new Entry{Title="整理笔记",Day=Book.Key(start),Cat=cat.Id,Estimate=8};
            e.Seconds[e.Day]=180;
            data.Items.Add(e);db.Save(data);
            var setting=TimerModeSetting();
            Shot(setting,"timer-options",580,108);
            var options=ChildrenOf<ComboBox>(setting).Single();
            Assert(options.SelectedIndex==Book.AutoFinish&&options.Items.Count==3,
                "automatic completion remains the default timer option");
            options.SelectedIndex=Book.KeepTiming;
            Assert(db.Load().TimerMode==Book.KeepTiming&&data.StartTimer(e,start),
                "changing the timer option persists the next launch policy");
            options.SelectedIndex=Book.AskAtZero;
            db.Save(data);data=db.Load();e=data.Items.Single();
            var now=start.AddMinutes(40).AddSeconds(17);
            Assert(e.TimerMode==Book.KeepTiming&&data.TimerMode==Book.AskAtZero&&!data.CompleteDue(now)&&
                e.InOvertime(now)&&!AwaitingChoice(e,now)&&TimerDisplay(e,now)=="超时 35:17",
                "timer keeps its own policy across a settings change, restart and overdue deadline");
            var replica=e.Snapshot(now);
            var report=new Report(data,start,now,null,now);
            Assert(report.Total==2597&&report.Planned==8&&replica.Seconds[e.Day]==780&&
                replica.Seconds[Book.Key(now)]==1817&&e.Logged==180&&e.Running!=0,
                "overtime splits actual hours at midnight without changing the forecast or live timer");
            var slots=WeekSlots(data,null,Book.Monday(start),now);
            Assert(slots[2].Single().Continuation&&slots[2].Single().Height>30*WeekMinute,
                "week timeline follows overtime into the next day");
            var panel=Box(TimerPanel(e,cat.Color,now),Paper,10,6,Line);
            Shot(panel,"timer-overtime",320,80);
            Assert(ChildrenOf<TextBlock>(panel).Any(t=>t.Text=="35:17")&&
                ChildrenOf<TextBlock>(panel).Any(t=>t.Text=="超时计时"),
                "overtime replaces a frozen zero with an elapsed overrun counter");
            data.ChangeEstimate(e,e.Estimate,now);
            Assert(e.Running!=0&&!data.NeedsSettlement(e,5,now)&&!data.StartTimer(new Entry(),now),
                "editing a task in overtime preserves the timer and the single-timer rule");
            data.SetStatus(e,2,now);
            Assert(e.Status==2&&e.Logged==2597&&e.DoneAt==now.ToString("s"),
                "manual completion retains all elapsed overtime");

            var ask=new Entry{Title="整理资料并确认下一步安排",Cat=cat.Id,Day=Book.Key(now),Estimate=10};
            data.Items.Add(ask);data.StartTimer(ask,now);
            var due=now.AddMinutes(10);
            Assert(!AwaitingChoice(ask,due.AddTicks(-1))&&AwaitingChoice(ask,due)&&!data.CompleteDue(due),
                "ask mode reaches zero without automatic settlement");
            var decision=due.AddSeconds(77);
            ChooseOvertime(ask,TimerChoice.Extend,decision);
            var extended=decision.AddMinutes(15);
            Assert(ask.Estimate==10&&ask.ExtraSeconds==977&&ask.DeadlineUtc()==extended.ToUniversalTime().Ticks&&
                TimerDisplay(ask,decision)=="剩余 15:00"&&!AwaitingChoice(ask,decision),
                "extension counts from the response and preserves planned minutes");
            data=db.Load();var renewed=data.Items.Last();
            ChooseOvertime(ask,TimerChoice.Finish,extended);
            Assert(renewed.ExtraSeconds==977&&AwaitingChoice(renewed,extended)&&renewed.Running!=0&&ask.Running!=0,
                "extension survives a reload and stale prompt actions are ignored");
            ChooseOvertime(renewed,TimerChoice.Continue,extended);
            var later=extended.AddMinutes(9);
            Assert(!AwaitingChoice(renewed,later)&&!data.CompleteDue(later)&&
                db.Load().Items.Last().TimerMode==Book.KeepTiming&&renewed.Elapsed(later)==2117,
                "continue answers the current prompt once and keeps counting");
            data.SetStatus(renewed,2,later);
            var finish=new Entry{Title="确认完成",Cat=cat.Id,Day=Book.Key(later),Estimate=1};
            data.Items.Add(finish);data.StartTimer(finish,later);
            ChooseOvertime(finish,TimerChoice.Finish,later.AddSeconds(73));
            Assert(finish.Status==2&&finish.Logged==73&&db.Load().Items.Last().Logged==73,
                "finish from the timer prompt records time spent awaiting the answer");
            var untimed=new Entry{Title="无预估",Cat=cat.Id,Day=Book.Key(later),Estimate=0};
            data.Items.Add(untimed);data.StartTimer(untimed,later);
            Assert(!AwaitingChoice(untimed,later.AddDays(2))&&!data.CompleteDue(later.AddDays(2))&&
                TimerDisplay(untimed,later.AddMinutes(2))=="已用 02:00",
                "open-ended tasks always require manual completion, even in ask mode");
            data.SetStatus(untimed,2,later.AddMinutes(2));
            var live=new Entry{Title="整理资料并确认下一步安排",Cat=cat.Id,Day=Book.Key(DateTime.Today),Estimate=1};
            data.Items.Add(live);data.StartTimer(live,DateTime.Now.AddMinutes(-3));
            var prompt=OvertimeWindow(live);
            var content=(FrameworkElement)prompt.Content;prompt.Content=null;
            Shot(content,"timer-prompt",(int)prompt.Width,(int)prompt.Height);
            var buttons=ChildrenOf<Button>(content).ToList();
            buttons.Single(b=>((TextBlock)b.Content).Text=="继续计时").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(!prompt.ShowActivated&&!prompt.ShowInTaskbar&&buttons.Count==3&&live.TimerMode==Book.KeepTiming&&live.Running!=0,
                "non-activating timeout prompt offers all choices and continues without pausing");
            prompt.Close();
        }finally{
            if(db!=savedDb)db.Dispose();
            db=savedDb;data=saved;ClearUndo();ApplyTheme();
        }
    }
}
}
