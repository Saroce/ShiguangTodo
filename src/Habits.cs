using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Shiguang {
// A check-in is a local calendar date, independent of planned work and timers.
public sealed class Habit {
    public string Id=Guid.NewGuid().ToString("N"),Title="",Since=Book.Key(DateTime.Today);
    public int Weekdays=127,WeeklyGoal; // Monday is bit 0. A positive goal allows any days of the week.
    public List<string> Days=new List<string>();

    static bool ValidDay(string key){
        DateTime day;
        return DateTime.TryParseExact(key,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out day)
            &&day.Year>=1902&&day.Year<=2099;
    }
    internal static bool ValidList(List<Habit> habits){
        if(habits==null)return false;
        var ids=new HashSet<string>();
        foreach(var h in habits){
            if(h==null||String.IsNullOrWhiteSpace(h.Id)||!ids.Add(h.Id)||String.IsNullOrWhiteSpace(h.Title)
                ||h.Title.Length>50||!ValidDay(h.Since)||h.Weekdays<1||h.Weekdays>127||h.WeeklyGoal<0||h.WeeklyGoal>7
                ||h.Days==null||h.Days.Any(d=>!ValidDay(d)||String.CompareOrdinal(d,h.Since)<0)
                ||h.Days.Distinct().Count()!=h.Days.Count)return false;
        }
        return true;
    }
    internal bool Planned(DateTime day){
        return WeeklyGoal>0||(Weekdays&(1<<(((int)day.DayOfWeek+6)%7)))!=0;
    }
    internal bool Toggle(DateTime day,DateTime today){
        day=day.Date;
        if(day>today.Date||day<Book.Date(Since))return false;
        var key=Book.Key(day);
        if(Days.Remove(key))return true; // A change of frequency may have made this a rest day.
        if(!Planned(day))return false;
        Days.Add(key);return true;
    }
}

// Apply the same rule to the weekly grid and lifetime statistics. An unfinished
// current day or week cannot break a streak before that period has ended.
sealed class HabitProgress {
    internal readonly Habit Item;
    internal readonly DateTime Today,Since;
    internal readonly HashSet<DateTime> Marks;
    internal int Met,Periods,Streak,Best;
    internal HabitProgress(Habit item,DateTime today){
        Item=item;Today=today.Date;Since=Book.Date(item.Since);
        Marks=new HashSet<DateTime>(item.Days.Select(Book.Date).Where(d=>d<=Today));
        if(item.WeeklyGoal>0){
            var current=Book.Monday(Today);
            for(var monday=Book.Monday(Since);monday<=current;monday=monday.AddDays(7)){
                int count,goal;Week(monday,out count,out goal);
                Record(count>=goal,monday==current);
            }
        }else{
            for(var day=Since;day<=Today;day=day.AddDays(1))
                if(item.Planned(day))Record(Marks.Contains(day),day==Today);
        }
    }
    void Record(bool done,bool current){
        if(!done&&current)return;
        Periods++;
        if(done){Met++;Streak++;Best=Math.Max(Best,Streak);}
        else Streak=0;
    }
    internal void Week(DateTime monday,out int count,out int goal){
        count=goal=0;
        for(int i=0;i<7;i++){
            var day=monday.AddDays(i);
            if(day<Since||!Item.Planned(day))continue;
            goal++;
            if(Marks.Contains(day))count++;
        }
        if(Item.WeeklyGoal>0)goal=Math.Min(goal,Item.WeeklyGoal);
    }
}

partial class App {
    const int HabitPage=5;
    const string HabitGlyph="\uEB51";
    DateTime? habitWeek;
    ScrollViewer habitScroll;
    Action refreshHabitHistory;
    void OpenHabits(){
        habitWeek=null;habitScroll=null;Open(HabitPage);
    }
    Button HabitLink(){
        return NavItem(HabitGlyph,"习惯",page==HabitPage,OpenHabits,"习惯打卡与历史记录");
    }
    string HabitRule(Habit h){
        if(h.WeeklyGoal>0)return "每周 "+h.WeeklyGoal+" 天";
        if(h.Weekdays==127)return "每天";
        if(h.Weekdays==31)return "周一至周五";
        if(h.Weekdays==96)return "周末";
        return "每周"+String.Join("、",Week.Where((label,i)=>(h.Weekdays&(1<<i))!=0));
    }
    string HabitSummary(HabitProgress p){
        string unit=p.Item.WeeklyGoal==0?"次":"周";
        return "达标率 "+Pct(p.Met,p.Periods)+"    连续 "+p.Streak+unit+"    最长 "+p.Best+unit;
    }
    string HabitDetails(HabitProgress p){
        bool weekly=p.Item.WeeklyGoal>0;
        return "自 "+p.Item.Since+" 起，"+(weekly?"按周达标 "+p.Met+" / "+p.Periods+" 周。首周目标以剩余天数为限。":"在计划日打卡 "+p.Met+" / "+p.Periods+" 次。休息日不影响连续记录。")
            +(weekly?"本周":"今天")+"尚未达标时，结束后再计入。";
    }
    void CheckHabit(Habit item,DateTime date){
        if(!item.Planned(date)&&item.Days.Contains(Book.Key(date))&&!Notice("取消历史打卡",
            "按当前频率，这一天是休息日。取消后需要先修改频率，才能重新打卡。",confirm:"取消打卡"))return;
        if(!data.Habits.Contains(item)||!item.Toggle(date,DateTime.Today))return;
        Save();Refresh();
        if(refreshHabitHistory!=null)refreshHabitHistory();
    }
    FrameworkElement HabitDay(HabitProgress p,DateTime date,bool calendar){
        bool done=p.Marks.Contains(date),today=date==p.Today;
        bool eligible=date>=p.Since&&date<=p.Today&&p.Item.Planned(date);
        bool enabled=done||eligible;
        string reason=done?"取消打卡":date>p.Today?"日期还未到":date<p.Since?"尚未开始":eligible?"打卡":"休息日";
        string label=p.Item.Title+" · "+Book.Key(date)+" · "+reason;
        string bg=done?Accent:eligible?Pale:"Transparent";
        string fg=done?"#FFFFFF":eligible?Blue:Sub;
        FrameworkElement mark=calendar?T(date.Day.ToString(),14,fg,done||today):
            done?Icon("\uE73E",14,fg):T(enabled?"＋":date>p.Today&&p.Item.Planned(date)?"○":"–",14,fg,today);
        var b=Btn(mark,()=>CheckHabit(p.Item,date),label,bg,0,0);
        b.IsEnabled=enabled;b.Width=calendar?42:30;b.Height=calendar?34:30;
        b.Margin=M(1,2);b.HorizontalAlignment=HorizontalAlignment.Center;
        if(today){b.BorderBrush=B(done?Accent:Blue);b.BorderThickness=new Thickness(1.5);}
        if(!enabled)b.Opacity=.65;
        ToolTipService.SetShowOnDisabled(b,true);
        System.Windows.Automation.AutomationProperties.SetName(b,label);
        return b;
    }
    static Grid HabitColumns(){
        var columns=G(-5.5,-1,-1,-1,-1,-1,-1,-1,88);
        for(int i=1;i<=7;i++){
            columns.ColumnDefinitions[i].MinWidth=39;
            columns.ColumnDefinitions[i].MaxWidth=76;
        }
        return columns;
    }
    FrameworkElement HabitRow(HabitProgress p,DateTime monday){
        int count,goal;p.Week(monday,out count,out goal);
        var row=HabitColumns();
        var h=p.Item;
        var title=T(h.Title,16,Ink,true);title.ToolTip=h.Title;
        var rule=T(HabitRule(h),12,Sub);rule.ToolTip=rule.Text;
        var streak=T("连续 "+p.Streak+(h.WeeklyGoal>0?" 周":" 次"),12,Sub);
        streak.ToolTip=HabitSummary(p)+"\n"+HabitDetails(p);
        var desc=H(T(goal==0?"本周无安排":count+" / "+goal+" 天",13,goal>0&&count>=goal?Blue:Sub,true),
            Space(14),streak);
        var text=Stack(title,Space(5),Pair(rule,desc));
        text.Margin=new Thickness(0,0,24,0);text.VerticalAlignment=VerticalAlignment.Center;
        Add(row,text);
        for(int i=0;i<7;i++){
            var date=monday.AddDays(i);
            Add(row,Box(HabitDay(p,date,false),date==p.Today?Soft:"Transparent"),i+1);
        }
        var history=Small("历史",()=>HabitHistory(h));history.ToolTip="查看月历，补打卡或取消";
        Add(row,H(history,I("\uE70F",()=>EditHabit(h),"编辑习惯")),8);
        var card=Box(row,Paper);card.Padding=M(13);
        card.MinHeight=76;card.BorderBrush=B(Line);card.BorderThickness=new Thickness(0,0,0,1);
        return card;
    }
    FrameworkElement HabitPanel(){
        var today=DateTime.Today;
        var current=Book.Monday(today);
        var panel=Rows(0,-1);panel.Margin=Top(14);
        if(data.Habits.Count==0){
            Add(panel,EmptyView(HabitGlyph,"还没有习惯","从一件想坚持的小事开始，可以每天打卡，也可以按周安排。","新建第一个习惯",()=>EditHabit()),0,1);
            return panel;
        }
        var items=data.Habits.Select(h=>new HabitProgress(h,today)).ToList();
        var first=Book.Monday(items.Min(p=>p.Since));
        var monday=habitWeek??current;
        if(monday<first||monday>=current){monday=current;habitWeek=null;}
        var prev=I("\uE76B",()=>{habitWeek=monday.AddDays(-7);Refresh();},"上一周");
        prev.IsEnabled=monday>first;
        var next=I("\uE76C",()=>{habitWeek=monday.AddDays(7);Refresh();},"下一周");
        next.IsEnabled=monday<current;
        var sunday=monday.AddDays(6);
        var range=monday.ToString("yyyy年M月d日")+" – "+sunday.ToString(monday.Year==sunday.Year?"M月d日":"yyyy年M月d日");
        var browse=H(prev,T(range,16,Ink,true),next,Small("本周",()=>{habitWeek=null;Refresh();},monday==current));
        int complete=0,total=0;
        foreach(var item in items){
            int count,goal;item.Week(monday,out count,out goal);
            if(goal==0)continue;
            total++;if(count>=goal)complete++;
        }
        var bar=Bar((double)complete/Math.Max(total,1),Accent,6);bar.Width=94;
        var summary=H(T((current==monday?"本周":"当周")+"达标 "+complete+" / "+total+" 项",14,Blue,true),Space(12),bar);
        var head=Stack(Pair(browse,summary),Space(10));
        var grid=HabitColumns();
        string caption=monday==current?"今天已打卡 "+items.Count(p=>p.Marks.Contains(today))+" 项":"历史记录 · 可补打卡";
        Add(grid,T(caption,14,Ink,true));
        for(int i=0;i<7;i++){
            var d=monday.AddDays(i);bool now=d==today;
            var name=T(now?"今天":"周"+Week[i],12,now?Blue:Sub,now);
            var date=T(d.Day.ToString(),15,now?Blue:Ink,true);
            name.HorizontalAlignment=date.HorizontalAlignment=HorizontalAlignment.Center;
            Add(grid,Box(Stack(name,date),now?Pale:"Transparent",8,4),i+1);
        }
        var top=Box(grid,Soft,10);top.Padding=new Thickness(13,6,13,6);
        // Keep the dates visible while scrolling and align them to the viewport, excluding its scrollbar.
        top.HorizontalAlignment=HorizontalAlignment.Left;Add(head,top);
        var list=Stack();
        list.SizeChanged+=(s,e)=>{top.Width=e.NewSize.Width;};
        foreach(var item in items)Add(list,HabitRow(item,monday));
        Add(list,Space(14));Add(list,WrapText("点击日期格打卡或取消。在「历史」中补打卡、查看达标率和最长连续记录。",12,Sub));
        double offset=habitScroll==null?0:habitScroll.VerticalOffset;
        habitScroll=Scroll(list);habitScroll.ScrollToVerticalOffset(offset);
        Add(panel,head);Add(panel,habitScroll,0,1);
        return panel;
    }
}
}
