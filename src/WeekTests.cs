using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Shiguang {
partial class App {
    void CheckWeekEnhancements(){
        var old=data;var previous=filter;
        try{
            data=Book.New();filter=null;
            var monday=new DateTime(2026,12,21,0,0,0,DateTimeKind.Local);
            var cat=data.Categories[0].Id;
            for(int i=0;i<8;i++)data.Items.Add(new Entry{Day=Book.Key(monday),Title="评审 "+(i+1),Start=540+30*i,Estimate=60,Cat=cat});
            var slots=WeekSlots(data,null,monday,monday);
            var group=WeekGroups(slots[0]).Single();
            Assert(group.Count==8&&group.All(x=>x.Lane<2)&&group.Select(x=>x.Lane).SequenceEqual(
                new[]{0,1,0,1,0,1,0,1}),"chained calendar overlaps reuse just two columns");
            var late=new Entry{Day=Book.Key(monday.AddDays(2)),Title="跨日计划",Cat=cat,Start=1410,Estimate=60};
            var actual=new Entry{Day=Book.Key(monday.AddDays(-2)),Title="跨周计时",Cat=cat,Start=-1,Estimate=55};
            var edge=new Entry{Day=Book.Key(monday.AddDays(4)),Title="到午夜结束",Cat=cat,Start=1400,Estimate=40};
            data.Items.AddRange(new[]{late,actual,edge});
            data.StartTimer(actual,monday.AddMinutes(-25));
            slots=WeekSlots(data,cat,monday,monday);
            var first=slots[0].Single(x=>x.Task==actual);
            Assert(first.Actual&&first.Continuation&&first.Y==0&&first.Height==30*WeekMinute&&actual.Day==Book.Key(monday.AddDays(-2)),
                "active timer crosses week boundary on actual dates without moving its plan");
            Assert(slots[2].Single().Continues&&slots[3].Single().Continuation&&slots[3].Single().Height==30*WeekMinute&&
                slots[4].Count==1&&slots[5].Count==0,"split overnight plans, no extra card when ending at midnight");
            data.SetStatus(actual,2,monday.AddMinutes(15));
            Assert(WeekSlots(data,null,monday,monday)[0].Single(s=>s.Task==actual).Height==Quarter*WeekMinute&&
                WeekSlots(data,data.Categories[1].Id,monday,monday).All(day=>day.Count==0),"completed overnight interval and category filter");
            Assert(WeekSnap(-1)==0&&WeekSnap(554*WeekMinute)==555&&WeekSnap(24*WeekHourHeight)==1425&&
                WeekSnap(24*WeekHourHeight,true)==1440,"week drag snaps to quarter hours and reserves 24:00 for endpoints");
            int begin,length;
            WeekSelection(609*WeekMinute,541*WeekMinute,out begin,out length);
            Assert(begin==540&&length==75,"dragging upward selects the same quarter-hour range");
            WeekSelection(1439*WeekMinute,1440*WeekMinute,out begin,out length);
            Assert(begin==1425&&length==15,"last quarter remains selectable");
            Assert(CanStretch(late)&&!CanStretch(actual)&&StretchDuration(late,WeekHourHeight/2)==90&&
                StretchDuration(late,-120)==15&&StretchDuration(late,1800)==1440,"resize protects logged tasks and clamps duration");
            for(int i=0;i<4;i++)data.Items.Add(new Entry{Day=Book.Key(monday.AddDays(1)),Title="讨论 "+(i+1),
                Start=610,Estimate=60,Cat=data.Categories[i%3].Id});
            weekScroll=null;
            var week=WeekGrid(monday,monday.AddHours(11));
            Shot(week,"week-overlap",960,620);
            var cards=ChildrenOf<Button>(weekScroll).Where(b=>Convert.ToString(b.ToolTip).StartsWith("评审 ")).ToList();
            Assert(cards.Count==8&&cards.All(b=>b.ActualWidth>55&&((Grid)VisualTreeHelper.GetParent(b)).ColumnDefinitions.Count==2),
                "overlap cards are laid out at half-day width");
            Assert(ChildrenOf<TextBlock>(weekScroll).Count(t=>t.Text=="4 项 · 展开")==1,"dense overlaps provide a single expandable task summary");
            var card=cards.First();
            var column=(Grid)VisualTreeHelper.GetParent(card);
            var grip=column.Children.OfType<Border>().First();
            var bottom=card.TranslatePoint(new Point(card.ActualWidth/2,card.ActualHeight-2),column);
            var target=VisualTreeHelper.HitTest(column,bottom).VisualHit;
            Assert(grip.IsHitTestVisible&&(target==grip||grip.IsAncestorOf(target)),"bottom-edge grip wins the visual hit test");
            var overlay=G(56,-1,-1,-1,-1,-1,-1,-1);
            var drag=new WeekGestures(this,overlay,monday);
            drag.Show(6,1425,45,1434*WeekMinute);
            var layers=overlay.Children.OfType<Border>().ToArray();
            Assert(layers.Length==3&&layers.All(x=>x.Visibility==Visibility.Visible&&!x.IsHitTestVisible)&&
                Grid.GetColumn(layers[0])==6&&Grid.GetColumn(layers[1])==7&&layers[0].Height==15*WeekMinute&&
                layers[1].Height==30*WeekMinute&&((TextBlock)((Viewbox)layers[2].Child).Child).Text=="23:45 – 次日 00:30",
                "drag preview spans midnight with non-interactive overlays and exact start/end");
            drag.Hide();
            Assert(layers.All(x=>x.Visibility==Visibility.Collapsed),"cancelling hides the drag preview");
        }finally{data=old;filter=previous;weekScroll=null;}
    }
}
}
