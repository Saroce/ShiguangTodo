using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
namespace Shiguang {
partial class App {
    Button NavItem(string glyph,string name,bool on,Action click,string tip=null,string count=null){
        var text=H(Icon(glyph,17,on?Blue:Sub),Space(13),T(name,15,on?Blue:Ink,on));
        var b=Btn(count==null?(UIElement)text:Pair(text,T(count,13,Blue,true)),click,
            tip,on?Pale:"Transparent",13,9);
        b.Height=42;b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Margin=M(0,2);
        return b;
    }
    void MainLayout(Grid outer,Grid content){
        var nav=Rows(0,0,0,-1,0,0);
        var title=H(Logo(),Space(9),T("拾光 Todo",19,Ink,true));Add(nav,title);
        var links=Stack(
            NavItem("\uE787","今天",page==0,()=>Open(0)),
            InboxLink(),NavItem("\uE8D1","计划",page==1,()=>Open(1)),
            HabitLink(),NavItem("\uE9D9","统计",page==2,()=>Open(2)));
        Add(nav,links,0,1);
        var label=T("便签分类",13,Sub,true);label.Margin=M(12);
        Add(nav,Stack(Rule(),Pair(label,I("\uE710",()=>CategoryForm(null),"新建分类")),Space(3)),0,2);
        var cats=Stack();
        foreach(var c in data.Categories){
            var id=c.Id;
            bool on=page!=HabitPage&&filter==id;
            var row=G(23,-1);
            var dot=Dot(c.Color,10);dot.HorizontalAlignment=HorizontalAlignment.Left;
            Add(row,dot);Add(row,T(c.Name,14,on?Blue:Ink,on),1);
            var b=Btn(row,()=>{
                filter=on?null:id;if(page==3||page==HabitPage)page=1;Refresh();
            },c.Name+" · 点击筛选，右键编辑",on?Pale:"Transparent",12,9);
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            b.MouseRightButtonUp+=delegate{CategoryForm(c);};
            bool pinned=data.Pins.Contains(id);
            Add(cats,Pair(b,I(pinned?"\uE77A":"\uE718",()=>{
                if(data.Pins.Contains(id)){HideWidget(id);Refresh();}else Pin(id);
            },pinned?"收起独立便签":"贴到桌面",pinned?Blue:Sub)));
        }
        Add(nav,Scroll(cats),0,3);
        var sea=Coast();sea.MaxHeight=122;Add(nav,sea,0,4);
        var tools=NavItem("\uE90F","任务工具",false,null,"批量管理、常用模板、昨日未完成和回收站");
        tools.Click+=delegate{TaskTools(tools);};
        var back=I("\uE7A7",UndoChange,"撤销上一步  Ctrl+Z",Blue);back.IsEnabled=undo.Count>0;
        var mini=NavItem("\uE8A7","迷你专注",false,ShowMiniFocus,"打开迷你专注窗口");
        var prefs=NavItem("\uE713","设置",page==3,()=>Open(3));
        Add(nav,Stack(Pair(tools,back),mini,prefs),0,5);
        Add(outer,Box(nav,Rail));Add(outer,content,1);
        // Change margins at a breakpoint without rebuilding a live editor or resetting scroll.
        Action<double,double> size=(width,height)=>{
            bool compact=width<1060,shortView=height<685;
            double x=compact?9:13;
            outer.ColumnDefinitions[0].Width=new GridLength(compact?158:199);
            nav.Margin=new Thickness(x,shortView?16:26,x,shortView?8:13);
            title.Margin=new Thickness(compact?3:10,0,0,shortView?13:21);
            sea.Visibility=shortView?Visibility.Collapsed:Visibility.Visible;
            foreach(Button b in links.Children)b.Height=shortView?36:42;
            foreach(var b in new[]{tools,mini,prefs}){
                b.Height=shortView?34:38;b.Padding=M(compact?9:13,6);
            }
            content.Margin=M(compact?16:32,shortView?15:24);
        };
        size(main.ActualWidth,main.ActualHeight);
        outer.SizeChanged+=(s,e)=>size(e.NewSize.Width,e.NewSize.Height);
    }
    void PaintMain(){
        dayInput=null;
        inboxInput=null;
        if(page!=InboxPage)inboxScroll=null;
        if(page!=HabitPage)habitScroll=null;
        if(searchDelay!=null){searchDelay.Stop();searchDelay=null;}
        searchGeneration++;
        if(page!=1||view!=1)weekScroll=null;
        ApplyTheme();
        var outer=G(199,-1);main.Background=B(Paper);main.Content=outer;
        var content=Rows(0,0,-1);MainLayout(outer,content);
        var actions=H();
        if(page==1){
            var group=H();
            string[] modes={"日","周","月","列表"};
            for(int j=0;j<modes.Length;j++){int n=j;Add(group,Small(" "+modes[n]+" ",()=>{weekScroll=null;view=n;Refresh();},view==j));}
            Add(actions,Box(group,Paper,9,2,Line));Add(actions,Space(14));
        }
        if(page<2){
            Add(actions,FocusButton(false));Add(actions,Space(8));
            Add(actions,Primary("＋ 新建任务",()=>Edit(null,selected,filter)));
        }
        if(page==InboxPage){
            Add(actions,Small("批量整理",()=>BatchForm(null),true));Add(actions,Space(10));
            Add(actions,Primary("＋ 新建任务",()=>Edit(null,DateTime.Today,filter,inbox:true)));
        }
        if(page==2){
            var group=H();string[] names={"今日","本周","本月","自定义"};
            for(int j=0;j<4;j++){int n=j;Add(group,Small(names[n],()=>{period=n;selected=DateTime.Today;Refresh();},period==n));}
            Add(actions,Box(group,Paper,9,2,Line));
        }
        if(page==HabitPage)Add(actions,Primary("＋ 新建习惯",()=>EditHabit()));
        var heading=T(new[]{selected==DateTime.Today?"今日计划":"当日计划","我的计划","时间统计","设置","收件箱","习惯"}[page],25,Ink,true);
        var titleBar=H(heading);
        if(page==0){
            Add(titleBar,Space(14));
            Add(titleBar,I("\uE76B",()=>Step(0,-1),"前一天"));
            Add(titleBar,T(selected.ToString(selected.Year==DateTime.Today.Year?"M月d日   ddd":"yyyy年M月d日   ddd"),15,Sub));
            Add(titleBar,I("\uE76C",()=>Step(0,1),"后一天"));
            if(selected!=DateTime.Today)Add(titleBar,Small("今天",()=>SelectDay(DateTime.Today),true));
        }
        var head=Stack(Pair(titleBar,actions));
        Add(content,head);
        if(saveError!=null)Add(head,Small("更改尚未保存 · 点击重试或另存副本",()=>ShowSaveError(false),true));
        if(newerEmergency)Add(head,Small("发现较新的应急备份 · 打开备份管理核对",()=>{newerEmergency=false;BackupManager();Refresh();},true));
        if(page!=3&&quickHotkey!=null&&quickHotkey.Error!=null)
            Add(head,Small("全局快捷键异常 · 在设置中查看",()=>Open(3),true));
        var active=data.ActiveTask();
        bool searching=page==1&&view==3;
        if(active!=null&&!searching&&page<3){
            bool onDay=(page==0||page==1&&view==0)&&active.Day==Book.Key(selected);
            var slot=active.Running==0?Book.Date(active.Day):TimerStart(active);
            bool onWeek=page==1&&view==1&&Book.Monday(slot)==Book.Monday(selected);
            if(active.Inbox||(filter!=null&&active.Cat!=filter)||(!onDay&&!onWeek))Add(head,ActiveStrip(active,false));
        }
        if(page==3){content.MaxWidth=1000;Add(content,Settings(),0,2);return;}
        settingsScroll=null;
        if(page==HabitPage){Add(content,HabitPanel(),0,2);return;}
        var categoryName=T(filter==null?"全部分类":data.Cat(filter).Name,14,filter==null?Ink:Blue,filter!=null);
        categoryName.MaxWidth=112;
        var categories=Btn(H(categoryName,Space(16),Icon("\uE70D",12,Sub)),null,"选择分类",filter==null?Paper:Pale,13,7);
        categories.BorderThickness=new Thickness(1);categories.BorderBrush=B(filter==null?Line:Blue);
        categories.Click+=delegate{
            var choices=data.Categories.Select(c=>Choice(c.Name,()=>{filter=c.Id;Refresh();},selected:filter==c.Id,dot:c.Color)).ToList();
            choices.Insert(0,Choice("全部分类",ClearCategoryFilter,"\uE8A9",filter==null));Dropdown(categories,choices.ToArray());
        };
        if(page==InboxPage){
            var bar=Pair(T("先记下来，确定时间后再排期。",14,Sub),categories);bar.Margin=M(0,12);
            Add(content,bar,0,1);Add(content,InboxPanel(),0,2);return;
        }
        if(page==0){
            Add(content,DayPanel(categories),0,2);return;
        }
        var dateBar=H();
        int mode=page==1?view:period;
        DateTime first,end;Range(mode,out first,out end);
        if(page==1&&mode==3){
            Add(content,SearchPanel(dateBar),0,2);
        }else if(mode==3){
            var a=new DatePicker{SelectedDate=draftStart??first,Width=142,DisplayDateStart=new DateTime(1902,1,1),DisplayDateEnd=new DateTime(2099,12,31)};
            var b=new DatePicker{SelectedDate=draftEnd??end,Width=142,DisplayDateStart=new DateTime(1902,1,1),DisplayDateEnd=new DateTime(2099,12,31)};
            a.SelectedDateChanged+=delegate{draftStart=a.SelectedDate;};
            b.SelectedDateChanged+=delegate{draftEnd=b.SelectedDate;};
            Add(dateBar,H(a,T("  至  "),b,Space(10),Small("查询",()=>{
                if(a.SelectedDate==null||b.SelectedDate==null||a.SelectedDate>b.SelectedDate||(b.SelectedDate-a.SelectedDate).Value.TotalDays>730){
                    Notice("检查日期范围","开始日期不能晚于结束日期，查询范围最多为 730 天。");return;
                }
                from=a.SelectedDate.Value;until=b.SelectedDate.Value;draftStart=draftEnd=null;Refresh();
            },true)));
        }else{
            string title=mode==0?selected.ToString("yyyy年M月d日  dddd"):mode==2?selected.ToString("yyyy年M月"):first.ToString("yyyy年M月d日")+" – "+end.ToString(first.Year==end.Year?"M月d日":"yyyy年M月d日");
            Add(dateBar,I("\uE76B",()=>Step(mode,-1),mode==0?"前一天":"上一段"));Add(dateBar,T(" "+title+" ",17,Ink,true));
            Add(dateBar,I("\uE76C",()=>Step(mode,1),mode==0?"后一天":"下一段"));Add(dateBar,Small("今天",()=>{weekScroll=null;SelectDay(DateTime.Today);},true));
        }
        UIElement controls=categories;
        if(page==2){
            var export=Btn(H(Icon("\uEDE1",15,Blue),Space(6),T("导出 CSV",13,Blue,true)),
                Export,"导出所选日期范围内的明细  "+Book.Key(first)+" 至 "+Book.Key(end));
            controls=H(categories,Space(9),export);
        }
        var header=Pair(dateBar,controls);header.Margin=M(0,filter==null?13:9);
        // Reserve the TaskDate picker's height in every statistics range.
        if(page==2)header.MinHeight=38;
        var headings=Stack(header);Add(content,headings,0,1);
        if(page==2){Add(content,Stats(first,end),0,2);return;}
        if(mode==0){Add(content,DayPanel(null),0,2);return;}
        if(mode==3)return;
        if(mode==1)Add(content,WeekGrid(first,DateTime.Now),0,2);
        else {
            if(filter!=null)Add(headings,MonthFilterNotice(first,end));
            var month=Rows(-1,0);Add(month,Calendar(true,filter));
            Add(month,Pair(T(selected.ToString("M月d日")+"  ·  "+data.ForDay(selected,filter).Count(t=>t.Status!=3)+" 项安排",14,Sub),
                Small("查看当日计划  ›",()=>{view=0;Refresh();},true)),0,1);Add(content,month,0,2);
        }
    }
    FrameworkElement DayPanel(Button categories){
        var list=data.ForDay(selected,filter).ToList();
        var now=DateTime.Now;
        var report=new Report(data,selected,selected,filter,now);
        var actual=T(SpanText(report.Total),14,Ink,true);
        var active=data.ActiveTask();
        string key=Book.Key(selected);
        if(active!=null&&active.Running!=0&&selected==now.Date&&(filter==null||filter==active.Cat)){
            // The date change handler repaints at midnight. Only the current run can add time today.
            long baseline=report.Total-active.Elapsed(now);
            Action<DateTime> update=at=>{
                string text=SpanText(Math.Max(0,baseline+active.Elapsed(at)));
                if(actual.Text!=text)actual.Text=text;
            };
            actual.Loaded+=delegate{clockTick+=update;};
            actual.Unloaded+=delegate{clockTick-=update;};
        }
        var bar=Bar((double)report.Done/Math.Max(1,report.Count),Accent,5);bar.Width=92;
        var summary=H(T("已完成  ",14,Sub),T(report.Done+" / "+report.Count,15,Ink,true),
            Space(13),bar,Space(22),T("计划  ",14,Sub),T(SpanText(report.Planned*60L),14,Ink,true),
            Space(21),T("实际  ",14,Sub),actual);
        var fit=new Viewbox{Child=summary,HorizontalAlignment=HorizontalAlignment.Left,StretchDirection=StretchDirection.DownOnly};
        var fold=Small(data.Fold?"展开已完成":"折叠已完成",()=>{data.Fold=!data.Fold;Changed();});
        fold.ToolTip="同时影响日视图和桌面便签中的已完成、已取消任务";
        var row=Pair(fit,H(Space(8),fold,categories==null?null:Space(6),categories));
        row.Margin=categories==null?new Thickness(0,0,0,12):M(0,15);
        var head=Stack(row);if(filter!=null)Add(head,DayFilterNotice(filter));
        var body=Rows(0,-1,0);Add(body,head);
        string group=key+"|"+filter;
        double offset=dayScroll!=null&&Equals(dayScroll.Tag,group)&&focusTask==null?dayScroll.VerticalOffset:0;
        if(list.Count==0){
            dayScroll=null;
            var empty=EmptyView("\uE787",filter==null?"这一天还没有安排":"当前分类暂无安排",
                "可以在下方快速添加，也可以先把想法放进收件箱。","打开收件箱",OpenInbox);
            Add(body,empty,0,1);
        }else{
            dayScroll=Scroll(Tasks(list,true,now,filtered:filter!=null));dayScroll.Tag=group;
            dayScroll.ScrollToVerticalOffset(offset);Add(body,dayScroll,0,1);
        }
        Add(body,DayQuickInput(selected,filter,"main|"+group),0,2);
        return body;
    }
    string phrase="";
    ScrollViewer dayScroll;
    int searchState;
    void Range(int mode,out DateTime a,out DateTime b){
        a=b=selected;
        if(mode==1){a=Book.Monday(selected);b=a.AddDays(6);}
        if(mode==2){a=new DateTime(selected.Year,selected.Month,1);b=a.AddMonths(1).AddDays(-1);}
        if(mode==3){a=from;b=until;}
    }
    void Step(int mode,int step){SelectDay(mode==2?selected.AddMonths(step):selected.AddDays(mode==1?step*7:step));}
}
}
