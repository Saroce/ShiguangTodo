using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    void FilterChecks(){
        var previous=data;var day=selected;var oldFilter=filter;var oldDeskFilter=deskFilter;
        int oldPage=page,oldView=view,oldState=searchState;var oldQuery=phrase;
        try{
            data=Book.New();selected=new DateTime(2026,12,21);page=1;
            var cat=data.Categories[0].Id;var other=data.Categories[1].Id;
            var key=Book.Key(selected);
            data.Items.AddRange(new[]{
                new Entry{Day=key,Cat=cat,Title="例会",Start=600,Status=2},
                new Entry{Day=key,Cat=other,Title="阅读资料",Start=1410,Estimate=60},
                new Entry{Day=key,Cat=other,Title="整理资料"},
                new Entry{Day=key,Cat=other,Title="取消的资料",Status=3},
                new Entry{Day="2026-11-30",Cat=other,Title="补录",Status=2,
                    StartedAt="2026-12-20T23:45:00",DoneAt="2026-12-21T00:15:00"}
            });
            Func<int,string,FrameworkElement> render=(mode,name)=>{
                view=mode;PaintMain();var ui=(FrameworkElement)main.Content;main.Content=null;
                Shot(ui,"filter-"+name,900,600);return ui;
            };
            filter=cat;
            var week=render(1,"week");
            var labels=ChildrenOf<TextBlock>(week).Select(t=>t.Text).ToList();
            Assert(labels.Any(s=>s.Contains("全周显示 1 / 4")&&s.Contains("隐藏 3 项"))&&
                labels.Contains("隐藏 3 项")&&labels.Contains("隐藏 1 项")&&!labels.Contains("整理资料"),
                "weekly filter counts each task once, split intervals per day, including a previous plan and all-day item");
            weekScroll.ScrollToVerticalOffset(105);Shot(week,"filter-scrolled",900,600);
            ChildrenOf<Button>(week).Single(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text=="隐藏 3 项")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            week=render(1,"all");
            Assert(filter==null&&Math.Abs(weekScroll.VerticalOffset-105)<2&&ChildrenOf<TextBlock>(week).Any(t=>t.Text=="整理资料"),
                "week column reveals other categories without resetting the timeline");
            filter=cat;data.Fold=true;
            var daily=render(0,"day");
            Assert(ChildrenOf<TextBlock>(daily).Any(t=>t.Text.Contains("当天显示 0 / 4")&&t.Text.Contains("隐藏 3 项")&&t.Text.Contains("折叠 1 项")),
                "day filter separates folded task from category exclusions");
            var month=render(2,"month");
            Assert(ChildrenOf<TextBlock>(month).Any(t=>t.Text.Contains("当月显示 1 / 3")&&t.Text.Contains("隐藏 2 项")),
                "month filter follows the displayed month and excludes cancellations");
            phrase="资料";searchState=1;
            var list=render(3,"list");
            Assert(ChildrenOf<TextBlock>(list).Any(t=>t.Text.Contains("搜索结果显示 0 / 2")&&t.Text.Contains("隐藏 2 项")),
                "empty list identifies hidden items matching both status and query");
            ChildrenOf<Button>(list).Single(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text=="显示全部分类")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(filter==null&&phrase=="资料"&&searchState==1&&SearchResults(DateTime.Now).Count()==2,
                "clearing the category preserves list query and status");
            filter=other;deskFilter=cat;
            data.Dark=true;data.Cat(cat).Name="有较长名称的测试分类";ApplyTheme();
            var widget=Todo(cat,"todo");Shot(widget,"filter-widget",306,280);
            var clear=ChildrenOf<Button>(widget).Single(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text=="全部分类");
            Assert(clear.TranslatePoint(new Point(clear.ActualWidth,0),widget).X<=widget.ActualWidth&&
                ChildrenOf<TextBlock>(widget).Any(t=>t.Text.Contains("0 / 4")&&t.Text.Contains("隐藏 3")),
                "compact filtered widget keeps counts and clear action accessible in dark mode");
            clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(deskFilter==null&&filter==other,"widget clears its own category independently");
        }finally{
            data=previous;selected=day;filter=oldFilter;deskFilter=oldDeskFilter;
            page=oldPage;view=oldView;searchState=oldState;phrase=oldQuery;
            if(searchDelay!=null)searchDelay.Stop();
            searchPage=0;searchOffset=0;searchCategory=null;
            scrollers.Clear();weekScroll=dayScroll=null;ApplyTheme();
        }
    }
}
}
