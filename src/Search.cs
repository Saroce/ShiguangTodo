using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
namespace Shiguang {
partial class App {
    int searchPage,searchGeneration;
    string searchCategory;
    double searchOffset;
    DateTime? draftStart,draftEnd;
    DispatcherTimer searchDelay;
    // Delay constructing the WPF row until it enters the visible part of the list.
    sealed class SearchList : ListBox {
        public SearchList(){
            Background=Brushes.Transparent;BorderThickness=new Thickness(0);Padding=new Thickness(0);
            HorizontalContentAlignment=HorizontalAlignment.Stretch;
            ScrollViewer.SetHorizontalScrollBarVisibility(this,ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(this,ScrollBarVisibility.Auto);
            ScrollViewer.SetCanContentScroll(this,true);
            VirtualizingPanel.SetIsVirtualizing(this,true);
            VirtualizingPanel.SetVirtualizationMode(this,VirtualizationMode.Recycling);
            VirtualizingPanel.SetScrollUnit(this,ScrollUnit.Pixel);
            var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Stretch);
            var style=new Style(typeof(ListBoxItem));
            style.Setters.Add(new Setter(TemplateProperty,new ControlTemplate(typeof(ListBoxItem)){VisualTree=presenter}));
            style.Setters.Add(new Setter(FocusableProperty,false));
            ItemContainerStyle=style;
        }
        protected override void PrepareContainerForItemOverride(DependencyObject container,object item){
            base.PrepareContainerForItemOverride(container,item);
            var row=(ListBoxItem)container;
            row.Content=((Func<FrameworkElement>)item)();
        }
        protected override void ClearContainerForItemOverride(DependencyObject container,object item){
            ((ListBoxItem)container).Content=null;
            base.ClearContainerForItemOverride(container,item);
        }
        public ScrollViewer Scroller(){
            ApplyTemplate();
            return FindScroll(this);
        }
        static ScrollViewer FindScroll(DependencyObject o){
            if(o is ScrollViewer)return (ScrollViewer)o;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(o);i++){
                var found=FindScroll(VisualTreeHelper.GetChild(o,i));
                if(found!=null)return found;
            }
            return null;
        }
    }
    IEnumerable<Entry> SearchResults(DateTime now){
        int hidden;
        return SearchResults(now,out hidden);
    }
    IEnumerable<Entry> SearchResults(DateTime now,out int hidden){
        var conditions=CurrentSearch();
        var matches=data.Items.Where(conditions.Match(now));
        hidden=0;
        if(filter!=null){
            var candidates=matches.ToList();
            hidden=candidates.RemoveAll(t=>t.Cat!=filter);
            matches=candidates;
        }
        return matches.OrderByDescending(t=>t.Inbox).ThenByDescending(t=>t.Day,StringComparer.Ordinal).ThenBy(t=>t.Start);
    }
    FrameworkElement SearchPanel(StackPanel dateBar){
        var input=Input(phrase,300);input.Width=175;input.Tag="搜索任务或备注";
        input.ToolTip="搜索所有日期和收件箱中的任务标题与备注";
        var state=Combo(SmartList.States,searchState);
        state.ToolTip="计划已过期指计划日期早于今天、未完成且没有正在计时的任务。可在「筛选条件」中按截止日期筛选。";
        state.Width=136;MarkOptions(state,new[]{Sub,"#9BB0C7","#448FE6","#32B68B","#B5BAC3",Danger});
        var section=Rows(0,0,-1);
        var top=Stack();var paging=Stack();
        Add(section,top);Add(section,paging,0,1);
        var result=new SearchList();Add(section,result,0,2);
        int generation=++searchGeneration;
        if(searchCategory!=filter){searchCategory=filter;searchPage=0;searchOffset=0;}
        var delay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(180)};
        searchDelay=delay;
        Action update=null;
        update=()=>{
            delay.Stop();if(searchGeneration!=generation||page!=1||view!=3)return;
            int hidden;
            var found=SearchResults(DateTime.Now,out hidden).ToList();
            int max=Math.Max(0,(found.Count-1)/100);
            searchPage=Math.Min(max,searchPage);
            var items=found.Skip(searchPage*100).Take(100).ToList();
            var active=data.ActiveTask();
            top.Children.Clear();paging.Children.Clear();
            if(active!=null&&!items.Contains(active))Add(top,ActiveStrip(active,false));
            if(filter!=null)Add(top,FilterNotice(filter,"搜索结果",found.Count+hidden,hidden));
            Add(top,SmartToolbar(found.Count));
            if(max>0){
                var previous=Small("上一页",()=>{searchPage--;searchOffset=0;update();});
                var next=Small("下一页",()=>{searchPage++;searchOffset=0;update();});
                previous.IsEnabled=searchPage>0;next.IsEnabled=searchPage<max;
                var nav=H(previous,T((searchPage+1)+" / "+(max+1),13,Sub),next);
                nav.HorizontalAlignment=HorizontalAlignment.Right;Add(paging,nav);
            }
            var factories=new List<Func<FrameworkElement>>();
            foreach(var day in items.GroupBy(e=>e.Inbox?null:e.Day)){
                var dt=day.Key==null?DateTime.MinValue:Book.Date(day.Key);
                factories.Add(()=>{
                    if(day.Key==null){
                        var unscheduled=Box(T("收件箱  ·  未排期",14,Ink,true),Soft,8,9);
                        unscheduled.Margin=Top(10);return unscheduled;
                    }
                    var group=Pair(T(dt.ToString("yyyy年M月d日  dddd"),14,Ink,true),
                        Small("查看当天  ›",()=>{selected=dt;view=0;Refresh();}));
                    var box=Box(group,Soft,8);box.Padding=new Thickness(9,5,5,5);box.Margin=Top(10);return box;
                });
                foreach(var entry in day)factories.Add(()=>Tasks(new List<Entry>{entry},true,DateTime.Now,true,active));
            }
            if(found.Count==0){
                string empty=hidden>0?"当前分类没有匹配的任务。点击「显示全部分类」查看其他结果。":
                    data.Items.Count==0?"还没有任务。点击「新建任务」安排第一项计划。":
                    "没有匹配的任务。试试其他关键词，或清空筛选条件。";
                factories.Add(()=>{
                    var hint=WrapText(empty,14,Sub);hint.HorizontalAlignment=HorizontalAlignment.Center;
                    hint.Margin=Top(34);return hint;
                });
            }
            double offset=searchOffset;
            result.ItemsSource=factories;
            var scroller=result.Scroller();
            if(scroller!=null)scroller.ScrollToVerticalOffset(offset);
        };
        delay.Tick+=delegate{update();};
        result.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler((s,e)=>{
            if(generation==searchGeneration&&e.ViewportHeight>0&&e.OriginalSource==result.Scroller())searchOffset=e.VerticalOffset;
        }));
        input.TextChanged+=delegate{
            phrase=input.Text;searchPage=0;searchOffset=0;delay.Stop();delay.Start();
        };
        state.SelectionChanged+=delegate{searchState=state.SelectedIndex;searchPage=0;searchOffset=0;update();};
        var clear=Small("清空",()=>{ResetSearchFilters();Refresh();});
        clear.ToolTip="清空关键词、状态、分类、标签、计划日期和截止条件";
        System.Windows.Automation.AutomationProperties.SetName(clear,"清空全部筛选条件");
        Add(dateBar,H(Icon("\uE721",16,Sub),Space(8),input,Space(10),state,clear));
        update();return section;
    }
}
}
