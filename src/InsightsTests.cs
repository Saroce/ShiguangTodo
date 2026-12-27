using System;
using System.Linq;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    void CheckInsights(){
        var original=data;var oldFilter=filter;var oldSelected=selected;int oldPeriod=period,oldPage=insightPage,oldYear=heatYear;
        var oldDate=insightDate;var oldWeek=reviewWeek;
        try{
            data=Book.New();ApplyTheme();filter=null;
            var today=new DateTime(2028,3,1);var yday=today.AddDays(-1);var work=data.Categories[0].Id;
            Func<int,int,string,Entry> sample=(days,minutes,cat)=>{
                var day=Book.Key(today.AddDays(days));
                var t=new Entry{Title="项目复盘",Day=day,Original=day,Status=2,Estimate=30,Cat=cat,DoneAt=day+"T10:00:00"};
                t.Seconds[day]=minutes*60L;data.Items.Add(t);return t;
            };
            var one=sample(-1,40,work);one.Seconds[one.Day]=1200;one.Seconds[Book.Key(today)]=1200;
            var two=sample(-2,10,work);two.DoneAt=null;
            var cancel=sample(0,25,work);cancel.Status=3;
            var other=sample(0,50,data.Categories[1].Id);
            var manual=sample(0,20,work);manual.Estimate=0;manual.DoneAt=one.DoneAt;
            DateTime end;
            Assert(CompletionStreak(data,work,today,out end)==2&&end==yday&&CompletionStreak(data,null,today,out end)==3&&end==today,
                "streak respects category, completion date, duplicate completions, legacy dates and leap day");
            Assert(CompletionStreak(data,null,today.AddDays(2),out end)==0,"an empty yesterday breaks a streak");
            filter=work;
            var report=new Report(data,Book.Monday(today),today,work,today);
            var over=OvertimeTasks(report).Single();
            Assert(over.Over==1&&over.Seen==2&&over.Excess==600&&report.Planned==60&&report.Total==5700,
                "plan comparison groups completed timed plans, skips cancellation and zero estimates, counts all actual seconds");
            var lines=ExportRows(today,today,today).ToList();
            Assert(lines.All(s=>s.Split(',').Length==12)&&lines.Count(s=>s.EndsWith(",是"))==1&&
                lines.Any(s=>s.StartsWith("用时,")&&s.Contains(one.Id)&&s.Contains(",1200,"))&&
                lines.Any(s=>s.StartsWith("计划,")&&s.Contains(cancel.Id)&&s.EndsWith(",否"))&&!lines.Any(s=>s.Contains(other.Id)),
                "CSV IDs link overnight entries and distinguish counted plans from cancellations and time rows");
            Assert(HeatLevel(0)==0&&HeatLevel(1)==1&&HeatLevel(1800)==2&&HeatLevel(3600)==3&&HeatLevel(7200)==4,
                "year grid duration levels");
            filter=null;selected=today;period=1;
            for(int i=4;i<=56;i++)if(i%4!=0)sample(-i,10+(i*13)%140,data.Categories[i%3].Id);
            insightPage=0;
            var month=StatsBody(today.AddDays(-30),today,today);
            Shot(month,"insights-month",670,600);
            var ticks=ChildrenOf<Canvas>(month).Single().Children.OfType<TextBlock>()
                .Where(t=>t.Visibility==System.Windows.Visibility.Visible).ToArray();
            Assert(ticks.Length>=5&&ticks.All(t=>t.ActualWidth>=t.DesiredSize.Width&&t.ActualWidth>12)&&
                ticks.Zip(ticks.Skip(1),(a,b)=>Canvas.GetLeft(a)+a.ActualWidth<Canvas.GetLeft(b)).All(clear=>clear),
                "compact monthly chart shows complete, separate date labels");
            for(int i=1;i<=3;i++){
                insightPage=i;data.Dark=i==2;ApplyTheme();
                var body=StatsBody(Book.Monday(today),Book.Monday(today).AddDays(6),today);
                Shot(body,"insights-"+i,i==2?960:620,620);
                if(i==2)Assert(ChildrenOf<TextBlock>(body).Any(x=>x.Text=="较上周")&&reviewWeek==Book.Monday(today),
                    "weekly comparison anchors to Monday in the selected week");
                if(i==3)Assert(ChildrenOf<Border>(body).Count(b=>b.Tag is DateTime)==366&&
                    ChildrenOf<Border>(body).Any(b=>b.Tag is DateTime&&(DateTime)b.Tag==yday),
                    "annual heatmap contains all calendar days including February 29");
            }
        }finally{
            data=original;filter=oldFilter;selected=oldSelected;period=oldPeriod;insightPage=oldPage;
            heatYear=oldYear;insightDate=oldDate;reviewWeek=oldWeek;ApplyTheme();
        }
    }
}
}
