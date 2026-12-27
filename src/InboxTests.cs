using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    void InboxChecks(){
        var saved=data;var savedDb=db;
        var today=DateTime.Today;var yesterday=today.AddDays(-1);
        int originalPage=page;var originalFilter=filter;var priorDay=selected;
        try{
            data=Book.New();filter=null;page=InboxPage;selected=today;
            db=new Database(Path.Combine(root,"inbox-"+Guid.NewGuid().ToString("N")));
            var cat=data.Categories[0].Id;
            var idea=PlainQuickInput("  准备周末活动  ",yesterday,cat,true);
            idea.DueDay=Book.Key(today.AddDays(1));idea.Tags.AddRange(new[]{"周末","准备"});
            SaveQuickInput(idea);
            Assert(idea.Inbox&&idea.Original==null&&idea.Title=="准备周末活动"&&
                !idea.IsOverdue(today)&&!Yesterday().Any()&&!data.ForDay(yesterday).Any()&&
                !data.ByDay()[idea.Day].Any()&&!WeekSlots(data,null,Book.Monday(yesterday),today).SelectMany(s=>s).Any(),
                "inbox does not leak its reference day into calendar, plans, overdue status or yesterday");
            data.Render(()=>Assert(!data.ForDay(yesterday).Any()&&!data.ByDay()[idea.Day].Any(),
                "cached day grouping also excludes unscheduled tasks"));
            Assert(BackupDescription(data).Contains("没有已安排的任务")&&BackupDescription(data).Contains("收件箱 1 项")&&
                new Report(data,yesterday,today,null,today).Count==0&&ExportRows(yesterday,today,today).Count()==1,
                "undated tasks leave plan totals, CSV and backup date range empty");
            ShiftTasks(new[]{idea},yesterday);
            Assert(!idea.Inbox&&idea.Original==Book.Key(yesterday)&&idea.DueDay==Book.Key(today.AddDays(1))&&
                Yesterday().Single()==idea&&idea.IsOverdue(today),"same-day scheduling commits an initial plan without touching the deadline");
            ShiftTasks(new[]{idea},today.AddDays(6));
            Assert(db.Load().Items[0].Original==Book.Key(yesterday)&&DueCaption(idea,today)=="明天截止"&&
                DueCaption(idea,today.AddDays(1))=="今天截止"&&DueCaption(idea,today.AddDays(4))=="已超期 3 天",
                "moving a task past its deadline preserves first plan and independent deadline");
            UndoChange();UndoChange();idea=data.Items[0];
            Assert(idea.Inbox&&idea.Original==null&&!Yesterday().Any()&&inboxScheduled==null,
                "undo restores inbox membership and clears the old schedule link");
            var start=today.AddHours(9);
            data.StartTimer(idea,start);data.SetStatus(idea,2,start.AddMinutes(7));ClearUndo();Changed();
            var report=new Report(data,yesterday,today,null,today);
            Assert(report.Total==420&&report.Count==0&&report.Planned==0&&
                ExportRows(yesterday,today,today).Skip(1).Single().StartsWith("用时,")&&
                !WeekSlots(data,null,Book.Monday(today),today).SelectMany(s=>s).Any(),
                "inbox time counts once as actual seconds with no fictitious planned date or week block");
            Archive(new[]{idea},today);Changed();Recover(data.Trash.ToArray());Changed();
            Assert(db.Load().Items[0].Inbox&&idea.Tags.Count==2&&idea.Logged==420&&idea.DueDay==Book.Key(today.AddDays(1)),
                "archive and restore preserve unscheduled metadata, tags and time");
            var parent=PlainQuickInput("核对清单",today,cat);
            parent.DueDay=Book.Key(today.AddDays(2));parent.Tags.Add("出行");
            parent.Steps.Add(new CheckStep{Title="确认人数",Done=true});
            data.Items.Add(parent);data.Repeat(parent,1,today.AddDays(2));
            var occurrence=data.Items.Last();
            Assert(occurrence.DueDay==Book.Key(today.AddDays(4))&&!occurrence.Steps[0].Done&&
                occurrence.Tags.SequenceEqual(parent.Tags)&&occurrence.Tags!=parent.Tags,"repeat copies deadline offset and independent tags and steps");
            var before=parent.Copy();
            parent.Tags[0]="安排";parent.DueDay=Book.Key(today.AddDays(3));
            ApplySeries(before,parent,LaterPlans(parent));
            Assert(occurrence.DueDay==Book.Key(today.AddDays(5))&&occurrence.Tags.Single()=="安排"&&
                occurrence.Tags!=parent.Tags,"an explicit series edit can replace tags and relative deadlines");
            var fixedDue=occurrence.DueDay;
            before=parent.Copy();parent.Day=Book.Key(today.AddDays(1));
            ApplySeries(before,parent,LaterPlans(parent));
            Assert(occurrence.DueDay==fixedDue,"shifting a series by itself keeps each deadline fixed");
            data.Items.Add(PlainQuickInput("把资料发给同事",today,cat,true));
            var top=PlainQuickInput("整理阅读笔记",today,data.Categories[1].Id,true);
            top.Tags.Add("读书");top.Steps.Add(new CheckStep{Title="补充摘要"});top.DueDay=Book.Key(today);
            data.Items.Add(top);
            data.Render(PaintMain);var content=(FrameworkElement)main.Content;main.Content=null;
            Shot(content,"inbox",900,600);
            Assert(ChildrenOf<TextBlock>(content).Any(t=>t.Text.Contains("今天截止")&&t.Text.Contains("#读书")&&t.Text.Contains("步骤 0/1"))&&
                ChildrenOf<TextBlock>(content).Any(t=>t.Text=="批量整理"),"inbox shows task metadata and batch controls on a compact window");
            data.Dark=true;filter=cat;data.Render(PaintMain);content=(FrameworkElement)main.Content;main.Content=null;
            Shot(content,"inbox-filter",900,600);
            Assert(ChildrenOf<TextBlock>(content).Any(t=>t.Text.Contains("收件箱显示 2 / 3")&&t.Text.Contains("隐藏 1")),
                "inbox category filter makes hidden counts explicit");
            for(int i=0;i<50;i++)data.Items.Add(PlainQuickInput("备忘 "+i,today,cat,true));
            focusTask=idea.Id;data.Render(PaintMain);
            Assert(inboxBlock==1&&focusTask==null,"locating a task opens its inbox page even when the list is long");
        }finally{
            if(db!=savedDb)db.Dispose();
            db=savedDb;data=saved;selected=priorDay;page=originalPage;filter=originalFilter;focusTask=null;
            inboxInput=null;inboxScroll=null;inboxScheduled=null;inboxBlock=0;ClearUndo();ApplyTheme();
        }
    }
    void InboxDialogChecks(){
        var day=DateTime.Today;
        var cat=data.Categories[0].Id;
        Action<DependencyObject,string> click=(owner,label)=>{
            var ui=(FrameworkElement)owner;ui.UpdateLayout();
            ChildrenOf<Button>(ui).First(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text==label)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        OpenInbox();main.UpdateLayout();
        inboxInput.Text="明天 整理资料";click(main,"添加");
        var task=data.Items.Last();
        Assert(task.Title=="明天 整理资料"&&task.Inbox&&task.Original==null&&inboxInput.Text=="",
            "inbox title-only entry keeps literal input and clears the submitted draft");
        deskFilter=cat;
        WithDialog(w=>{
            w.UpdateLayout();
            ChildrenOf<ComboBox>(w).First().SelectedIndex=1;
            ChildrenOf<TextBox>(w).Single(t=>Equals(t.Tag,"用空格或逗号分隔")).Text="#资料，审核 #资料";
            ChildrenOf<DatePicker>(w).Single(t=>Equals(t.Tag,"截止日期")).SelectedDate=day.AddDays(3);
            EditorPreview(w,"inbox-editor");
            Assert(ChildrenOf<TextBlock>(ChildrenOf<ComboBox>(w).First()).Any(t=>t.Text==data.Categories[1].Name&&t.ActualWidth>0),
                "changing the inbox category renders the selected label before opening the popup");
            click(w,"保存任务");
        });
        Edit(task,day,cat);
        Assert(task.Inbox&&task.DueDay==Book.Key(day.AddDays(3))&&task.Tags.SequenceEqual(new[]{"资料","审核"})&&
            deskFilter==cat&&db.Load().Items.Last().Tags.Count==2,"editing an inbox task keeps its own deadline and does not change the note filter");
        deskFilter=null;
        inboxInput.Text="确认场地";click(main,"添加");
        var another=data.Items.Last();
        WithDialog(w=>{
            click(w,"全选");w.UpdateLayout();
            ChildrenOf<DatePicker>(w).Single().SelectedDate=day.AddDays(1);
            ChildrenOf<ComboBox>(w).Single().SelectedIndex=3;
            EditorPreview(w,"inbox-batch");click(w,"安排日期");
        });
        BatchForm(null);
        Assert(!task.Inbox&&!another.Inbox&&task.Day==Book.Key(day.AddDays(1))&&another.Day==task.Day&&
            task.DueDay==Book.Key(day.AddDays(3))&&task.Cat==data.Categories[2].Id&&task.Cat==another.Cat&&
            !InboxEntries(null).Any(),"batch scheduling sets a date and category together and preserves the deadline");
        UndoChange();
        Assert(InboxEntries(null).Count()==2&&InboxEntries(cat).Count()==1&&db.Load().Items.Count(t=>t.Inbox)==2,
            "one undo returns the entire batch with original categories");
        var raw="明天下午三点 阅读 30 分钟";
        var parsed=QuickInputParser.Parse(raw,day,day);parsed.Cat=cat;
        WithDialog(w=>{
            click(w,"放入收件箱");w.UpdateLayout();
            var title=ChildrenOf<TextBox>(w).First();
            Assert(title.Text==raw,"switching a parsed draft to the inbox restores the original words");
            click(w,"安排日期");Assert(title.Text=="阅读","switching back retains the recognized title");
            click(w,"放入收件箱");click(w,"保存任务");
        });
        Edit(null,day.AddDays(1),cat,template:parsed,rawDraft:raw);
        var saved=db.Load().Items.Last();
        Assert(saved.Inbox&&saved.Title==raw&&saved.Start==-1&&saved.Remind==-1&&saved.Original==null,
            "full editor preserves the unscheduled input without leaving a timed reminder");
        WithDialog(w=>{
            w.UpdateLayout();ChildrenOf<TextBox>(w).First().Text="记录想法";
            WithDialog(steps=>{
                steps.UpdateLayout();ChildrenOf<TextBox>(steps).Single().Text="确认范围";
                click(steps,"添加步骤");
            });
            click(w,"步骤与子任务");
        });
        Edit(null,day,cat,inbox:true);
        Assert(db.Load().Items.Last().Steps.Single().Title=="确认范围","editor saves the task before opening step management");
        var entries=InboxEntries(null).ToArray();
        foreach(var e in entries)data.Items.Remove(e);
        ClearUndo();inboxScheduled=null;Changed();
    }
}
}
