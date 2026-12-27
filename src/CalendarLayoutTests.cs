using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    void CalendarLayoutChecks(){
        var old=data;var category=filter;var day=selected;var scroll=weekScroll;var monday=lastMonday;
        try{
            data=Book.New();filter=null;weekScroll=null;
            selected=new DateTime(2026,8,10); // Monday in a six-row month.
            for(int i=0;i<5;i++)data.Items.Add(new Entry{Title="评审 "+i,Day=Book.Key(selected.AddDays(i<2?0:1)),
                Start=540,Estimate=120,Cat=data.Categories[i%3].Id});

            // Resize the same visual tree to catch stale summaries and duplicate cards.
            var frame=Box(WeekGrid(selected,selected.AddHours(10)));frame.FontSetup();
            Action<int,int> resize=(w,h)=>{
                frame.Measure(new Size(w,h));frame.Arrange(new Rect(0,0,w,h));frame.UpdateLayout();
            };
            Action<int,int,int> checkWeek=(width,cards,groups)=>{
                resize(width,480);
                var buttons=ChildrenOf<Button>(weekScroll).Where(b=>b.AllowDrop).ToArray();
                var titles=ChildrenOf<TextBlock>(weekScroll).Select(t=>t.Text).ToList();
                Assert(buttons.Length==cards+groups&&buttons.All(b=>b.ActualWidth>55)&&
                    titles.Count(s=>s.EndsWith("项 · 展开"))==groups&&data.Items.All(e=>titles.Count(s=>s==e.Title)==1),
                    "week resize keeps full-width overlap previews or individual tasks at "+width);
            };
            checkWeek(700,0,2);checkWeek(980,2,1);checkWeek(1490,5,0);checkWeek(700,0,2);

            frame.Child=Calendar(true,null);
            Action<int,int> checkMonth=(height,count)=>{
                resize(710,height);
                var cells=ChildrenOf<Button>(frame).Where(b=>b.AllowDrop).ToArray();
                var tuesday=cells.Single(b=>Convert.ToString(b.ToolTip).Contains("评审 4"));
                var rows=ChildrenOf<TextBlock>(tuesday).Where(t=>t.Visibility==Visibility.Visible).ToList();
                Assert(cells.Length==42&&rows.Count(t=>t.Text.StartsWith("评审 "))==count&&
                    rows.Any(t=>t.Text=="另有 2 项")==(count==1)&&
                    rows.All(t=>t.ActualHeight>0&&t.TranslatePoint(new Point(0,t.ActualHeight),tuesday).Y<=tuesday.ActualHeight+1),
                    "six-row month keeps all drop targets and fits complete task rows at "+height);
            };
            checkMonth(450,1);checkMonth(630,3);checkMonth(450,1);
        }finally{data=old;filter=category;selected=day;weekScroll=scroll;lastMonday=monday;}
    }
}
}
