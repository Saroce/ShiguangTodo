using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Shiguang {
partial class App {
    // DoneAt is a local ISO timestamp. Legacy completed entries may only have a plan date.
    static int CompletionStreak(Book book,string category,DateTime today,out DateTime ending){
        var days=new HashSet<string>(StringComparer.Ordinal);
        foreach(var t in book.Items){
            if(t.Status!=2||(category!=null&&t.Cat!=category))continue;
            days.Add(t.DoneAt!=null&&t.DoneAt.Length>=10?t.DoneAt.Substring(0,10):t.Day);
        }
        ending=today.Date;
        if(!days.Contains(Book.Key(ending)))ending=ending.AddDays(-1);
        int count=0;
        while(days.Contains(Book.Key(ending.AddDays(-count))))count++;
        return count;
    }
    FrameworkElement StreakLabel(DateTime today){
        DateTime end;int streak=CompletionStreak(data,filter,today,out end);
        var text=T((streak>0&&end<today?"截至昨天  ·  ":"")+"连续完成 "+streak+" 天",13,Blue,true);
        var label=Box(H(Icon("\uE73E",13,Blue),Space(6),text),Pale,8);
        label.Padding=M(10,5);
        label.ToolTip="按当前分类统计，每天至少完成一项任务。今天尚未完成时，连续天数保留至昨天。\n按本地完成日期计算，缺少完成时间的旧记录按计划日计算。";
        return label;
    }

    TextBlock StatValue(string value,string color=null,bool bold=false){
        var label=T(value,13,color,bold);
        label.TextAlignment=TextAlignment.Right;label.ToolTip=value;
        return label;
    }
    static string TimeDifference(long delta){
        return delta==0?"持平":(delta>0?"+":"−")+SpanText(Math.Abs(delta));
    }
    string ReferenceColor {get{return data.Dark?"#667F9F":"#B8CCE1";}}
    FrameworkElement ComparisonTable(List<Category> cats,Dictionary<string,long> baseline,Report current,string left,string right){
        var body=Stack();
        Func<Grid> columns=()=>G(106,-1,97,97,105);
        var header=columns();
        Add(header,T("分类",13,Sub));Add(header,StatValue(left,Sub),2);Add(header,StatValue(right,Sub),3);
        Add(header,StatValue("变化",Sub),4);Add(body,header);
        long scale=Math.Max(1,cats.Max(c=>Math.Max(baseline[c.Id],current.ByCat(c.Id))));
        foreach(var c in cats){
            long a=baseline[c.Id],b=current.ByCat(c.Id);
            var row=columns();row.Margin=Top(12);
            var name=G(16,-1);var txt=T(c.Name,13);txt.ToolTip=c.Name;
            Add(name,Dot(c.Color,9));Add(name,txt,1);Add(row,name);
            var bars=Stack(Bar(a/(double)scale,ReferenceColor,5),Space(4),Bar(b/(double)scale,c.Color,5));
            bars.VerticalAlignment=VerticalAlignment.Center;bars.Margin=M(8);
            bars.ToolTip=left+"  "+SpanText(a)+"\n"+right+"  "+SpanText(b);
            Add(row,bars,1);Add(row,StatValue(SpanText(a),Sub),2);Add(row,StatValue(SpanText(b),Ink,true),3);
            Add(row,StatValue(TimeDifference(b-a),b==a?Sub:Blue),4);
            Add(body,row);
        }
        return body;
    }
    class Overtime {
        public string Title,Cat;
        public int Seen,Over;
        public long Excess;
    }
    static List<Overtime> OvertimeTasks(Report report){
        return report.Plans.Where(e=>e.Status==2&&e.Estimate>0&&e.Logged>0)
            .GroupBy(e=>new {e.Cat,e.Title})
            .Select(g=>new Overtime{Title=g.Key.Title,Cat=g.Key.Cat,Seen=g.Count(),
                Over=g.Count(e=>e.Logged>60L*e.Estimate),Excess=g.Sum(e=>Math.Max(0,e.Logged-60L*e.Estimate))})
            .Where(g=>g.Over>0).OrderByDescending(g=>g.Over).ThenByDescending(g=>g.Excess).Take(8).ToList();
    }
    FrameworkElement ComparePlans(Report r,List<Category> cats){
        var planned=cats.ToDictionary(c=>c.Id,c=>0L);
        foreach(var t in r.Plans)planned[t.Cat]+=60L*t.Estimate;
        var head=Pair(T("计划与实际",17,Ink,true),T("实际与计划相差  "+TimeDifference(r.Total-60L*r.Planned),14,Blue,true));
        var byCat=Stack(head,Space(12),ComparisonTable(cats,planned,r,"计划","实际"),Space(14),
            WrapText("计划按安排日期统计，排除取消项。实际按用时发生日期统计，跨午夜的记录会拆分。",12,Sub));
        var list=Stack(Pair(T("超出预计的任务",17,Ink,true),T("按超时次数排列  ·  最多 8 项",12,Sub)),Space(10));
        var names=OvertimeTasks(r);
        if(names.Count==0)Add(list,T("所选范围内还没有已记录的超时任务。",14,Sub));
        else{
            Func<Grid> columns=()=>G(-1,122,114,120);
            var row=columns();Add(row,T("任务",13,Sub));Add(row,T("分类",13,Sub),1);
            Add(row,StatValue("超时 / 完成",Sub),2);Add(row,StatValue("累计超时",Sub),3);Add(list,row);
            foreach(var item in names){
                var c=data.Cat(item.Cat);row=columns();row.Margin=Top(10);
                var title=T(item.Title,14,Ink,true);title.ToolTip=item.Title;title.Margin=new Thickness(0,0,10,0);Add(row,title);
                var cat=T(c.Name,13,Sub);cat.ToolTip=c.Name;Add(row,cat,1);
                Add(row,StatValue(item.Over+" / "+item.Seen),2);Add(row,StatValue("+"+SpanText(item.Excess),Blue,true),3);
                Add(list,row);
            }
        }
        Add(list,Space(14));Add(list,WrapText("只看计划日落在所选范围、已完成且有预计和用时的任务。同分类同名任务合并，按每项的完整用时判断是否超时。",12,Sub));
        return Stack(Box(byCat,Paper,12,16,Line),Space(14),Box(list,Paper,12,16,Line));
    }

    FrameworkElement InsightHeading(string title,string date,Action previous,Action next,string unit){
        var back=I("\uE76B",previous,"上一"+unit);back.IsEnabled=previous!=null;
        var forward=I("\uE76C",next,"下一"+unit);forward.IsEnabled=next!=null;
        return Pair(T(title,17,Ink,true),H(back,T(date,14,Ink,true),forward));
    }
    // The outer date range and CSV scope remain unchanged while browsing adjacent weeks.
    FrameworkElement WeeklyReview(List<Category> cats,DateTime now){
        var week=reviewWeek;var prior=week.AddDays(-7);var end=week.AddDays(6);
        var current=new Report(data,week,end,filter,now);
        var previous=new Report(data,prior,week.AddDays(-1),filter,now);
        var heading=InsightHeading("每周复盘",week.ToString("yyyy年M月d日")+" – "+end.ToString(week.Year==end.Year?"M月d日":"yyyy年M月d日"),
            week.Year>=1902?(Action)(()=>{reviewWeek=prior;RefreshStatistics(true);}):null,
            end.Year<2100?(Action)(()=>{reviewWeek=week.AddDays(7);RefreshStatistics(true);}):null,"周");
        var panel=Stack(heading,Space(10));
        Func<Grid> columns=()=>G(-1,-1,-1,-1,-1);
        var header=columns();var labels=new[]{"周次","实际投入","计划时间","已完成","完成率"};
        for(int i=0;i<labels.Length;i++)Add(header,i==0?T(labels[i],13,Sub):StatValue(labels[i],Sub),i);
        Add(panel,header);
        for(int j=0;j<2;j++){
            var report=j==0?current:previous;var first=j==0?week:prior;
            var row=columns();row.Margin=Top(10);
            var date=T((j==0?"本周":"上周")+"  "+first.ToString("M/d"),13,j==0?Ink:Sub,j==0);
            date.ToolTip=first.ToString("yyyy/M/d")+" – "+first.AddDays(6).ToString("yyyy/M/d");Add(row,date);
            var values=new[]{SpanText(report.Total),SpanText(report.Planned*60L),report.Done+"/"+report.Count,Pct(report.Done,report.Count)};
            for(int i=0;i<values.Length;i++)Add(row,StatValue(values[i],j==0?Ink:Sub,j==0),i+1);
            Add(panel,row);
        }
        var diff=columns();diff.Margin=Top(10);Add(diff,T("较上周",13,Blue,true));
        Add(diff,StatValue(TimeDifference(current.Total-previous.Total),Blue),1);
        Add(diff,StatValue(TimeDifference(60L*(current.Planned-previous.Planned)),Blue),2);
        var count=current.Done-previous.Done;
        Add(diff,StatValue(count==0?"持平":count.ToString("+0;-0")+" 项",Blue),3);
        string change="—";
        if(current.Count>0&&previous.Count>0){
            double points=Math.Round(100.0*current.Done/current.Count-100.0*previous.Done/previous.Count,1);
            change=points==0?"持平":points.ToString("+0.#;-0.#")+" 个百分点";
        }
        Add(diff,StatValue(change,Blue),4);Add(panel,diff);Add(panel,Space(14));
        string note=week<=now.Date&&end>=now.Date?"本周尚未结束，实际投入为截至目前的记录。":"每周从周一开始。";
        Add(panel,WrapText(note+"切换复盘周只更新下方复盘内容，上方指标和导出仍按所选日期范围。",12,Sub));
        var priorByCat=cats.ToDictionary(c=>c.Id,c=>previous.ByCat(c.Id));
        var byCat=Stack(T("各类投入变化",17,Ink,true),Space(12),ComparisonTable(cats,priorByCat,current,"上周","本周"));
        return Stack(Box(panel,Paper,12,16,Line),Space(14),Box(byCat,Paper,12,16,Line));
    }

    static int HeatLevel(long seconds){
        return seconds<=0?0:seconds<1800?1:seconds<3600?2:seconds<7200?3:4;
    }
    FrameworkElement AnnualHeatmap(DateTime now){
        var first=new DateTime(heatYear,1,1);var last=new DateTime(heatYear,12,31);
        var start=Book.Monday(first);int columns=(last-start).Days/7+1;
        var year=new Report(data,first,last,filter,now);
        var heading=InsightHeading("年度投入热力图",heatYear+" 年",
            heatYear>1902?(Action)(()=>{heatYear--;RefreshStatistics(true);}):null,
            heatYear<2099?(Action)(()=>{heatYear++;RefreshStatistics(true);}):null,"年");
        var colors=data.Dark?new[]{"#233B50","#225766","#257B7A","#31AA8C","#72DEB2"}:
                             new[]{"#EDF2F7","#C4ECDB","#82D7B6","#3DB78E","#168464"};
        var scale=H(T("无",12,Sub),Space(6));
        for(int i=0;i<colors.Length;i++){
            var square=Box(null,colors[i],2);square.Width=square.Height=11;
            square.ToolTip=new[]{"无用时","不足 30 分钟","30 分钟至不足 1 小时","1 小时至不足 2 小时","2 小时及以上"}[i];
            Add(scale,square);Add(scale,Space(3));
        }
        Add(scale,T("≥ 2 小时",12,Sub));
        var grid=G(Enumerable.Repeat(16.0,columns+1).ToArray());
        grid.ColumnDefinitions[0].Width=new GridLength(31);
        for(int i=0;i<8;i++)grid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(i==0?24:16)});
        for(int i=0;i<7;i+=2)Add(grid,T("周"+Week[i],12,Sub),0,i+1);
        for(int m=1;m<=12;m++){
            int col=1+(new DateTime(heatYear,m,1)-start).Days/7;
            var caption=Add(grid,T(m+"月",13,Sub),col);Grid.SetColumnSpan(caption,3);
        }
        var readout=T("",13,Blue,true);
        long peak=0;int days=0;var busiest=first;
        for(int i=0;i<year.Daily.Count;i++){
            var d=first.AddDays(i);int index=(d-start).Days;
            long value=year.Daily[Book.Key(d)].Values.Sum();
            if(value>0)days++;
            if(value>peak){peak=value;busiest=d;}
            var cell=Box(null,colors[HeatLevel(value)],2,0,d==now.Date?Blue:null);
            cell.Margin=new Thickness(1.3);cell.Tag=d;cell.Cursor=Cursors.Hand;
            string detail=d.ToString("M月d日")+"  周"+Week[index%7]+"    "+(value==0?"无用时":SpanText(value));
            cell.ToolTip=detail+"\n点击查看当天计划";
            cell.MouseEnter+=delegate{readout.Text=detail;};
            cell.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;selected=d;page=1;view=0;Refresh();};
            Add(grid,cell,1+index/7,1+index%7);
        }
        string defaultText=peak==0?"这一年还没有用时记录":"投入最多  "+busiest.ToString("M月d日")+"  ·  "+SpanText(peak);
        readout.Text=defaultText;grid.MouseLeave+=delegate{readout.Text=defaultText;};
        var summary=T("累计 "+SpanText(year.Total)+"    ·    投入 "+days+" 天"+(days==0?"":"    ·    投入日均 "+SpanText(year.Total/days)),14,Ink,true);
        var map=new Viewbox{Child=grid,MaxHeight=214,HorizontalAlignment=HorizontalAlignment.Stretch};
        var body=Stack(heading,Space(12),summary,Space(16),map,Space(14),Pair(readout,scale),Space(14),
            WrapText("悬停查看当日时长，点击色块打开当天计划。切换年份只更新热力图，上方指标和导出仍按所选日期范围。",12,Sub));
        return Box(body,Paper,12,16,Line);
    }
}
}
