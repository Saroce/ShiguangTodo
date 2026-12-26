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
        string query=phrase.Trim();
        return data.Items.Where(t=>(filter==null||filter==t.Cat)&&
            (searchState==0||searchState==t.Status+1||(searchState==5&&t.IsOverdue(now)))&&
            (query.Length==0||t.Title.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0||
             t.Note.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0))
            .OrderByDescending(t=>t.Day,StringComparer.Ordinal).ThenBy(t=>t.Start);
    }
    FrameworkElement SearchPanel(StackPanel dateBar){
        var input=Input(phrase,300);input.Width=175;input.Tag="搜索任务或备注";input.ToolTip="按标题和备注查询所有日期";
        var state=Combo(new[]{"全部状态","未开始","进行中","已完成","已取消","已逾期"},searchState);
        state.Width=115;MarkOptions(state,new[]{Sub,"#9BB0C7","#448FE6","#32B68B","#B5BAC3",Danger});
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
            var now=DateTime.Now;
            var found=SearchResults(now).ToList();
            int max=Math.Max(0,(found.Count-1)/100);
            searchPage=Math.Min(max,searchPage);
            var items=found.Skip(searchPage*100).Take(100).ToList();
            var active=data.ActiveTask();
            top.Children.Clear();paging.Children.Clear();
            if(active!=null&&!items.Contains(active))Add(top,ActiveStrip(active,false));
            var count=T("全部日期  ·  共 "+found.Count+" 项",13,Sub);
            if(max==0)Add(paging,count);
            else{
                var previous=Small("上一页",()=>{searchPage--;searchOffset=0;update();});
                var next=Small("下一页",()=>{searchPage++;searchOffset=0;update();});
                previous.IsEnabled=searchPage>0;next.IsEnabled=searchPage<max;
                Add(paging,Pair(count,H(previous,T((searchPage+1)+" / "+(max+1),13,Sub),next)));
            }
            var factories=new List<Func<FrameworkElement>>();
            foreach(var day in items.GroupBy(e=>e.Day)){
                var dt=Book.Date(day.Key);
                factories.Add(()=>{
                    var group=Pair(T(dt.ToString("yyyy年M月d日  dddd"),14,Ink,true),
                        Small("查看当天  ›",()=>{selected=dt;view=0;Refresh();}));
                    var box=Box(group,Pale,8,5);box.Margin=Top(10);return box;
                });
                foreach(var entry in day)factories.Add(()=>Tasks(new List<Entry>{entry},true,DateTime.Now,true,active));
            }
            if(found.Count==0)factories.Add(()=>Box(T("没有匹配的任务，试试其他关键词或筛选条件。",14,Sub),Soft,8,14));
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
        Add(dateBar,H(Icon("\uE721",16,Sub),Space(8),input,Space(10),state,Small("清空",()=>{
            input.Clear();state.SelectedIndex=0;update();
        })));
        update();return section;
    }
}
}
