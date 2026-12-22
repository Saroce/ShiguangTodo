using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
namespace Shiguang {
partial class App {
    void PaintMain(){
        ApplyTheme();
        var outer=G(199,-1);main.Background=B(Paper);main.Content=outer;
        var nav=Rows(0,0,0,-1,0,0);nav.Margin=new Thickness(13,24,13,15);
        Add(nav,H(Space(9),Logo(),Space(9),T("拾光 Todo",19,Ink,true)));
        var links=Stack(Space(24));Add(nav,links,0,1);
        string[] titles={"今天","计划","统计","设置"},symbols={"\uE787","\uE8D1","\uE9D9","\uE713"};
        for(int i=0;i<4;i++){
            int n=i;
            var b=Btn(H(Icon(symbols[i],18,i==page?Blue:Sub),Space(13),T(titles[i],16,i==page?Blue:Ink,i==page)),()=>Open(n),null,i==page?Pale:"Transparent",14,11);
            b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Margin=M(0,2);
            if(i==3)Add(nav,b,0,5);else Add(links,b);
        }
        Add(nav,Stack(Rule(),Pair(T("  便签分类",13,Sub,true),I("\uE710",()=>CategoryForm(null),"新建分类"))),0,2);
        var cats=Stack();
        foreach(var c in data.Categories){
            var id=c.Id;
            var b=Btn(H(Dot(c.Color,11),Space(12),T(c.Name,14,filter==id?Blue:Ink)),()=>{filter=filter==id?null:id;if(page==3)page=1;Refresh();},"筛选此分类，右键编辑",filter==id?Pale:"Transparent",11,9);
            b.HorizontalContentAlignment=HorizontalAlignment.Left;b.MouseRightButtonUp+=delegate{CategoryForm(c);};
            Add(cats,Pair(b,I(data.Pins.Contains(id)?"\uE77A":"\uE718",()=>{if(data.Pins.Contains(id)){HideWidget(id);Refresh();}else Pin(id);},data.Pins.Contains(id)?"收起独立便签":"贴到桌面",data.Pins.Contains(id)?Blue:Sub)));
        }
        Add(nav,Scroll(cats),0,3);
        var sea=Coast();sea.Margin=M(-13);sea.MaxHeight=145;Add(nav,sea,0,4);
        Add(outer,Box(nav,data.Dark?"#1C2F44":"#EEF6FE"));
        var content=Rows(0,0,-1);content.Margin=new Thickness(26,22,26,22);Add(outer,content,1);
        var actions=H();
        if(page==1){
            var group=H();
            string[] modes={"日","周","月","列表"};
            for(int j=0;j<modes.Length;j++){int n=j;Add(group,Small(" "+modes[n]+" ",()=>{view=n;Refresh();},view==j));}
            Add(actions,Box(group,Paper,9,2,Line));Add(actions,Space(14));
        }
        if(page<2)Add(actions,Primary("＋ 新建任务",()=>Edit(null,selected,filter)));
        if(page==2){
            var group=H();string[] names={"今日","本周","本月","自定义"};
            for(int j=0;j<4;j++){int n=j;Add(group,Small(names[n],()=>{period=n;selected=DateTime.Today;Refresh();},period==n));}
            Add(actions,Box(group,Paper,9,2,Line));Add(actions,Space(10));Add(actions,I("\uE74E",Export,"导出 CSV 明细"));
        }
        Add(content,Pair(T(new[]{selected==DateTime.Today?"今日计划":"当日计划","我的计划","时间统计","设置"}[page],25,Ink,true),actions));
        if(page==3){content.MaxWidth=920;Add(content,Settings(),0,2);return;}
        var categories=Btn(H(T(filter==null?"全部分类":data.Cat(filter).Name,14),Space(22),Icon("\uE70D",12,Sub)),null,"选择分类",Paper,13,7);
        categories.BorderThickness=new Thickness(1);categories.BorderBrush=B(Line);
        categories.Click+=delegate{
            var choices=data.Categories.Select(c=>Choice(c.Name,()=>{filter=c.Id;Refresh();},selected:filter==c.Id,dot:c.Color)).ToList();
            choices.Insert(0,Choice("全部分类",()=>{filter=null;Refresh();},"\uE8A9",filter==null));Dropdown(categories,choices.ToArray());
        };
        var dateBar=H();
        int mode=page==0?0:page==1?view:period;
        DateTime first,end;Range(mode,out first,out end);
        if(page==1&&mode==3){
            var input=Input(phrase);input.Width=186;input.Tag="搜索任务或备注";input.ToolTip="按标题和备注查询所有日期";
            var state=Combo(new[]{"全部状态","未开始","进行中","已完成","已取消","已逾期"},searchState);
            state.Width=122;
            MarkOptions(state,new[]{Sub,"#9BB0C7","#448FE6","#32B68B","#B5BAC3",Danger});
            var match=Stack();var result=Scroll(match);
            int block=0;
            Action update=null;
            update=()=>{
                if(phrase!=input.Text||searchState!=state.SelectedIndex)block=0;
                phrase=input.Text;searchState=state.SelectedIndex;match.Children.Clear();
                var found=data.Items.Where(t=>(filter==null||filter==t.Cat)&&
                   (searchState==0||searchState==t.Status+1||(searchState==5&&t.Status<2&&Book.Date(t.Day)<DateTime.Today))&&
                   (t.Title+" "+t.Note).IndexOf(phrase.Trim(),StringComparison.CurrentCultureIgnoreCase)>=0)
                   .OrderByDescending(t=>t.Day).ThenBy(t=>t.Start).ToList();
                int maxBlock=Math.Max(0,(found.Count-1)/100);block=Math.Min(block,maxBlock);
                var count=T("全部日期  ·  共 "+found.Count+" 项",13,Sub);
                if(maxBlock==0)Add(match,count);
                else Add(match,Pair(count,H(Small("上一页",()=>{block=Math.Max(0,block-1);update();}),T((block+1)+" / "+(maxBlock+1),13,Sub),Small("下一页",()=>{block++;update();}))));
                foreach(var day in found.Skip(block*100).Take(100).GroupBy(e=>e.Day)){
                    var dt=Book.Date(day.Key);var groupHead=Pair(T(dt.ToString("yyyy年M月d日  dddd"),14,Ink,true),
                        Small("查看当天  ›",()=>{selected=dt;view=0;Refresh();}));
                    groupHead.Margin=Top(12);Add(match,Box(groupHead,Pale,8,5));
                    Add(match,Tasks(day.ToList(),true,true));
                }
                result.ScrollToTop();
            };
            input.TextChanged+=delegate{update();};state.SelectionChanged+=delegate{update();};
            Add(dateBar,H(Icon("\uE721",16,Sub),Space(8),input,Space(10),state,Small("清空",()=>{input.Clear();state.SelectedIndex=0;})));
            update();Add(content,result,0,2);
        }else if(mode==3){
            var a=new DatePicker{SelectedDate=first,Width=147};
            var b=new DatePicker{SelectedDate=end,Width=147};
            Add(dateBar,H(a,T("  至  "),b,Space(10),Small("查询",()=>{
                if(a.SelectedDate==null||b.SelectedDate==null||a.SelectedDate>b.SelectedDate||(b.SelectedDate-a.SelectedDate).Value.TotalDays>730){
                    Notice("检查日期范围","开始日期不能晚于结束日期，查询范围最多为 730 天。");return;
                }
                from=a.SelectedDate.Value;until=b.SelectedDate.Value;Refresh();
            },true)));
        }else{
            string title=mode==0?selected.ToString("yyyy年M月d日  dddd"):mode==2?selected.ToString("yyyy年M月"):first.ToString("yyyy年M月d日")+" – "+end.ToString(first.Year==end.Year?"M月d日":"yyyy年M月d日");
            Add(dateBar,I("\uE76B",()=>Step(mode,-1),"上一段"));Add(dateBar,T(" "+title+" ",17,Ink,true));
            Add(dateBar,I("\uE76C",()=>Step(mode,1),"下一段"));Add(dateBar,Small("今天",()=>SelectDay(DateTime.Today),true));
        }
        var header=Pair(dateBar,categories);header.Margin=M(0,16);Add(content,header,0,1);
        if(page==2){Add(content,Stats(first,end),0,2);return;}
        if(mode==3)return;
        if(mode==0){
            var list=data.ForDay(selected,filter).ToList();
            var body=Rows(0,0,-1,0);
            var report=new Report(data,selected,selected,filter,DateTime.Now);
            Add(body,Box(Pair(T("完成 "+report.Done+" / "+report.Count+"     ·     计划 "+SpanText(report.Planned*60L)+"     ·     实际 "+SpanText(report.Total),14,Ink,true),
                Small(data.Fold?"展开已完成":"折叠已完成",()=>{data.Fold=!data.Fold;Changed();})),Pale,10,12));
            Add(body,Space(10),0,1);Add(body,Scroll(Tasks(list,true)),0,2);
            Add(body,Pair(T("桌面月历与便签可在设置中找回，关闭此窗口后仍会保留。",12,Sub),Small("＋ 添加任务",()=>Edit(null,selected,filter))),0,3);Add(content,body,0,2);
        }else if(mode==1)Add(content,WeekGrid(first),0,2);
        else {
            var month=Rows(-1,0);Add(month,Calendar(true,filter));
            Add(month,Pair(T(selected.ToString("M月d日")+"  ·  "+data.ForDay(selected,filter).Count()+" 项安排",14,Sub),
                Small("查看当日计划  ›",()=>{view=0;Refresh();},true)),0,1);Add(content,month,0,2);
        }
    }
    string phrase="";
    int searchState;
    void Range(int mode,out DateTime a,out DateTime b){
        a=b=selected;
        if(mode==1){a=Book.Monday(selected);b=a.AddDays(6);}
        if(mode==2){a=new DateTime(selected.Year,selected.Month,1);b=a.AddMonths(1).AddDays(-1);}
        if(mode==3){a=from;b=until;}
    }
    void Step(int mode,int step){SelectDay(mode==2?selected.AddMonths(step):selected.AddDays(mode==1?step*7:step));}
    FrameworkElement WeekGrid(DateTime monday){
        var all=Enumerable.Range(0,7).Select(i=>data.ForDay(monday.AddDays(i),filter).Where(x=>x.Status!=3).ToList()).ToArray();
        var layout=Rows(0,0,-1);
        double[] widths={56,-1,-1,-1,-1,-1,-1,-1};
        var heads=G(widths);var floating=G(widths);var grid=G(widths);
        var days=all.Any(list=>list.Any(e=>e.Start<0));
        if(days)Add(floating,T("全天",12,Sub));
        const double rowHeight=54;
        grid.Height=24*rowHeight;grid.VerticalAlignment=VerticalAlignment.Top;
        for(int hr=0;hr<24;hr++){
            int hour=hr;
            var t=T(HM(hr*60),12,Sub);t.Margin=Top(hr*rowHeight+1);t.VerticalAlignment=VerticalAlignment.Top;Add(grid,t);
            for(int i=0;i<7;i++){
                DateTime d=monday.AddDays(i);
                var cell=Box(null,d==DateTime.Today?Tint("#6DAFEF","14"):"Transparent");cell.BorderBrush=B(Line);
                cell.BorderThickness=new Thickness(1,1,0,0);cell.Margin=Top(hr*rowHeight);cell.Height=rowHeight;cell.VerticalAlignment=VerticalAlignment.Top;
                cell.ToolTip="双击添加 "+HM(hr*60)+" 的任务";
                cell.MouseLeftButtonDown+=(s,a)=>{if(a.ClickCount==2)Edit(null,d,filter,hour*60);};
                EnableDrop(cell,d,hr);Add(grid,cell,i+1);
            }
        }
        for(int i=0;i<7;i++){
            DateTime day=monday.AddDays(i);bool today=day==DateTime.Today;
            var badge=Box(T(day.Day.ToString(),18,today?"#FFFFFF":Ink,true),today?Accent:"Transparent",18);
            badge.Width=badge.Height=34;((TextBlock)badge.Child).HorizontalAlignment=HorizontalAlignment.Center;
            var wd=T("周"+Week[i],13,today?Blue:Sub);wd.HorizontalAlignment=HorizontalAlignment.Center;
            Add(heads,Btn(Stack(wd,badge),()=>{selected=day;view=0;Refresh();},"查看当天",today?Pale:"Transparent",1,5),i+1);
            if(days){
                var untimed=Stack();EnableDrop(untimed,day);
                foreach(var e in all[i].Where(x=>x.Start<0))Add(untimed,Event(e,false));
                Add(floating,untimed,i+1);
            }
            var tasks=all[i].Where(e=>e.Start>=0).OrderBy(e=>e.Start).ToList();
            for(int j=0;j<tasks.Count;){
                int a=j,end=tasks[j].Start+Math.Max(45,tasks[j].Estimate);
                while(++j<tasks.Count&&tasks[j].Start<end)end=Math.Max(end,tasks[j].Start+Math.Max(45,tasks[j].Estimate));
                for(int k=a;k<j;k++){
                    var e=tasks[k];double y=e.Start/60.0*rowHeight;
                    double height=Math.Min(grid.Height-y,Math.Max(41,e.Estimate/60.0*rowHeight));
                    var lanes=G(Enumerable.Repeat(-1.0,j-a).ToArray());
                    lanes.Height=Math.Max(30,height);lanes.Margin=Top(Math.Min(y,grid.Height-lanes.Height));lanes.VerticalAlignment=VerticalAlignment.Top;
                    Add(lanes,Event(e,height>=44),k-a);Add(grid,lanes,i+1);
                }
            }
            double now=DateTime.Now.TimeOfDay.TotalHours;
            if(today){
                var indicator=Box(null,"#F2545F");indicator.Height=1.5;indicator.Margin=Top(now*rowHeight);
                indicator.VerticalAlignment=VerticalAlignment.Top;indicator.IsHitTestVisible=false;Add(grid,indicator,i+1);
            }
        }
        // 24:00 closes the last slot and is never a task start time.
        var endRow=G(widths);
        var endLabel=T("24:00",12,Sub);endLabel.Margin=new Thickness(0,1,0,4);Add(endRow,endLabel);
        var edge=Add(endRow,new Border{Height=1,Background=B(Line),VerticalAlignment=VerticalAlignment.Top},1);
        Grid.SetColumnSpan(edge,7);
        var scroll=Scroll(Stack(grid,endRow));if(lastMonday==monday)scroll.ScrollToVerticalOffset(weekOffset);
        else{weekOffset=0;lastMonday=monday;}
        scroll.ScrollChanged+=delegate{if(lastMonday==monday)weekOffset=scroll.VerticalOffset;};
        scroll.ScrollChanged+=delegate{if(scroll.ExtentHeight>0){double v=Math.Max(0,scroll.ActualWidth-scroll.ViewportWidth);heads.Margin=floating.Margin=new Thickness(0,0,v,0);}};
        Add(layout,heads);Add(layout,new ScrollViewer{Content=floating,MaxHeight=106,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},0,1);
        Add(layout,scroll,0,2);return Box(layout,"Transparent",8,2,Line);
    }
    DateTime lastMonday;
    double weekOffset;
    Button Event(Entry e,bool tall){
        var c=data.Cat(e.Cat);
        int end=e.Start+e.Estimate;
        string time=e.Start<0?"全天":HM(e.Start)+" – "+(end>1440?"次日 "+HM(end-1440):HM(end));
        var title=T((e.Status==2?"✓ ":e.Running!=0?"▶ ":"")+e.Title,13,e.Status==2?Sub:Ink,true);
        var strip=Box(Stack(title,tall?T(time,11,Sub):null),Tint(c.Color,"28"),5,4);
        strip.BorderBrush=B(c.Color);strip.BorderThickness=new Thickness(4,0,0,0);
        var b=Btn(strip,()=>Edit(e,Book.Date(e.Day),e.Cat),e.Title+"\n"+time+" · "+States[e.Status],"Transparent",2,1);
        b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.VerticalContentAlignment=VerticalAlignment.Stretch;
        b.MouseRightButtonUp+=delegate{StatusMenu(b,e);};EnableDrag(b,e);return b;
    }
}
}
