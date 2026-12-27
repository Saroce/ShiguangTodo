using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    void HabitChecks(){
        var monday=new DateTime(2026,12,28);
        var h=new Habit{Title="晨读",Since=Book.Key(monday),Weekdays=5};
        var wed=monday.AddDays(2);
        Assert(!h.Toggle(monday.AddDays(-1),wed)&&!h.Toggle(monday.AddDays(1),wed)&&!h.Toggle(wed,monday),
            "habit rejects rest days, dates before creation and future check-ins");
        Assert(h.Toggle(monday,wed)&&h.Toggle(monday,wed)&&h.Days.Count==0,
            "a habit allows exactly one check-in per day and clicking again cancels it");
        h.Toggle(monday,wed);var p=new HabitProgress(h,wed);
        Assert(p.Streak==1&&p.Met==1&&p.Periods==1,"rest days and unfinished today preserve a habit streak");
        h.Toggle(wed,wed);
        var later=monday.AddDays(9);
        p=new HabitProgress(h,monday.AddDays(7));
        Assert(p.Streak==2&&p.Best==2&&p.Periods==2,"selected weekdays keep a habit streak over New Year");
        h.Toggle(later,later);p=new HabitProgress(h,later);
        Assert(p.Streak==1&&p.Best==2&&p.Periods==4&&p.Met==3,"missed days break only the current habit streak");
        h.Toggle(monday.AddDays(7),later);p=new HabitProgress(h,later);
        Assert(p.Streak==4&&p.Best==4&&p.Met==p.Periods,"historical check-ins repair a habit streak");
        var flexible=new Habit{Title="散步",Since=Book.Key(monday.AddDays(-2)),WeeklyGoal=3};
        foreach(int i in new[]{-2,-1,0,1,2,3,7})flexible.Toggle(monday.AddDays(i),later);
        p=new HabitProgress(flexible,later);int count,goal;
        p.Week(monday.AddDays(-7),out count,out goal);
        Assert(count==2&&goal==2&&p.Streak==2&&p.Met==2&&p.Periods==2,
            "weekly habits cap the first target to available days and ignore an open week");
        p=new HabitProgress(flexible,monday.AddDays(14));
        Assert(p.Streak==0&&p.Best==2&&p.Periods==3&&p.Met==2,"extra days cannot compensate for a missed later week");
        var list=new List<Habit>{h,flexible};
        Assert(Habit.ValidList(list)&&!Habit.ValidList(new List<Habit>{h,h})&&!Habit.ValidList(null),
            "habit validation enforces unique identities");
        h.Days.Add(h.Days[0]);Assert(!Habit.ValidList(list),"duplicate habit days are rejected");h.Days.RemoveAt(h.Days.Count-1);
        h.Days.Add("2027-02-29");Assert(!Habit.ValidList(list),"invalid habit dates are rejected");h.Days.RemoveAt(h.Days.Count-1);
        h.Weekdays=0;Assert(!Habit.ValidList(list),"empty weekly habit schedules are rejected");h.Weekdays=5;
        var folder=Path.Combine(root,"habits-"+Guid.NewGuid().ToString("N"));
        var b=Book.New();b.Habits=list;
        using(var store=new Database(folder)){
            store.Save(b);h.Toggle(later,later);store.Save(b);
            var backup=Path.Combine(folder,"habit-copy.db");
            store.Backup(backup);
            var old=Database.ReadBackup(backup);
            Assert(old.Habits.Count==2&&old.Habits[0].Days.Count==3&&old.Habits[1].WeeklyGoal==3,
                "SQLite and backups retain habit schedules and in-place edits");
            h.Title="阅读";h.Toggle(later,later);store.Save(b);
        }
        using(var store=new Database(folder)){
            var restored=store.Load();
            Assert(restored.Habits[0].Title=="阅读"&&restored.Habits[0].Days.Count==4&&restored.Items.Count==0
                &&new Report(restored,monday,later,null,later).Count==0,"habit history survives restart without creating task statistics");
        }
        var origin=data;int priorPage=page;var priorFilter=filter;
        try{
            page=HabitPage;filter=null;data=Book.New();
            var today=DateTime.Today;
            foreach(var sample in new[]{new Habit{Title="晨间阅读"},new Habit{Title="午后散步",WeeklyGoal=3},
                                       new Habit{Title="整理书桌",Weekdays=31},new Habit{Title="每周拉伸和力量训练",Weekdays=85}}){
                sample.Since=Book.Key(today.AddDays(-25));
                for(int i=24;i>=0;i--)if((i+data.Habits.Count)%4!=3)sample.Toggle(today.AddDays(-i),today);
                data.Habits.Add(sample);
            }
            foreach(bool dark in new[]{false,true}){
                data.Dark=dark;data.Render(PaintMain);
                var content=(FrameworkElement)main.Content;main.Content=null;
                Shot(content,dark?"habits-dark":"habits",900,600);
                Assert(ChildrenOf<Button>(content).Count(x=>Convert.ToString(x.ToolTip).Contains("晨间阅读 · "))==7
                    &&ChildrenOf<TextBlock>(content).Count(t=>t.Text.StartsWith("连续 ")&&t.ActualWidth>0&&
                        Convert.ToString(t.ToolTip).Contains("最长 "))==data.Habits.Count,
                    "compact habits show each streak and keep longest runs in the details in "+(dark?"dark":"light")+" mode");
            }
        }finally{
            data=origin;page=priorPage;filter=priorFilter;habitWeek=null;habitScroll=null;ApplyTheme();
        }
    }

    void HabitDialogChecks(){
        Action<FrameworkElement,string> click=(owner,label)=>{
            owner.UpdateLayout();
            var button=ChildrenOf<Button>(owner).First(x=>x.Content is TextBlock&&((TextBlock)x.Content).Text==label);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        var oldPage=page;var oldFilter=filter;int tasks=data.Items.Count;
        var today=DateTime.Today;
        OpenHabits();
        WithDialog(w=>{
            w.UpdateLayout();ChildrenOf<TextBox>(w).First().Text="散步";
            ChildrenOf<DatePicker>(w).Single().SelectedDate=today.AddDays(-40);
            ChildrenOf<ComboBox>(w).First().SelectedIndex=1;
            click(w,"周六");EditorPreview(w,"habits-editor");
            click(w,"保存习惯");
        });
        EditHabit();
        var h=data.Habits.First();
        Assert(h.Title=="散步"&&h.Weekdays==63&&h.Since==Book.Key(today.AddDays(-40)),"habit editor saves custom weekdays and a backdated start");
        WithDialog(w=>{
            w.UpdateLayout();
            ChildrenOf<ComboBox>(w).First().SelectedIndex=2;
            w.UpdateLayout();ChildrenOf<ComboBox>(w).Last().SelectedIndex=3;
            click(w,"保存习惯");
        });
        EditHabit(h);
        main.UpdateLayout();
        var check=ChildrenOf<Button>(main).Single(x=>Convert.ToString(x.ToolTip)==h.Title+" · "+Book.Key(today)+" · 打卡");
        check.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(h.WeeklyGoal==4&&db.Load().Habits.First().Days.Single()==Book.Key(today),"weekly habit daily button saves the check-in immediately");
        WithDialog(w=>{
            w.UpdateLayout();var yesterday=today.AddDays(-1);
            if(yesterday.Month!=today.Month){
                ChildrenOf<Button>(w).Single(x=>Convert.ToString(x.ToolTip)=="上个月").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                w.UpdateLayout();
            }
            click(w,yesterday.Day.ToString());EditorPreview(w,"habits-history");
            Assert(db.Load().Habits.First().Days.Count==2,"habit calendar can fill in a missed day");
            click(w,yesterday.Day.ToString());
        });
        click(main,"历史");
        Assert(h.Days.Single()==Book.Key(today)&&data.Items.Count==tasks&&refreshHabitHistory==null,
            "canceling a check-in preserves other days and all ordinary tasks");
        WithDialog(w=>{
            WithDialog(confirm=>click(confirm,"确认删除"));click(w,"删除习惯");
        });
        EditHabit(h);
        Assert(!db.Load().Habits.Any(x=>x.Id==h.Id),"confirmed habit removal also deletes its history");
        page=oldPage;filter=oldFilter;habitScroll=null;habitWeek=null;Refresh();
    }
}
}
