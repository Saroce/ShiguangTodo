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
            long seconds=e.WallSeconds(DateTime.Now);
            if(e.Estimate>0)seconds=Math.Max(seconds,(e.DeadlineUtc()-e.Running)/TimeSpan.TicksPerSecond);
            return (int)Math.Ceiling(seconds/60.0);
        }
        DateTime start,end;
        return ActualRange(e,out start,out end)?(int)Math.Ceiling((end-start).TotalMinutes):e.Estimate;
    }
    static string WeekTime(Entry e){
        if(e.Running==0)return TaskTime(e);
        var start=TimerStart(e);
        if(e.InOvertime(DateTime.Now))return start.ToString("HH:mm")+" 起 · 超时";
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
            if(task.Inbox||task.Status==3||(category!=null&&task.Cat!=category))continue;
            DateTime start,end;
            bool actual=true;
            if(task.Running!=0){
                start=TimerStart(task);
                end=task.InOvertime(now)?now:(TimerDeadline(task)??now);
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
        var slots=WeekSlots(data,null,monday,now);
        var untimed=Enumerable.Range(0,7).Select(i=>data.ForDay(monday.AddDays(i))
            .Where(x=>x.Status!=3&&WeekStart(x)<0).ToList()).ToArray();
        var hidden=new int[7];
        var panel=Rows(0,-1);
        if(filter!=null){
            // Count rendered dates, including actual runs moved from another week.
            // Overnight tasks belong to each covered column but only once to the week.
            var week=new Dictionary<string,Entry>();
            for(int i=0;i<7;i++){
                var entries=slots[i].Select(x=>x.Task).Concat(untimed[i]);
                foreach(var task in entries)week[task.Id]=task;
                hidden[i]=entries.Where(x=>x.Cat!=filter).Select(x=>x.Id).Distinct().Count();
                slots[i].RemoveAll(x=>x.Task.Cat!=filter);
                untimed[i].RemoveAll(x=>x.Cat!=filter);
            }
            Add(panel,FilterNotice(filter,"全周",week.Count,week.Values.Count(x=>x.Cat!=filter)));
        }
        var layout=Rows(0,0,-1);
        double[] widths={46,-1,-1,-1,-1,-1,-1,-1};
        var heads=G(widths);var floating=G(widths);var grid=G(widths);
        var hint=T("15 分钟",11,Sub);
        hint.ToolTip="双击空白处创建任务，拖动可框选时段。\n拖动任务可改期，拖动底边可调整预计时长。";
        hint.HorizontalAlignment=HorizontalAlignment.Center;Add(heads,hint);
        var gestures=new WeekGestures(this,grid,monday);
        var days=untimed.Any(list=>list.Count>0);
        if(days){
            var allDay=T("全天",12,Sub);allDay.HorizontalAlignment=HorizontalAlignment.Center;
            Add(floating,allDay);
        }
        const double rowHeight=WeekHourHeight;
        double timeY=now.TimeOfDay.TotalHours*rowHeight;
        grid.Height=24*rowHeight;grid.VerticalAlignment=VerticalAlignment.Top;
        for(int hr=0;hr<24;hr++){
            var t=T(HM(hr*60),12,Sub);t.Margin=Top(Math.Max(0,hr*rowHeight-8));
            t.HorizontalAlignment=HorizontalAlignment.Center;t.VerticalAlignment=VerticalAlignment.Top;Add(grid,t);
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
            var badge=Box(T(day.Day.ToString(),16,today?"#FFFFFF":Ink,true),today?Accent:"Transparent",14);
            badge.Width=badge.Height=27;((TextBlock)badge.Child).HorizontalAlignment=HorizontalAlignment.Center;
            var wd=T("周"+Week[i],13,today?Blue:Sub);
            var heading=Stack(Btn(H(wd,Space(4),badge),()=>{selected=day;view=0;Refresh();},"查看当天",today?Pale:"Transparent",1,5));
            if(hidden[i]>0){
                var reveal=Btn(T("隐藏 "+hidden[i]+" 项",11,Blue,true),ClearCategoryFilter,
                    day.ToString("M月d日")+" 有其他分类任务，点击显示全周所有分类",Pale,2,2);
                reveal.Margin=new Thickness(2,1,2,3);
                Add(heading,reveal);
            }
            Add(heads,heading,i+1);
            if(days){
                var box=Stack();box.Background=Brushes.Transparent;EnableDrop(box,day);
                foreach(var e in untimed[i])Add(box,Event(e,false));
                Add(floating,box,i+1);
            }
            foreach(var group in WeekGroups(slots[i])){
                int count=group.Max(s=>s.Lane)+1;
                int col=i+1;
                if(count==1)Add(grid,WeekLanes(group,count,gestures,col),col);
                else{
                    // Keep space for the colour rail, a short title and a usable resize grip.
                    const double laneWidth=62;
                    Add(grid,new CalendarLayout(size=>size.Width>=count*laneWidth?count:0,
                        n=>n==0?(UIElement)CrowdedWeekGroup(group):WeekLanes(group,n,gestures,col)),col);
                }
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
        var endLabel=T("24:00",12,Sub);endLabel.Margin=new Thickness(0,1,0,4);
        endLabel.HorizontalAlignment=HorizontalAlignment.Center;Add(endRow,endLabel);
        var edge=Add(endRow,new Border{Height=1,Background=B(Line),VerticalAlignment=VerticalAlignment.Top},1);
        Grid.SetColumnSpan(edge,7);
        var scroll=Scroll(Stack(grid,endRow));
        var untimedScroll=Scroll(floating);untimedScroll.MaxHeight=106;
        Action align=()=>{
            double gutter=Math.Max(0,scroll.ActualWidth-scroll.ViewportWidth);
            double own=Math.Max(0,untimedScroll.ActualWidth-untimedScroll.ViewportWidth);
            heads.Margin=new Thickness(0,0,gutter,0);
            floating.Margin=new Thickness(0,0,Math.Max(0,gutter-own),0);
        };
        untimedScroll.ScrollChanged+=delegate{align();};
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
            align();
        };
        Add(layout,Box(heads,Soft,6));
        if(days){
            var top=Box(untimedScroll);top.Padding=M(0,3);top.BorderBrush=B(Line);top.BorderThickness=new Thickness(0,0,0,1);
            Add(layout,top,0,1);
        }
        Add(layout,scroll,0,2);Add(panel,Box(layout,"Transparent",8,2,Line),0,1);return panel;
    }
    DateTime lastMonday;
    ScrollViewer weekScroll;
    Grid WeekLanes(List<WeekSlot> group,int count,WeekGestures gestures,int col){
        var lanes=G(Enumerable.Repeat(-1.0,count).ToArray());
        foreach(var slot in group){
            var card=Event(slot.Task,slot.Height>=39,slot,count>1);
            card.Height=slot.Height;card.Margin=Top(slot.Y);card.VerticalAlignment=VerticalAlignment.Top;
            Add(lanes,card,slot.Lane);
            gestures.AddCard(lanes,slot,card,col);
        }
        return lanes;
    }
    Button CrowdedWeekGroup(List<WeekSlot> group){
        double y=group[0].Y,height=group.Max(s=>s.Y+s.Height)-y;
        var tasks=group.Select(s=>s.Task).OrderByDescending(e=>e.Status==1).ToArray();
        bool compact=height<23;
        var title=T((tasks[0].Status==1?"▶ ":"")+tasks.Length+" 项 · 展开",compact?10:12,Blue,true);
        var preview=Stack(Pair(title,Icon("\uE70D",compact?8:10,Blue)));
        int rows=Math.Min(3,(int)Math.Floor((height-32)/17));
        foreach(var e in tasks.Take(rows)){
            var row=G(11,-1);row.Height=17;
            var dot=Dot(data.Cat(e.Cat).Color,6);dot.HorizontalAlignment=HorizontalAlignment.Left;
            var name=T(FocusTitle(e),11,e.Status==2?Sub:Ink);
            if(e.Status==2)name.TextDecorations=TextDecorations.Strikethrough;
            Add(row,dot);Add(row,name,1);Add(preview,row);
        }
        if(rows>0){preview.VerticalAlignment=VerticalAlignment.Top;preview.Margin=Top(5);}
        var face=Box(preview,Soft,6,0,compact?null:Line);face.Padding=new Thickness(5,0,2,0);
        var btn=Btn(face,null,"点击展开重叠任务，再选择要编辑的一项。","Transparent",2,compact?0:1);
        btn.Height=height;btn.Margin=Top(y);btn.VerticalAlignment=VerticalAlignment.Top;
        btn.VerticalContentAlignment=VerticalAlignment.Stretch;
        btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        btn.AllowDrop=true;
        System.Windows.Automation.AutomationProperties.SetName(btn,tasks.Length+" 项重叠任务，点击展开");
        btn.Click+=delegate{
            Dropdown(btn,tasks.Select(e=>Choice((e.Status==1?"▶ ":"")+WeekTime(e)+"   "+FocusTitle(e),
                ()=>Edit(e,Book.Date(e.Day),e.Cat),dot:data.Cat(e.Cat).Color,
                hint:e.Title+"\n"+TimeTip(e)+" · "+States[e.Status])).ToArray());
        };
        return btn;
    }
    Button Event(Entry e,bool tall,WeekSlot slot=null,bool narrow=false){
        var c=data.Cat(e.Cat);
        bool compact=slot!=null&&slot.Height<23;
        string prefix=slot!=null&&slot.Continuation?"续 · ":"";
        bool doneOnClock=narrow&&tall&&e.Status==2;
        string text=prefix+(e.Status==2&&!doneOnClock?"✓ ":e.Running!=0?"▶ ":"")+FocusTitle(e);
        bool small=narrow||slot==null&&text.Length>6;
        var title=T(text,compact?10:small?11:12,e.Status==2?Sub:Ink,!small);
        if(slot!=null&&tall){
            int lines=Math.Max(1,Math.Min(3,(int)((slot.Height-22)/16)));
            title.TextWrapping=TextWrapping.Wrap;title.LineHeight=16;title.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
            title.MaxHeight=lines*16;
        }
        string time=narrow?HM(slot.Continuation?0:WeekStart(e)):WeekTime(e);
        if(doneOnClock)time="✓ "+time;
        var clock=tall?new Viewbox{Child=T(time,11,Sub),StretchDirection=StretchDirection.DownOnly,
            HorizontalAlignment=HorizontalAlignment.Left}:null;
        // Blend against paper so hour grid lines never cut through the labels.
        var fill=Box(Stack(title,clock),Tint(c.Color,e.Status==2?"1C":"2C"),5);
        fill.Padding=M(small||compact?2:3,compact?0:3);
        var strip=Box(fill,Paper,5);
        strip.BorderBrush=B(c.Color);strip.BorderThickness=new Thickness(3,0,0,0);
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
