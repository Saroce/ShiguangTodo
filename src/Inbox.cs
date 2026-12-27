using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Shiguang {
partial class App {
    const int InboxPage=4,InboxPageSize=40;
    int inboxBlock;
    string inboxDraft="";
    DateTime? inboxScheduled;
    ScrollViewer inboxScroll;

    static string ScheduleLabel(Entry task){return task.Inbox?"收件箱":task.Day;}
    void OpenInbox(){
        filter=null;inboxBlock=0;inboxScroll=null;inboxScheduled=null;
        Open(InboxPage);
    }
    Button InboxLink(){
        bool on=page==InboxPage;
        int count=data.Items.Count(t=>t.Inbox&&t.Status<2);
        return NavItem("\uE715","收件箱",on,OpenInbox,"未排期的任务，待处理 "+count+" 项",
            count==0?null:count.ToString());
    }
    IEnumerable<Entry> InboxEntries(string cat){
        return data.Items.Where(t=>t.Inbox&&(cat==null||cat==t.Cat)).Reverse()
            .OrderBy(t=>t.Status>=2?2:t.Status==1?0:1);
    }
    FrameworkElement InboxPanel(){
        var panel=Rows(0,-1);
        var top=Stack();Add(panel,top);
        var all=InboxEntries(filter).ToList();
        int total=filter==null?all.Count:data.Items.Count(t=>t.Inbox);
        if(filter!=null)Add(top,FilterNotice(filter,"收件箱",total,total-all.Count));
        var box=Input(inboxDraft,120);
        box.Tag="记下一个想法，按回车放入收件箱";
        box.ToolTip="按原文保存，暂不分配日期。可在编辑器中设置标签和截止日期。";
        System.Windows.Automation.AutomationProperties.SetName(box,"快速添加到收件箱");
        var add=Primary("添加",()=>{
            if(String.IsNullOrWhiteSpace(box.Text))return;
            var entry=PlainQuickInput(box.Text,DateTime.Today,filter,true);
            inboxBlock=0;inboxScroll=null;inboxScheduled=null;inboxDraft="";
            focusTask=entry.Id;SaveQuickInput(entry);
            if(main.IsVisible&&page==InboxPage&&inboxInput!=null)inboxInput.Focus();
        });
        add.IsEnabled=!String.IsNullOrWhiteSpace(box.Text);
        box.TextChanged+=delegate{inboxDraft=box.Text;add.IsEnabled=!String.IsNullOrWhiteSpace(box.Text);};
        inboxInput=box;
        box.KeyDown+=(s,k)=>{
            if(k.Key==Key.Escape){box.Clear();k.Handled=true;}
            else if(k.Key==Key.Return){k.Handled=true;add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
        };
        add.Margin=new Thickness(8,0,0,0);
        Add(top,Pair(box,add));
        if(inboxScheduled.HasValue){
            var destination=inboxScheduled.Value;
            var notice=Pair(Small("已安排到 "+Book.Key(destination)+"，查看当天  ›",()=>{
                filter=null;selected=destination;page=1;view=0;Refresh();
            },true),I("\uE711",()=>{inboxScheduled=null;Refresh();},"收起排期提示"));
            notice.Margin=Top(7);Add(top,notice);
        }
        if(focusTask!=null){
            int pos=all.FindIndex(t=>t.Id==focusTask);
            if(pos>=0)inboxBlock=pos/InboxPageSize;
        }
        int max=Math.Max(0,(all.Count-1)/InboxPageSize);
        inboxBlock=Math.Min(inboxBlock,max);
        var count=T("待处理 "+all.Count(e=>e.Status<2)+" 项"+(filter==null?"   ·   共 "+all.Count+" 项":""),13,Sub);
        var actions=H();
        if(max>0){
            var prev=Small("上一页",()=>{inboxBlock--;Refresh();});prev.IsEnabled=inboxBlock>0;
            var next=Small("下一页",()=>{inboxBlock++;Refresh();});next.IsEnabled=inboxBlock<max;
            Add(actions,prev);Add(actions,T((inboxBlock+1)+" / "+(max+1),13,Sub));Add(actions,next);
        }
        var summary=Pair(count,actions);summary.Margin=M(0,10);if(all.Count>0)Add(top,summary);
        var tasks=all.Skip(inboxBlock*InboxPageSize).Take(InboxPageSize).ToList();
        var active=data.ActiveTask();
        if(active!=null&&!tasks.Contains(active))Add(top,ActiveStrip(active,false));
        if(tasks.Count==0){
            var mark=Box(Icon("\uE715",22,Blue),Pale,14,12);
            var heading=T(total==0?"收件箱是空的":"这个分类下没有未排期任务",16,Ink,true);
            var tip=T(total==0?"在上方输入想法，按回车保存。":"点击「显示全部分类」查看其他 "+total+" 项任务。",13,Sub);
            mark.HorizontalAlignment=heading.HorizontalAlignment=tip.HorizontalAlignment=HorizontalAlignment.Center;
            var empty=Stack(mark,Space(14),heading,Space(7),tip);
            empty.HorizontalAlignment=HorizontalAlignment.Center;empty.VerticalAlignment=VerticalAlignment.Center;
            Add(panel,empty,0,1);inboxScroll=null;
        }else{
            string group=filter+"|"+inboxBlock;
            double offset=inboxScroll!=null&&Equals(inboxScroll.Tag,group)&&focusTask==null?inboxScroll.VerticalOffset:0;
            inboxScroll=Scroll(Tasks(tasks,true,DateTime.Now,true,active));
            inboxScroll.Tag=group;inboxScroll.ScrollToVerticalOffset(offset);Add(panel,inboxScroll,0,1);
        }
        return panel;
    }
    TextBox inboxInput;
    static string DueCaption(Entry task,DateTime now){
        if(task.DueDay==null)return "";
        var due=Book.Date(task.DueDay);
        if(task.Status<2){
            int days=(due-now.Date).Days;
            if(days<0)return "已超期 "+(-days)+" 天";
            if(days==0)return "今天截止";
            if(days==1)return "明天截止";
        }
        return due.ToString(due.Year==now.Year?"M/d":"yyyy/M/d")+" 截止";
    }
    FrameworkElement TaskDetails(Entry e,DateTime now,bool full){
        var due=DueCaption(e,now);
        var progress=SubtaskProgress(e);
        string tags=String.Join("  ",e.Tags.Select(t=>"#"+t));
        if(due==""&&progress==""&&tags=="")return null;
        bool late=e.Status<2&&e.DueDay!=null&&String.CompareOrdinal(e.DueDay,Book.Key(now))<0;
        var text=String.Join("   ·   ",new[]{due,progress,tags}.Where(s=>s.Length>0));
        var detail=T(text,12,late?Danger:full?Blue:Sub);
        detail.ToolTip=(e.DueDay==null?"":"截止日期 "+e.DueDay+"\n")+text;
        return detail;
    }
}
}
