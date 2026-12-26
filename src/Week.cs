using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Shiguang {
partial class App {
    static int WeekStart(Entry e){
        DateTime start,end;
        if(e.Running!=0)start=TimerStart(e);
        else if(!ActualRange(e,out start,out end))return e.Start;
        return start.Hour*60+start.Minute;
    }
    static int WeekDuration(Entry e){
        if(e.Running!=0){
            // Use the whole current run, including elapsed time, even after a restart.
            long seconds=e.Estimate>0?(e.DeadlineUtc()-e.Running)/TimeSpan.TicksPerSecond:e.Elapsed(DateTime.Now);
            return (int)Math.Ceiling(seconds/60.0);
        }
        DateTime start,end;
        return ActualRange(e,out start,out end)?(int)Math.Ceiling((end-start).TotalMinutes):e.Estimate;
    }
    static string WeekTime(Entry e){
        if(e.Running==0)return TaskTime(e);
        var start=TimerStart(e);
        var deadline=TimerDeadline(e);
        return start.ToString("HH:mm")+(deadline.HasValue?" – "+EndTime(start,deadline.Value):" 开始");
    }
    const double WeekHourHeight=54;
    static double CenteredWeekOffset(double timeY,double viewport,double limit){
        return Math.Max(0,Math.Min(limit,timeY-viewport/2));
    }
    const double WeekMinute=WeekHourHeight/60;
    const int Quarter=15;
    sealed class WeekSlot {
        public Entry Task;
        public bool Actual,Continuation,Continues;
        public double Y,Height;
        public int Lane;
    }

    // Keep plans in the original dates for reporting. Only the visible interval
    // moves to the actual date, and each day owns its half-open [start,end) part.
    static List<WeekSlot>[] WeekSlots(Book book,string category,DateTime monday,DateTime now){
        var days=Enumerable.Range(0,7).Select(i=>new List<WeekSlot>()).ToArray();
        var limit=monday.AddDays(7);
        string previous=Book.Key(monday.AddDays(-1)),first=Book.Key(monday),after=Book.Key(limit);
        foreach(var task in book.Items){
            if(task.Status==3||(category!=null&&task.Cat!=category))continue;
            DateTime start,end;
            bool actual=true;
            if(task.Running!=0){
                start=TimerStart(task);
                end=TimerDeadline(task)??now;
            }else{
                // The date prefix is sortable, including on completed tasks moved
                // from another week. Skip parsing out-of-range historical entries.
                if(task.Status==2&&task.StartedAt!=null&&task.DoneAt!=null&&
                   (String.CompareOrdinal(task.StartedAt,after)>=0||String.CompareOrdinal(task.DoneAt,first)<0))continue;
                if(!ActualRange(task,out start,out end)){
                    if(task.Start<0||String.CompareOrdinal(task.Day,previous)<0||String.CompareOrdinal(task.Day,after)>=0)continue;
                    actual=false;
                    start=Book.Date(task.Day).AddMinutes(task.Start);
                    end=start.AddMinutes(task.Estimate);
                }
            }
            if(start>=limit)continue;
            // Retain an instant task and the very first frame of a live timer.
            if(end<=start)end=start.AddTicks(1);
            for(var d=start.Date<monday?monday:start.Date;d<end&&d<limit;d=d.AddDays(1)){
                double begin=Math.Max(0,(start-d).TotalMinutes),finish=Math.Min(1440,(end-d).TotalMinutes);
                double height=Math.Max(Quarter,finish-begin)*WeekMinute;
                days[(d-monday).Days].Add(new WeekSlot{Task=task,Actual=actual,
                    Continuation=start<d,Continues=end>d.AddDays(1),
                    Y=Math.Min(begin*WeekMinute,24*WeekHourHeight-height),Height=height});
            }
        }
        return days;
    }

    // One grid per connected group. Reuse the earliest free lane; a new column
    // is needed only when all previous lanes overlap the next visible card.
    static IEnumerable<List<WeekSlot>> WeekGroups(IEnumerable<WeekSlot> entries){
        var group=new List<WeekSlot>();
        var lanes=new SortedSet<Tuple<double,int>>();
        double until=0;
        foreach(var slot in entries.OrderBy(t=>t.Y).ThenByDescending(t=>t.Height)){
            if(group.Count>0&&slot.Y>=until-.001){
                yield return group;
                group=new List<WeekSlot>();lanes.Clear();
            }
            var next=lanes.Min;
            if(next!=null&&next.Item1<=slot.Y+.001){
                slot.Lane=next.Item2;
                lanes.Remove(next);
            }else slot.Lane=lanes.Count;
            double bottom=slot.Y+slot.Height;
            lanes.Add(Tuple.Create(bottom,slot.Lane));
            until=Math.Max(until,bottom);
            group.Add(slot);
        }
        if(group.Count>0)yield return group;
    }
    FrameworkElement WeekGrid(DateTime monday,DateTime now){
        var slots=WeekSlots(data,filter,monday,now);
        var untimed=Enumerable.Range(0,7).Select(i=>data.ForDay(monday.AddDays(i),filter)
            .Where(x=>x.Status!=3&&WeekStart(x)<0).ToList()).ToArray();
        var layout=Rows(0,0,-1);
        double[] widths={56,-1,-1,-1,-1,-1,-1,-1};
        var heads=G(widths);var floating=G(widths);var grid=G(widths);
        var hint=T("15 分钟",11,Sub);
        hint.ToolTip="双击空白处创建任务，拖动可框选时段。\n拖动任务可改期，拖动底边可调整预计时长。";
        hint.HorizontalAlignment=HorizontalAlignment.Center;Add(heads,hint);
        var gestures=new WeekGestures(this,grid,monday);
        var days=untimed.Any(list=>list.Count>0);
        if(days)Add(floating,T("全天",12,Sub));
        const double rowHeight=WeekHourHeight;
        double timeY=now.TimeOfDay.TotalHours*rowHeight;
        grid.Height=24*rowHeight;grid.VerticalAlignment=VerticalAlignment.Top;
        for(int hr=0;hr<24;hr++){
            var t=T(HM(hr*60),12,Sub);t.Margin=Top(hr*rowHeight+1);t.VerticalAlignment=VerticalAlignment.Top;Add(grid,t);
            for(int i=0;i<7;i++){
                DateTime d=monday.AddDays(i);
                var cell=Box(null,d==now.Date?Tint("#6DAFEF","14"):"Transparent");cell.BorderBrush=B(Line);
                cell.BorderThickness=new Thickness(1,1,0,0);cell.Margin=Top(hr*rowHeight);cell.Height=rowHeight;cell.VerticalAlignment=VerticalAlignment.Top;
                cell.ToolTip="双击添加 "+HM(hr*60)+" 的任务";
                gestures.AddCell(cell,i+1);Add(grid,cell,i+1);
            }
        }
        for(int i=0;i<7;i++){
            DateTime day=monday.AddDays(i);bool today=day==now.Date;
            var badge=Box(T(day.Day.ToString(),18,today?"#FFFFFF":Ink,true),today?Accent:"Transparent",18);
            badge.Width=badge.Height=34;((TextBlock)badge.Child).HorizontalAlignment=HorizontalAlignment.Center;
            var wd=T("周"+Week[i],13,today?Blue:Sub);wd.HorizontalAlignment=HorizontalAlignment.Center;
            Add(heads,Btn(Stack(wd,badge),()=>{selected=day;view=0;Refresh();},"查看当天",today?Pale:"Transparent",1,5),i+1);
            if(days){
                var box=Stack();box.Background=Brushes.Transparent;EnableDrop(box,day);
                foreach(var e in untimed[i])Add(box,Event(e,false));
                Add(floating,box,i+1);
            }
            foreach(var group in WeekGroups(slots[i])){
                int count=group.Max(s=>s.Lane)+1;
                if(count>=4){
                    Add(grid,CrowdedWeekGroup(group),i+1);
                    continue;
                }
                var lanes=G(Enumerable.Repeat(-1.0,count).ToArray());
                foreach(var slot in group){
                    var card=Event(slot.Task,slot.Height>=44,slot,count>1);
                    card.Height=slot.Height;card.Margin=Top(slot.Y);card.VerticalAlignment=VerticalAlignment.Top;
                    Add(lanes,card,slot.Lane);
                    gestures.AddCard(lanes,slot,card,i+1);
                }
                Add(grid,lanes,i+1);
            }
            if(today){
                var indicator=Box(null,"#F2545F");indicator.Height=1.5;
                indicator.VerticalAlignment=VerticalAlignment.Top;indicator.IsHitTestVisible=false;
                // Move only the line on clock ticks, without laying out the task cards again.
                var position=new TranslateTransform();indicator.RenderTransform=position;
                Action<DateTime> move=at=>position.Y=Math.Max(0,Math.Min(grid.Height-indicator.Height,
                    at.TimeOfDay.TotalHours*rowHeight-indicator.Height/2));
                move(now);
                indicator.Loaded+=delegate{clockTick+=move;};
                indicator.Unloaded+=delegate{clockTick-=move;};
                Add(grid,indicator,i+1);
            }
        }
        // 24:00 closes the last slot and is never a task start time.
        var endRow=G(widths);
        var endLabel=T("24:00",12,Sub);endLabel.Margin=new Thickness(0,1,0,4);Add(endRow,endLabel);
        var edge=Add(endRow,new Border{Height=1,Background=B(Line),VerticalAlignment=VerticalAlignment.Top},1);
        Grid.SetColumnSpan(edge,7);
        var scroll=Scroll(Stack(grid,endRow));
        // Repaints keep the user's position. On entry, wait for the real viewport below the all-day row.
        bool center=weekScroll==null||lastMonday!=monday||weekScroll.ViewportHeight<=0;
        if(!center)scroll.ScrollToVerticalOffset(weekScroll.VerticalOffset);
        weekScroll=scroll;lastMonday=monday;
        scroll.ScrollChanged+=(s,e)=>{
            if(e.OriginalSource!=scroll||scroll.ViewportHeight<=0||scroll.ExtentHeight<=0)return;
            if(center){
                center=false;
                scroll.ScrollToVerticalOffset(CenteredWeekOffset(timeY,scroll.ViewportHeight,scroll.ScrollableHeight));
            }
            double v=Math.Max(0,scroll.ActualWidth-scroll.ViewportWidth);
            heads.Margin=floating.Margin=new Thickness(0,0,v,0);
        };
        Add(layout,heads);Add(layout,new ScrollViewer{Content=floating,MaxHeight=106,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},0,1);
        Add(layout,scroll,0,2);return Box(layout,"Transparent",8,2,Line);
    }
    DateTime lastMonday;
    ScrollViewer weekScroll;
    Button CrowdedWeekGroup(List<WeekSlot> group){
        double y=group[0].Y,height=group.Max(s=>s.Y+s.Height)-y;
        var tasks=group.Select(s=>s.Task).OrderByDescending(e=>e.Status==1).ToArray();
        var title=T((tasks[0].Status==1?"▶ ":"")+tasks.Length+" 项 · 展开",height<23?10:13,Blue,true);
        var preview=Stack(title);
        int rows=Math.Min(3,(int)((height-26)/16));
        foreach(var e in tasks.Take(rows))Add(preview,T(e.Title,11,Sub));
        var btn=Btn(preview,null,"点击展开重叠任务，再选择要编辑的一项。",Pale,4,0);
        btn.Height=height;btn.Margin=new Thickness(2,y,2,0);btn.VerticalAlignment=VerticalAlignment.Top;
        btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        btn.AllowDrop=true;
        btn.Click+=delegate{
            Dropdown(btn,tasks.Select(e=>Choice((e.Status==1?"▶ ":"")+WeekTime(e)+"   "+e.Title,
                ()=>Edit(e,Book.Date(e.Day),e.Cat),dot:data.Cat(e.Cat).Color,
                hint:e.Title+"\n"+TimeTip(e)+" · "+States[e.Status])).ToArray());
        };
        return btn;
    }
    Button Event(Entry e,bool tall,WeekSlot slot=null,bool narrow=false){
        var c=data.Cat(e.Cat);
        bool compact=slot!=null&&slot.Height<23;
        string prefix=slot!=null&&slot.Continuation?"续 · ":"";
        var title=T(prefix+(e.Status==2?"✓ ":e.Running!=0?"▶ ":"")+e.Title,compact?10:13,e.Status==2?Sub:Ink,true);
        string time=narrow?HM(slot.Continuation?0:WeekStart(e)):WeekTime(e);
        var strip=Box(Stack(title,tall?T(time,11,Sub):null),Tint(c.Color,"28"),5,0);
        strip.Padding=M(compact?2:4,compact?0:tall?4:2);
        strip.BorderBrush=B(c.Color);strip.BorderThickness=new Thickness(compact?3:4,0,0,0);
        string tip=e.Title+"\n"+TimeTip(e)+" · "+States[e.Status];
        if(slot!=null&&(slot.Continuation||slot.Actual))tip+="\n计划日期  "+e.Day;
        var b=Btn(strip,()=>Edit(e,Book.Date(e.Day),e.Cat),tip,"Transparent",2,compact?0:1);
        b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.VerticalContentAlignment=VerticalAlignment.Stretch;
        b.MouseRightButtonUp+=delegate{StatusMenu(b,e);};
        if(slot==null||!slot.Actual)EnableDrag(b,e);
        return b;
    }
}
}
