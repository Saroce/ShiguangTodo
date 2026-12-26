using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    void CheckFeatureDialogs(){
        var today=DateTime.Today;var cat=data.Categories[0].Id;
        int baseline=Windows.Count;
        var task=new Entry{Title="读书记录",Day=Book.Key(today),Original=Book.Key(today),Cat=cat};
        data.Items.Add(task);data.Repeat(task,1,today.AddDays(2));
        data.Dark=false;filter=deskFilter=null;selected=today;page=1;view=0;Changed();
        Action<Window,string> click=(w,text)=>ChildrenOf<Button>(w).First(b=>b.Content is TextBlock&&
            ((TextBlock)b.Content).Text==text).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WithDialog(w=>{
            w.UpdateLayout();
            ChildrenOf<TextBox>(w).First().Text="阅读打卡";
            ChildrenOf<Button>(w).First(b=>ChildrenOf<TextBlock>(b).Any(t=>t.Text=="优先级与提醒"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            w.UpdateLayout();
            var flags=ChildrenOf<CheckBox>(w).ToList();
            Assert(flags.Count==2,"series choice and template checkbox are present");
            foreach(var box in flags)box.IsChecked=true;
            EditorPreview(w,"series-edit");
            click(w,"保存任务");
        });
        Edit(task,today,cat);
        Assert(data.Items.All(t=>t.Title=="阅读打卡")&&db.Load().Templates.Count==1,"series form updates future tasks and saves template");
        WithDialog(w=>EditorPreview(w,"history"));ShowHistory(task);
        WithDialog(w=>EditorPreview(w,"templates"));LibraryForm(false);
        WithDialog(w=>EditorPreview(w,"trash"));LibraryForm(true);
        WithDialog(w=>EditorPreview(w,"backups"));BackupManager();
        WithDialog(w=>{
            w.UpdateLayout();click(w,"全选");
            ChildrenOf<ComboBox>(w).First().SelectedIndex=1;
            EditorPreview(w,"batch");click(w,"调整分类");
        });
        BatchForm(null);
        Assert(task.Cat==data.Categories[1].Id&&data.Items.Count(t=>t.Cat==cat)==2,"batch dialog respects selected day");
        ShiftTasks(new[]{task},today.AddDays(-1));
        WithDialog(w=>{EditorPreview(w,"carry");click(w,"顺延至今天");});
        BatchForm(Yesterday());
        Assert(task.Day==Book.Key(today),"yesterday reminder can reschedule to today");
        task.Seconds[task.Day]=task.Estimate*60L;
        WithDialog(w=>{EditorPreview(w,"spent");click(w,"手动完成模式");});LaunchTimer(task);
        Assert(task.Running!=0&&task.Estimate==0,"spent timer can explicitly switch to open-ended mode");
        ChangeStatus(task,2);
        Assert(Windows.Count==baseline,"new modal dialogs close without retained windows");
        var title=task.Title;
        var originalFiles=Database.Backups(root).ToArray();
        string freshCopy=Path.Combine(root,"应急备份-"+Guid.NewGuid().ToString("N")+".db");
        Database.Export(Book.New(),freshCopy);
        WithDialog(w=>{
            w.UpdateLayout();
            WithDialog(confirm=>{
                confirm.UpdateLayout();
                WithDialog(done=>{done.UpdateLayout();click(done,"知道了");});
                click(confirm,"确认恢复");
            });
            ChildrenOf<Button>(w).Single(b=>Equals(b.Tag,freshCopy)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
        BackupManager();
        Assert(data.Items.Count==0&&!undo.Any()&&widgets.Count==2&&db.Load().Items.Count==0,
            "backup preview restore reloads live windows and clears the old undo history");
        var safety=Database.Backups(root).Except(originalFiles).Single(f=>f.Contains(".restore."));
        var back=Database.ReadBackup(safety);
        Assert(back.Items.Count==3&&back.Items.Any(e=>e.Title==title),"restore dialog leaves a complete rollback copy");
    }
    void CheckTaskFeatures(){
        var saved=data;var savedDb=db;var before=selected;
        data=Book.New();selected=DateTime.Today;filter=deskFilter=null;
        try{
            db=new Database(Path.Combine(root,"actions-"+Guid.NewGuid().ToString("N")));
            var cat=data.Categories[0].Id;
            var d=selected.AddHours(9);
            var t=new Entry{Title="晨间练习",Day=Book.Key(d),Cat=cat};
            data.Items.Add(t);data.StartTimer(t,d);
            Assert(data.NeedsSettlement(t,10,d.AddMinutes(20))&&!data.NeedsSettlement(t,0,d.AddMinutes(20)),
                "changing to an exhausted estimate requires confirmation but open-ended does not");
            data.ChangeEstimate(t,10,d.AddMinutes(20));
            Assert(t.Status==2&&t.Logged==1200&&t.DoneAt==d.AddMinutes(20).ToString("s"),
                "a shorter estimate cannot remove elapsed time");
            data.SetStatus(t,0,d.AddMinutes(21));
            Assert(!data.StartTimer(t,d.AddMinutes(21))&&t.History.Any(h=>h.Contains("09:20:00"))&&t.Logged==1200,
                "reopening a spent timer retains history and disallows a zero second run");
            t.Estimate=30;
            Assert(data.StartTimer(t,d.AddMinutes(25))&&data.CompleteDue(d.AddHours(1))&&t.Logged==1800&&
                t.DoneAt==d.AddMinutes(35).ToString("s"),"extending the estimate uses only the additional budget");
            var plan=t.PlanFor(d.AddDays(1));
            Assert(plan.Logged==0&&plan.Status==0&&plan.Running==0&&plan.History.Count==0&&plan.Id!=t.Id&&plan.Title==t.Title,
                "template creates an independent plan without previous time or history");
            data.Items.Clear();
            QuickCreate("  整理笔记  ",selected,cat);
            QuickCreate("准备周报",selected,cat);
            QuickCreate("准备邮件",selected,cat);
            var first=data.Items[0];var last=data.Items[2];
            Assert(first.Title=="整理笔记"&&first.Original==Book.Key(selected)&&db.Load().Items.Count==3,"quick add persists trimmed plans");
            string[] sequence=data.Items.Select(x=>x.Id).ToArray();
            MoveBefore(last,first);
            Assert(db.Load().ForDay(selected).First().Id==last.Id,"manual position takes effect after reload");
            UndoChange();
            Assert(data.Items.Select(x=>x.Id).SequenceEqual(sequence)&&data.Items.All(x=>x.Order==0),"undo sort preserves original order");
            ChangeStatus(data.Items[0],2);UndoChange();
            Assert(data.Items.Select(x=>x.Id).SequenceEqual(sequence)&&data.Items[0].Status==0,"undo completion preserves stable insertion order");
            var pair=new[]{data.Items[0],data.Items[2]};
            ShiftTasks(pair,selected.AddDays(-1));
            Assert(Yesterday().Length==2&&pair.All(x=>x.Original==Book.Key(selected)&&x.Customized),"bulk reschedule preserves original date");
            Archive(pair,d);Changed();
            Assert(db.Load().Items.Count==1&&data.Trash.Count==2&&data.Trash[0].DeleteGroup==data.Trash[1].DeleteGroup,"group deletion persists both recycled tasks");
            Recover(data.Trash.ToArray());Changed();
            Assert(data.Items.Count==3&&db.Load().Trash.Count==0,"recover a group from the recycle bin");
            UndoChange();UndoChange();UndoChange();
            Assert(data.Items.Select(x=>x.Id).SequenceEqual(sequence)&&data.Trash.Count==0&&data.Items.All(x=>x.Day==Book.Key(selected)),
                "bulk restore, deletion and shift can be undone in order");
            data.StartTimer(data.Items[0],d);
            Archive(new[]{data.Items[0]},d.AddMinutes(5));Changed();
            Assert(data.ActiveTask()==null&&db.Load().Trash.Single().Logged==300,"deleting a running task settles five minutes before recycling");
            PurgeExpired(d.AddDays(29));
            Assert(data.Trash.Count==1,"trash retained before expiry");
            PurgeExpired(d.AddDays(31));
            Assert(data.Trash.Count==0&&undo.Count==0,"expired trash no longer in memory or undo");
            var rootTask=data.Items[0];data.Repeat(rootTask,1,d.AddDays(5));
            var later=LaterPlans(rootTask);later[0].Customized=true;later[1].Status=2;later[2].Seconds[later[2].Day]=20;
            var old=rootTask.Copy();rootTask.Title="准备资料";rootTask.Day=Book.Key(d.AddDays(1));
            var rest=LaterPlans(rootTask);
            ApplySeries(old,rootTask,rest);
            Assert(rest.Length==2&&rest.All(x=>x.Title==rootTask.Title)&&later.Take(3).All(x=>x.Title!=rootTask.Title)&&LaterPlans(rootTask).Length==2,
                "series update skips exceptions and stays editable after a group shift");
            data=Book.New();cat=data.Categories[0].Id;
            var live=new Entry{Title="昨夜练习",Day=Book.Key(d.AddDays(-1)),Cat=cat,Estimate=0};
            data.Items.Add(live);data.StartTimer(live,d.Date.AddMinutes(-10));
            data.Items.Add(new Entry{Title="今天的安排",Day=Book.Key(d),Cat=data.Categories[1].Id,Start=600});
            var note=new Window();data.Windows["todo"]=new Place{W=360,H=340};
            PaintWidget("todo",note);
            var panel=(FrameworkElement)note.Content;note.Content=null;note.Close();
            Shot(panel,"active-strip",360,340);
            Assert(ChildrenOf<TextBlock>(panel).Any(x=>x.Text.Contains("进行中 · 昨夜练习"))&&
                ChildrenOf<Button>(panel).Any(x=>Convert.ToString(x.ToolTip)=="完成当前任务")&&
                ChildrenOf<Button>(panel).Any(x=>!x.IsEnabled&&Convert.ToString(x.ToolTip)==WaitingTip(live)),
                "full widget keeps the active timer accessible after midnight");
            selected=d.AddDays(-1).Date;
            var filtered=Todo(data.Categories[1].Id,"todo");Shot(filtered,"active-filter",384,365);
            Assert(ChildrenOf<TextBlock>(filtered).Any(x=>x.Text.Contains(live.Title)),"current item visible through a conflicting category filter");
            var own=Todo(cat,"todo");Shot(own,"active-own",398,380);
            Assert(!ChildrenOf<TextBlock>(own).Any(x=>x.Text.StartsWith("进行中 ·")),"current item does not appear twice");
            selected=DateTime.Today;data=Book.New();cat=data.Categories[0].Id;
            for(int i=0;i<207;i++)data.Items.Add(new Entry{Title="记录 "+i,Cat=cat,Day=Book.Key(d.AddDays(-i/6))});
            page=1;view=3;phrase="记录";searchPage=0;
            PaintMain();var result=(FrameworkElement)main.Content;main.Content=null;
            Shot(result,"search-paged",970,650);
            var cards=ChildrenOf<TextBlock>(result).Count(x=>x.Text.StartsWith("记录 "));
            Assert(cards>0&&cards<60,"list virtualization realizes visible results with a bounded cache");
            var scroll=ChildrenOf<SearchList>(result).Single().Scroller();
            scroll.ScrollToVerticalOffset(190);Shot(result,"search-before-redraw",970,650);
            PaintMain();result=(FrameworkElement)main.Content;main.Content=null;
            Shot(result,"search-scroll",970,650);
            Assert(Math.Abs(ChildrenOf<SearchList>(result).Single().Scroller().VerticalOffset-190)<2,
                "search preserves scroll position on repaint");
            ChildrenOf<Button>(result).Single(x=>x.Content is TextBlock&&((TextBlock)x.Content).Text=="下一页")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            data.SetStatus(data.Items[100],2,d);
            PaintMain();result=(FrameworkElement)main.Content;main.Content=null;
            Shot(result,"search-still-paged",970,650);
            Assert(searchPage==1&&ChildrenOf<TextBlock>(result).Any(x=>x.Text=="2 / 3"),"completing a search hit keeps the result page");
            page=2;period=3;PaintMain();result=(FrameworkElement)main.Content;main.Content=null;
            Shot(result,"range-draft",962,650);
            var chosen=selected.AddDays(-20);
            ChildrenOf<DatePicker>(result).First().SelectedDate=chosen;PaintMain();
            result=(FrameworkElement)main.Content;main.Content=null;Shot(result,"range-kept",962,650);
            Assert(ChildrenOf<DatePicker>(result).First().SelectedDate==chosen&&from!=chosen,"unsubmitted date survives repaint without affecting active query");
            int windowCount=Windows.Count;
            for(int i=0;i<8;i++){
                data.Pins.Add(cat);data.Windows[cat]=new Place{W=410,H=400,Hidden=true};
                AddWidget(cat);HideWidget(cat);
            }
            Assert(Windows.Count==windowCount&&!widgets.ContainsKey(cat)&&!db.Load().Pins.Contains(cat),"unpinning releases hidden windows and persists the unpin");
            Assert(saveError==null&&backupError==null,"all test actions saved without warnings");
        }finally{
            if(db!=savedDb)db.Dispose();
            db=savedDb;data=saved;selected=before;filter=deskFilter=null;page=view=period=1;
            searchPage=searchState=0;searchOffset=0;phrase="";draftStart=draftEnd=null;
            if(searchDelay!=null)searchDelay.Stop();
            scrollers.Clear();ClearUndo();ApplyTheme();
        }
    }
}
}
