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
        if(searchDelay!=null){searchDelay.Stop();searchDelay=null;}
        searchGeneration++;
        if(page!=1||view!=1)weekScroll=null;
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
        var left=Rows(-1,0);Add(left,Scroll(cats));
        var tools=Small("任务工具   ···",null,true);
        tools.ToolTip="批量管理、常用模板、昨日未完成和回收站";
        tools.Click+=delegate{TaskTools(tools);};
        var back=I("\uE7A7",UndoChange,"撤销上一步  Ctrl+Z",Blue);back.IsEnabled=undo.Count>0;
        Add(left,Pair(tools,back),0,1);Add(nav,left,0,3);
        var sea=Coast();sea.Margin=M(-13);sea.MaxHeight=145;Add(nav,sea,0,4);
        Add(outer,Box(nav,data.Dark?"#1C2F44":"#EEF6FE"));
        var content=Rows(0,0,-1);content.Margin=new Thickness(26,22,26,22);Add(outer,content,1);
        var actions=H();
        if(page==1){
            var group=H();
            string[] modes={"日","周","月","列表"};
            for(int j=0;j<modes.Length;j++){int n=j;Add(group,Small(" "+modes[n]+" ",()=>{weekScroll=null;view=n;Refresh();},view==j));}
            Add(actions,Box(group,Paper,9,2,Line));Add(actions,Space(14));
        }
        if(page<2)Add(actions,Primary("＋ 新建任务",()=>Edit(null,selected,filter)));
        if(page==2){
            var group=H();string[] names={"今日","本周","本月","自定义"};
            for(int j=0;j<4;j++){int n=j;Add(group,Small(names[n],()=>{period=n;selected=DateTime.Today;Refresh();},period==n));}
            Add(actions,Box(group,Paper,9,2,Line));Add(actions,Space(10));Add(actions,I("\uE74E",Export,"导出 CSV 明细"));
        }
        var head=Stack(Pair(T(new[]{selected==DateTime.Today?"今日计划":"当日计划","我的计划","时间统计","设置"}[page],25,Ink,true),actions));
        Add(content,head);
        if(saveError!=null)Add(head,Small("更改尚未保存 · 点击重试或另存副本",()=>ShowSaveError(false),true));
        if(newerEmergency)Add(head,Small("发现较新的应急备份 · 打开备份管理核对",()=>{newerEmergency=false;BackupManager();Refresh();},true));
        var active=data.ActiveTask();
        bool searching=page==1&&view==3;
        if(active!=null&&!searching&&page<3){
            bool onDay=(page==0||page==1&&view==0)&&active.Day==Book.Key(selected);
            var slot=active.Running==0?Book.Date(active.Day):TimerStart(active);
            bool onWeek=page==1&&view==1&&Book.Monday(slot)==Book.Monday(selected);
            if((filter!=null&&active.Cat!=filter)||(!onDay&&!onWeek))Add(head,ActiveStrip(active,false));
        }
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
            Add(dateBar,I("\uE76B",()=>Step(mode,-1),"上一段"));Add(dateBar,T(" "+title+" ",17,Ink,true));
            Add(dateBar,I("\uE76C",()=>Step(mode,1),"下一段"));Add(dateBar,Small("今天",()=>{weekScroll=null;SelectDay(DateTime.Today);},true));
        }
        var header=Pair(dateBar,categories);header.Margin=M(0,16);Add(content,header,0,1);
        if(page==2){Add(content,Stats(first,end),0,2);return;}
        if(mode==3)return;
        if(mode==0){
            var list=data.ForDay(selected,filter).ToList();
            var body=Rows(0,0,-1,0);
            var now=DateTime.Now;
            var report=new Report(data,selected,selected,filter,now);
            string prefix="完成 "+report.Done+" / "+report.Count+"     ·     计划 "+SpanText(report.Planned*60L)+"     ·     实际 ";
            var summary=T(prefix+SpanText(report.Total),14,Ink,true);
            if(active!=null&&active.Running!=0&&(filter==null||filter==active.Cat)){
                var key=Book.Key(selected);
                Func<DateTime,long> logged=at=>{long seconds;active.Snapshot(at).Seconds.TryGetValue(key,out seconds);return seconds;};
                long other=report.Total-logged(now);
                int minute=now.Minute;
                Action<DateTime> show=at=>{if(minute!=at.Minute){minute=at.Minute;summary.Text=prefix+SpanText(other+logged(at));}};
                summary.Loaded+=delegate{clockTick+=show;};
                summary.Unloaded+=delegate{clockTick-=show;};
            }
            Add(body,Box(Pair(summary,
                Small(data.Fold?"展开已完成":"折叠已完成",()=>{data.Fold=!data.Fold;Changed();})),Pale,10,12));
            Add(body,Space(10),0,1);
            string group=Book.Key(selected)+"|"+filter;
            double offset=dayScroll!=null&&Equals(dayScroll.Tag,group)&&focusTask==null?dayScroll.VerticalOffset:0;
            dayScroll=Scroll(Tasks(list,true,now));dayScroll.Tag=group;dayScroll.ScrollToVerticalOffset(offset);Add(body,dayScroll,0,2);
            Add(body,Pair(T("桌面月历与便签可在设置中找回，关闭此窗口后仍会保留。",12,Sub),Small("＋ 添加任务",()=>Edit(null,selected,filter))),0,3);Add(content,body,0,2);
        }else if(mode==1)Add(content,WeekGrid(first,DateTime.Now),0,2);
        else {
            var month=Rows(-1,0);Add(month,Calendar(true,filter));
            Add(month,Pair(T(selected.ToString("M月d日")+"  ·  "+data.ForDay(selected,filter).Count()+" 项安排",14,Sub),
                Small("查看当日计划  ›",()=>{view=0;Refresh();},true)),0,1);Add(content,month,0,2);
        }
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
