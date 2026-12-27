using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Shiguang {
public sealed class CheckStep {
    public string Title="";
    public bool Done;
    public CheckStep Copy(bool reset=false){
        return new CheckStep{Title=Title,Done=!reset&&Done};
    }
}
partial class App {
    const int StepLimit=200,StepLength=120;
    Action refreshSubtasks;

    string SubtaskProgress(Entry task){
        var parts=new List<string>();
        if(task.ParentId!=null)parts.Add("子任务");
        if(task.Steps.Count>0)
            parts.Add("步骤 "+task.Steps.Count(x=>x.Done)+"/"+task.Steps.Count);
        if(task.ParentId==null){
            int total=0,done=0;
            foreach(var child in data.ChildrenOfTask(task.Id)){
                if(child.Status==3)continue;
                total++;
                if(child.Status==2)done++;
            }
            if(total>0)parts.Add("子任务 "+done+"/"+total);
        }
        return String.Join(" · ",parts);
    }
    // All changes go through the normal task undo frame. A checklist has no time
    // of its own, and child entries never copy their seconds to the parent.
    bool EditStep(Entry task,CheckStep step,string title){
        if(!data.Items.Contains(task)||String.IsNullOrWhiteSpace(title))return false;
        title=title.Trim();
        if(title.Length>StepLength||(step==null?task.Steps.Count>=StepLimit:!task.Steps.Contains(step)))return false;
        if(step!=null&&step.Title==title)return true;
        BeginChange(task);
        if(step==null){
            task.Steps.Add(new CheckStep{Title=title});
            task.Record("添加步骤   "+title);
        }else{
            task.Record("修改步骤   "+step.Title+" → "+title);
            step.Title=title;
        }
        task.Customized=true;Changed();
        return true;
    }
    void UpdateStep(Entry task,CheckStep step,bool remove){
        if(!data.Items.Contains(task)||!task.Steps.Contains(step))return;
        BeginChange(task);
        if(remove)task.Steps.Remove(step);
        else step.Done=!step.Done;
        task.Record((remove?"删除步骤":step.Done?"完成步骤":"重新打开步骤")+"   "+step.Title);
        task.Customized=true;Changed();
    }
    bool LinkSubtask(Entry child,Entry parent){
        if(!data.Items.Contains(child))return false;
        if(parent==null){
            if(child.ParentId==null)return false;
        }else if(parent==child||!data.Items.Contains(parent)||parent.ParentId!=null||child.ParentId!=null||
            data.Items.Concat(data.Trash).Any(t=>t.ParentId==child.Id))return false;
        BeginChange(child);
        child.ParentId=parent==null?null:parent.Id;
        child.Record(parent==null?"解除父任务关联":"关联父任务   "+parent.Title);
        child.Customized=true;
        Changed();
        return true;
    }
    // A recycled parent keeps its relationship until permanent removal. Include
    // recycled children too, so they remain independent on a later restore.
    void DetachOrphans(IEnumerable<Entry> parents){
        var ids=new HashSet<string>(parents.Select(t=>t.Id));
        if(ids.Count==0)return;
        foreach(var t in data.Items.Concat(data.Trash)){
            if(t.ParentId==null||!ids.Contains(t.ParentId))continue;
            t.ParentId=null;
            t.Record("父任务已永久删除，保留为独立任务");
        }
    }
    static string SubtaskDate(Entry task){
        return task.Inbox?"收件箱":task.Day+"  ·  "+PlanTime(task);
    }
    void LinkExistingTask(Entry parent){
        var w=Form("关联已有任务",520);
        var query=Input("",120);query.Tag="搜索标题或备注";
        var rows=Stack();var body=Stack(WrapText("选择独立任务加入「"+parent.Title+"」。原日期、分类和计时记录都会保留。",13,Sub),
            Space(10),query,Space(6),rows);
        var parents=new HashSet<string>(data.Items.Concat(data.Trash).Where(t=>t.ParentId!=null).Select(t=>t.ParentId));
        var choices=data.Items.Where(t=>t!=parent&&t.Status!=3&&t.ParentId==null&&!parents.Contains(t.Id))
            .OrderBy(t=>t.Status==2).ThenBy(t=>t.Day!=parent.Day).ThenByDescending(t=>t.Day,StringComparer.Ordinal).ToArray();
        int pageIndex=0;
        Action paint=null;
        paint=()=>{
            rows.Children.Clear();
            string term=query.Text.Trim();
            var items=choices.Where(t=>t.Title.IndexOf(term,StringComparison.CurrentCultureIgnoreCase)>=0||
                t.Note.IndexOf(term,StringComparison.CurrentCultureIgnoreCase)>=0).ToList();
            if(items.Count==0){Add(rows,WrapText("没有匹配的独立任务。已取消、有父项或有子项的任务不可加入。",13,Sub));return;}
            const int pageSize=10;
            int pages=(items.Count+pageSize-1)/pageSize;
            if(pages>1){
                var prev=Small("上一页",()=>{pageIndex--;paint();});prev.IsEnabled=pageIndex>0;
                var next=Small("下一页",()=>{pageIndex++;paint();});next.IsEnabled=pageIndex+1<pages;
                Add(rows,Pair(T("共 "+items.Count+" 项",13,Sub),H(prev,T((pageIndex+1)+" / "+pages,13,Sub),next)));
            }
            foreach(var t in items.Skip(pageIndex*pageSize).Take(pageSize)){
                var info=Stack(T(t.Title,14,Ink,true),T(SubtaskDate(t)+"  ·  "+data.Cat(t.Cat).Name+"  ·  "+States[t.Status],12,Sub));
                info.ToolTip=t.Title;
                Add(rows,Space(5));
                Add(rows,Box(Pair(info,Small("关联",()=>{if(LinkSubtask(t,parent))w.Close();},true)),Soft,9,9));
            }
        };
        query.TextChanged+=delegate{pageIndex=0;paint();};
        paint();
        Present(w,body,RightActions(Small("取消",w.Close)),"\uE71B",Blue,Pale);
    }
    CheckBox CompletionBox(bool done,string name,Action change){
        var box=new CheckBox{IsChecked=done,Style=(Style)FindResource("TaskCheck"),VerticalAlignment=VerticalAlignment.Center,
            ToolTip=(done?"重新打开":"完成")+"「"+name+"」"};
        System.Windows.Automation.AutomationProperties.SetName(box,(string)box.ToolTip);
        box.Click+=delegate{change();};
        return box;
    }
    void ManageSubtasks(Entry task){
        if(dialog!=null){dialog.Activate();return;}
        if(!data.Items.Contains(task))return;
        var w=Form("步骤与子任务",586);
        var title=T(task.Title,16,Ink,true);title.ToolTip=task.Title;
        var progress=T("",13,Blue,true);
        var body=Stack(title,Space(5),progress,Space(8));
        var relation=Stack();Add(body,relation);
        var draft=Input("",StepLength);draft.Tag="输入步骤，按回车添加";
        var add=Small("添加步骤",null,true);add.Margin=new Thickness(8,0,0,0);
        var note=T("",12,Danger);
        Add(body,Pair(draft,add));Add(body,note);
        var steps=Stack();var children=Stack();
        Add(body,steps);Add(body,children);
        Entry locate=null,edit=null;bool create=false;
        CheckStep editing=null;
        Action paint=null;
        Action reset=()=>{
            editing=null;draft.Clear();draft.Tag="输入步骤，按回车添加";
            add.Content=T("添加步骤",13,Blue,true);note.Text="";
        };
        Action submit=()=>{
            if(!EditStep(task,editing,draft.Text)){
                note.Text=String.IsNullOrWhiteSpace(draft.Text)?"先填写步骤内容。":"每项任务最多可添加 "+StepLimit+" 个步骤。";
                return;
            }
            reset();paint();draft.Focus();
        };
        draft.KeyDown+=(s,e)=>{
            if(e.Key==Key.Return){e.Handled=true;submit();}
            if(e.Key==Key.Escape&&(editing!=null||draft.Text.Length>0)){e.Handled=true;reset();}
        };
        add.Click+=delegate{submit();};
        Func<Entry,Button> unlink=child=>{
            var button=Small("解绑",()=>{if(LinkSubtask(child,null))paint();});
            button.ToolTip="解除关联，保留为独立任务";
            return button;
        };
        paint=()=>{
            steps.Children.Clear();children.Children.Clear();relation.Children.Clear();
            string summary=SubtaskProgress(task);
            progress.Text=summary==""?"检查清单":summary;
            if(task.ParentId!=null){
                var parent=data.Items.FirstOrDefault(t=>t.Id==task.ParentId);
                var link=Small(parent==null?"父任务在回收站，恢复后重新关联":"父任务 · "+parent.Title,()=>{
                    if(parent!=null){locate=parent;w.Close();}
                },parent!=null);
                link.IsEnabled=parent!=null;link.HorizontalContentAlignment=HorizontalAlignment.Left;
                link.ToolTip=parent==null?null:"定位「"+parent.Title+"」";
                Add(relation,Pair(link,unlink(task)));Add(relation,Space(9));
            }
            foreach(var step in task.Steps){
                var text=T(step.Title,14,step.Done?Sub:Ink);
                if(step.Done)text.TextDecorations=TextDecorations.Strikethrough;
                Action toggle=()=>{UpdateStep(task,step,false);paint();};
                var label=Btn(text,toggle,step.Title,"Transparent",1,4);
                label.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                var controls=H(I("\uE70F",()=>{
                    editing=step;draft.Text=step.Title;draft.Tag="修改步骤";
                    add.Content=T("保存修改",13,Blue,true);note.Text="按 Esc 取消修改";
                    draft.Focus();draft.SelectAll();draft.BringIntoView();
                },"修改步骤"),I("\uE74D",()=>{
                    if(editing==step)reset();
                    UpdateStep(task,step,true);paint();
                },"删除步骤",Danger));
                var row=G(0,-1,0);row.Margin=M(3,2);
                Add(row,CompletionBox(step.Done,step.Title,toggle));Add(row,label,1);Add(row,controls,2);
                Add(steps,row);
            }
            if(task.ParentId!=null)return;
            Add(children,Rule());
            Add(children,Pair(T("子任务",15,Ink,true),H(
                Small("关联已有任务",()=>{LinkExistingTask(task);paint();}),
                Small("＋ 新建子任务",()=>{create=true;w.Close();},true))));
            Add(children,WrapText("子任务独立排期和计时，取消项不计入进度。父任务单独标记完成。",12,Sub));
            foreach(var t in data.ChildrenOfTask(task.Id).OrderBy(t=>t.Status>=2).ThenBy(t=>t.Day,StringComparer.Ordinal).ThenBy(t=>t.Start)){
                var status=CompletionBox(t.Status==2,t.Title,()=>{ChangeStatus(t,t.Status==2?0:2);paint();});
                status.IsEnabled=t.Status!=3;
                var info=Stack(T(t.Title,14,t.Status>=2?Sub:Ink,true),
                    T(SubtaskDate(t)+"  ·  "+States[t.Status]+"  ·  "+data.Cat(t.Cat).Name,12,Sub));
                var link=Btn(info,()=>{edit=t;w.Close();},t.Title+"\n点击编辑或调整日期","Transparent",1,5);
                link.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                var tools=H(I("\uE81D",()=>{locate=t;w.Close();},"定位子任务",Blue),unlink(t),
                    I("\uE74D",()=>{if(Delete(t))paint();},"移入回收站",Danger));
                var row=G(0,-1,0);Add(row,status);Add(row,link,1);Add(row,tools,2);
                var item=Box(row,Soft,8,6);item.Margin=Top(6);Add(children,item);
            }
        };
        paint();
        refreshSubtasks=paint;
        var footer=Pair(T("操作即时保存，关闭后可按 Ctrl + Z 撤销",12,Sub),RightActions(Primary("关闭",w.Close)));
        try{Present(w,body,footer,"\uE9D5",Blue,Pale);}
        finally{refreshSubtasks=null;}
        if(locate!=null)Locate(locate);
        if(edit!=null&&data.Items.Contains(edit))Edit(edit,Book.Date(edit.Day),edit.Cat);
        if(create&&data.Items.Contains(task)&&task.ParentId==null)
            Edit(null,task.Inbox?DateTime.Today:Book.Date(task.Day),task.Cat,parentId:task.Id);
    }
}
}
