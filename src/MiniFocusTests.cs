using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Forms=System.Windows.Forms;

namespace Shiguang {
partial class App {
    void MiniFocusTests(){
        var saved=data;var w=new Window();
        try{
            data=Book.New();ApplyTheme();
            RefreshMiniFocus();
            Assert(miniFocusWindow==null&&!data.Windows.ContainsKey(MiniKey),
                "mini focus stays disabled for new and upgraded profiles until explicitly opened");
            var primary=new Rect(0,0,1366,768);var second=new Rect(-1440,32,1440,900);
            var p=new Place{X=-321,Y=860,W=MiniShortWidth,H=MiniShortHeight,Mode=1};
            FitMiniPlace(p,new[]{primary,second},primary);
            Assert(p.X==-321&&p.Y==860&&p.H==MiniShortHeight,"mini focus reopens folded on its original monitor");
            FitMiniPlace(p,new[]{primary,second},primary,true);
            Assert(p.X+p.W==second.Right&&p.Y+p.H==second.Bottom,"expanding a corner mini window stays in the secondary work area");
            FitMiniPlace(p,new[]{primary},primary);
            Assert(FitsScreen(p,new[]{primary}),"removing the secondary monitor brings mini focus back into view");

            var start=new DateTime(2026,12,20,23,59,0,DateTimeKind.Local);
            var task=new Entry{Title="复习阅读笔记",Cat=data.Categories[1].Id,Day=Book.Key(start),Estimate=25};
            data.Items.Add(task);data.TimerMode=Book.KeepTiming;data.StartTimer(task,start,false);
            Action<DateTime> tick;
            var panel=MiniPanel(w,p,task,out tick);tick(start.AddMinutes(4).AddSeconds(1));
            Shot(panel,"mini-focus",MiniWidth,MiniHeight);
            Func<string,bool> has=text=>ChildrenOf<TextBlock>(panel).Any(t=>t.Text==text);
            Assert(has(task.Title)&&has("20:59"),"mini focus reports the live countdown after midnight");
            tick(start.AddMinutes(26));
            Assert(has("连续计时 · 超时")&&has("01:00"),"mini focus displays overtime without rebuilding the panel");
            task.Estimate=0;tick(start.AddMinutes(65));
            Assert(has("连续计时 · 已用")&&has("01:05:00"),"mini focus tracks untimed tasks past one hour");

            task.Estimate=25;task.Pomodoro=new PomodoroRun{Rhythm=new PomodoroRhythm{Focus=1,Short=1,Long=2,Rounds=2}};
            data.Dark=true;ApplyTheme();panel=MiniPanel(w,p,task,out tick);
            tick(start.AddSeconds(65));Shot(panel,"mini-rest-dark",MiniWidth,MiniHeight);
            var skip=ChildrenOf<Button>(panel).Single(b=>Equals(b.ToolTip,"跳过休息"));
            Assert(skip.Visibility==Visibility.Visible&&has("00:55")&&has("第1轮 · 短休息   任务剩余 24:00"),
                "short break displays independent phase and task clocks");
            tick(start.AddSeconds(123));
            Assert(skip.Visibility==Visibility.Collapsed&&has("00:57"),"the skip button disappears on the next focus interval");
            task.Title="阅读一份较长的工作材料并整理好讨论要点";
            p.H=MiniShortHeight;panel=MiniPanel(w,p,task,out tick);
            tick(start.AddSeconds(190));Shot(panel,"mini-folded-dark",MiniShortWidth,MiniShortHeight);
            Assert(has("长休息")&&has("01:50")&&ChildrenOf<Button>(panel).All(b=>b.ActualWidth>0),
                "folded mini focus keeps long-break and completion controls with a long title");
        }finally{w.Close();data=saved;ApplyTheme();}
    }

    void MiniFocusSmoke(){
        var rhythm=data.Rhythm;
        var task=new Entry{Title="整理笔记",Cat=data.Categories[0].Id,Day=Book.Key(DateTime.Today),Status=1};
        data.Items.Add(task);
        Action<string> click=tip=>{
            miniFocusWindow.UpdateLayout();
            ChildrenOf<Button>(miniFocusWindow).Single(b=>Equals(b.ToolTip,tip)&&b.IsVisible)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        try{
            ShowMiniFocus();var w=miniFocusWindow;
            Assert(!w.ShowActivated&&w.Topmost&&w.IsVisible&&!w.ShowInTaskbar,"mini window opens pinned without taking focus");
            click("开始计时");
            Assert(task.Running!=0&&data.ActiveTask()==task,"a manual in-progress task can start the shared timer from mini focus");
            click("取消置顶");click("收起");w.UpdateLayout();
            var saved=db.Load().Windows[MiniKey];
            Assert(!w.Topmost&&saved.Mode==0&&saved.H==MiniShortHeight&&!saved.Hidden,"pin and fold preferences persist without hiding the timer");
            var secondary=Forms.Screen.AllScreens.FirstOrDefault(s=>!s.Primary);
            if(secondary!=null){
                var area=WidgetArea(secondary);var p=data.Windows[MiniKey];
                DropWidget(w,p,new Point(area.Left+12,area.Top+12),secondary.WorkingArea.Location);
                RefreshScreen();
                Assert(FitsScreen(p,new[]{area}),"mini focus stays on the selected monitor after display refresh");
            }
            click("关闭迷你专注，不结束计时");
            Assert(miniFocusWindow==null&&db.Load().Windows[MiniKey].Hidden&&task.Running!=0,
                "closing mini focus leaves the live task untouched");
            ShowMiniFocus();
            Assert(!miniFocusWindow.Topmost&&miniFocusWindow.Height==MiniShortHeight,"reopening respects the compact ordinary window");
            click("展开");click("完成当前任务");
            Assert(task.Status==2&&task.Running==0&&data.ActiveTask()==null,"mini completion uses the normal task settlement");
            task.Status=0;task.Seconds.Clear();
            data.Rhythm=new PomodoroRhythm{Focus=1,Short=1,Long=2,Rounds=2};
            data.StartTimer(task,DateTime.Now.AddSeconds(-65),true);Changed();
            click("跳过休息");
            Assert(task.Pomodoro.Skips.Count==1&&!task.PomodoroPhase(DateTime.Now).Rest,"mini skip immediately enters the next focus interval");
            click("完成当前任务");
            Assert(task.Logged>=60&&task.Logged<65,"mini completion excludes the skipped break from the task log");
            data.Windows.Remove(MiniKey);RefreshMiniFocus();
            Assert(miniFocusWindow==null&&miniFocusTick==null,"restoring a profile without mini preferences closes the old window");
        }finally{
            data.Windows.Remove(MiniKey);data.Items.Remove(task);data.Rhythm=rhythm;
            ClearUndo();Changed();
        }
    }
}
}
