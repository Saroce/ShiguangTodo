using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    void SubtaskChecks(){
        var saved=data;var originalDb=db;
        var day=DateTime.Today;
        try{
            db=new Database(Path.Combine(root,"subtasks-"+Guid.NewGuid().ToString("N")));
            data=Book.New();ClearUndo();
            var cat=data.Categories[0].Id;
            var parent=new Entry{Day=Book.Key(day),Cat=cat,Title="准备出行",Estimate=10};
            var child=new Entry{Day=Book.Key(day.AddDays(1)),Cat=cat,Title="确认车次",Estimate=20};
            var other=new Entry{Day=parent.Day,Cat=cat,Title="整理资料",Inbox=true};
            data.Items.AddRange(new[]{parent,child,other});
            Assert(SubtaskProgress(parent)==""&&!EditStep(parent,null,"  ")&&!EditStep(parent,null,new string('a',121))&&
                EditStep(parent,null,"  核对清单  ")&&parent.Steps.Single().Title=="核对清单",
                "step input rejects empty or oversized text and trims valid titles");
            var step=parent.Steps.Single();
            UpdateStep(parent,step,false);
            var plan=parent.PlanFor(day.AddDays(2));var before=parent.Copy();
            Assert(step.Done&&db.Load().Items[0].Steps.Single().Done&&parent.Status==0&&SubtaskProgress(parent)=="步骤 1/1"&&
                !plan.Steps.Single().Done&&before.Steps.Single().Done&&plan.Steps[0]!=step&&before.Steps[0]!=step,
                "checklist updates persist independently, deep copies keep progress and fresh plans reset it");
            EditStep(parent,step,"再次核对");
            Assert(db.Load().Items[0].Steps.Single().Title=="再次核对"&&before.Steps[0].Title=="核对清单",
                "step edits reach incremental storage without changing earlier snapshots");
            UpdateStep(parent,step,true);UndoChange();parent=data.Items[0];
            Assert(parent.Steps.Single().Done&&parent.Steps[0].Title=="再次核对","undo restores a deleted step and its checkmark");
            Assert(LinkSubtask(child,parent)&&!LinkSubtask(parent,parent)&&!LinkSubtask(parent,other)&&
                !LinkSubtask(other,child)&&!LinkSubtask(child,other)&&child.PlanFor(day).ParentId==null,
                "linking preserves a single level and templates do not inherit parent links");
            Assert(LinkSubtask(other,parent)&&SubtaskDate(other)=="收件箱"&&SubtaskProgress(parent)=="步骤 1/1 · 子任务 0/2"&&
                db.Load().ChildrenOfTask(parent.Id).Count()==2,"inbox children stay unscheduled and links survive reloading");
            data.SetStatus(other,3,day);
            var start=day.AddDays(1).AddHours(10);
            data.StartTimer(child,start);data.SetStatus(child,2,start.AddMinutes(4));
            parent.Seconds[parent.Day]=80;
            var report=new Report(data,day,day.AddDays(1),null,start.AddMinutes(4));
            Assert(parent.Status==0&&SubtaskProgress(parent)=="步骤 1/1 · 子任务 1/1"&&report.Total==320&&
                report.Count==2&&report.Done==1&&report.Planned==30,
                "child progress excludes canceled tasks and never duplicates plan or time in the parent");
            ShiftTasks(new[]{child},day.AddDays(3));
            Assert(child.Day==Book.Key(day.AddDays(3))&&child.ParentId==parent.Id&&parent.Day==Book.Key(day)&&child.Logged==240,
                "child can be rescheduled without moving the parent or losing time");
            Assert(LinkSubtask(child,null)&&child.ParentId==null&&data.Items.Contains(child)&&child.Logged==240,
                "unlinking keeps the original task and its time");
            UndoChange();child=data.Items.Single(t=>t.Id==child.Id);
            Assert(child.ParentId==parent.Id,"undo restores a parent link");
            Archive(new[]{parent},DateTime.Now);Changed();
            Assert(db.Load().Trash.Single().Id==parent.Id&&data.Items.Contains(child)&&child.ParentId==parent.Id&&child.Logged==240,
                "archiving a parent preserves its independently scheduled children");
            var path=Path.Combine(root,"subtasks-"+Guid.NewGuid().ToString("N")+".db");
            Database.Export(data,path);
            var backup=Database.ReadBackup(path);
            Assert(backup.Trash.Single().Steps.Single().Done&&backup.ChildrenOfTask(parent.Id).Count()==2,
                "backup preserves completed steps and links to recycled parents");
            Recover(new[]{parent});Changed();
            Assert(db.Load().ChildrenOfTask(parent.Id).Count()==2,"recovering a parent restores its original relationships");
            Archive(new[]{child,other},DateTime.Now);Changed();
            var independent=new Entry{Day=parent.Day,Cat=cat,Title="核对清单"};data.Items.Add(independent);
            Assert(!LinkSubtask(parent,independent),"a parent with recycled children cannot become a nested child");
            Recover(new[]{child});Changed();
            Archive(new[]{parent},DateTime.Now);Changed();
            ClearUndo();DetachOrphans(new[]{parent});data.Trash.Remove(parent);Changed();
            var persisted=db.Load();
            Assert(persisted.Items.All(t=>t.ParentId==null)&&persisted.Trash.Single().ParentId==null&&
                persisted.Items.Single(t=>t.Id==child.Id).Logged==240,
                "permanent parent removal detaches live and recycled children without deleting their records");
            data=backup;
            PurgeExpired(DateTime.Now.AddDays(31));Changed();
            Assert(db.Load().Trash.Count==0&&data.Items.Count==2&&data.Items.All(t=>t.ParentId==null)&&!undo.Any(),
                "automatic recycle-bin expiry preserves children as independent tasks");
        }finally{
            if(db!=originalDb)db.Dispose();
            db=originalDb;data=saved;ClearUndo();ApplyTheme();
        }
    }
    void SubtaskDialogChecks(){
        var oldSelected=selected;
        string day=Book.Key(DateTime.Today);
        var cat=data.Categories[0].Id;
        var parent=new Entry{Day=day,Cat=cat,Title="安排周末出行"};
        var child=new Entry{Day=day,Cat=cat,Title="查看出行时间",Note="查找班次"};
        data.Items.Add(parent);data.Items.Add(child);Changed();
        Action<Window,string> click=(w,title)=>{
            w.UpdateLayout();
            ChildrenOf<Button>(w).First(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text==title)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        WithDialog(w=>{
            w.UpdateLayout();
            var input=ChildrenOf<TextBox>(w).Single();
            input.Text="带上证件";click(w,"添加步骤");
            input.Text="确认天气";click(w,"添加步骤");
            w.UpdateLayout();
            ChildrenOf<CheckBox>(w).First().RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            WithDialog(picker=>{
                picker.UpdateLayout();
                ChildrenOf<TextBox>(picker).Single().Text="查找班次";
                click(picker,"关联");
            });
            click(w,"关联已有任务");
            EditorPreview(w,"subtasks");
            Assert(parent.Steps.Count==2&&parent.Steps.First().Done&&child.ParentId==parent.Id&&
                ChildrenOf<TextBlock>(w).Any(t=>t.Text=="步骤 1/2 · 子任务 0/1"),
                "step and child controls update the open manager after linking by note");
            ChildrenOf<CheckBox>(w).Last().RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        });
        ManageSubtasks(parent);
        Assert(child.Status==2&&parent.Status==0&&db.Load().Items.Single(t=>t.Id==child.Id).Status==2&&refreshSubtasks==null,
            "child completion saves independently and releases the manager callback");
        WithDialog(w=>{
            WithDialog(editor=>{
                editor.UpdateLayout();
                ChildrenOf<TextBox>(editor).First().Text="购买车票";
                click(editor,"保存任务");
            });
            click(w,"＋ 新建子任务");
        });
        ManageSubtasks(parent);
        var created=data.ChildrenOfTask(parent.Id).Single(t=>t.Id!=child.Id);
        Assert(created.Title=="购买车票"&&created.Day==parent.Day&&created.Status==0&&created.Cat==parent.Cat,
            "new child editor inherits the parent date and category and persists its link");
        data.Items.Remove(parent);data.Items.Remove(child);data.Items.Remove(created);
        selected=oldSelected;ClearUndo();Changed();
    }
}
}
