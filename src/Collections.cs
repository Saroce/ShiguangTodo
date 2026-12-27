using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
namespace Shiguang {
partial class App {
    void TaskTools(Button b){
        Dropdown(b,Choice("批量管理",()=>BatchForm(null),"\uE762"),
            Choice("常用模板",()=>LibraryForm(false),"\uE8A5"),
            Choice("昨日未完成",()=>BatchForm(Yesterday()),"\uE823"),
            Choice("回收站  ·  "+data.Trash.Count,()=>LibraryForm(true),"\uE74D",group:true));
    }
    void LibraryForm(bool trash){
        var w=Form(trash?"回收站":"常用模板",562);
        var source=trash?data.Trash:data.Templates;
        var body=Stack(WrapText(trash?"删除后保留 30 天，恢复时保留原日期和计时记录。":"选择模板添加到 "+Book.Key(selected)+"。编辑任务时展开「更多选项」，勾选「保存为常用模板」。",13,Sub),Space(6));
        var rows=Stack();Add(body,rows);
        Entry chosen=null;
        int block=0;
        Action paint=null;
        paint=()=>{
            rows.Children.Clear();
            var all=source.AsEnumerable().Reverse().ToList();
            if(all.Count==0){Add(rows,Space(18));Add(rows,T(trash?"回收站是空的":"还没有保存模板",15,Ink,true));return;}
            block=Math.Min(block,(all.Count-1)/30);
            foreach(var e in all.Skip(block*30).Take(30)){
                var formatted=trash?"删除于 "+e.DeletedAt.Replace("T"," ")+" · "+SpanText(e.Logged):PlanTime(e)+" · "+e.Estimate+" 分钟";
                var info=Stack(T(e.Title,14,Ink,true),Space(3),T(data.Cat(e.Cat).Name+" · "+formatted,12,Sub));
                info.ToolTip=e.Title+"\n"+ScheduleLabel(e)+" · "+e.Note;
                var use=Small(trash?"恢复":"使用",()=>{
                    if(trash){Recover(new[]{e});Changed();paint();}
                    else{chosen=e;w.Close();}
                },true);
                var remove=I("\uE74D",()=>{
                    if(!Notice(trash?"永久删除":"移除模板",trash?"删除后不能从回收站恢复。":"原任务不受影响。",e.Title,"确认删除",destructive:true))return;
                    if(trash){ClearUndo();DetachOrphans(new[]{e});}
                    source.Remove(e);Changed();paint();
                },trash?"永久删除":"移除模板",Danger);
                var actions=H(use,remove);
                if(trash&&e.DeleteGroup!=null){
                    var group=all.Where(x=>x.DeleteGroup==e.DeleteGroup).ToArray();
                    if(group.Length>1)Add(actions,Small("恢复这批",()=>{
                        if(!Notice("恢复这批任务","将恢复同一次删除的 "+group.Length+" 条任务。",null,"恢复"))return;
                        Recover(group);Changed();paint();
                    }));
                }
                Add(rows,Space(7));Add(rows,Box(Pair(info,actions),Soft,8,9));
            }
            if(all.Count>30)Add(rows,CollectionPages(block,all.Count,pageIndex=>{block=pageIndex;paint();rows.BringIntoView(new Rect(0,0,1,1));}));
        };
        paint();
        Present(w,body,RightActions(Primary("关闭",w.Close)),trash?"\uE74D":"\uE8A5",Blue,Pale);
        if(chosen!=null)Edit(null,selected,chosen.Cat,template:chosen);
    }
    FrameworkElement CollectionPages(int index,int total,Action<int> jump){
        int pages=(total+29)/30;
        var previous=Small("上一页",()=>jump(index-1));previous.IsEnabled=index>0;
        var next=Small("下一页",()=>jump(index+1));next.IsEnabled=index+1<pages;
        var controls=H(previous,Space(5),T((index+1)+" / "+pages,13,Sub),Space(5),next);
        controls.HorizontalAlignment=HorizontalAlignment.Center;controls.Margin=Top(5);
        return controls;
    }
    Entry[] Yesterday(){
        return data.ForDay(DateTime.Today.AddDays(-1)).Where(x=>x.Status==0).ToArray();
    }
    void MaybeCarry(){
        if(testing||!data.CarryPrompt||dialog!=null||main==null||!main.IsVisible||main.WindowState==WindowState.Minimized)return;
        var today=Book.Key(DateTime.Today);
        if(data.LastCarryPrompt==today)return;
        data.LastCarryPrompt=today;Save();
        var planned=Yesterday();
        if(planned.Length>0)BatchForm(planned);
    }
    void BatchForm(Entry[] yesterday){
        bool carry=yesterday!=null;
        bool search=!carry&&page==1&&view==3;
        bool inbox=!carry&&page==InboxPage;
        var items=carry?yesterday:inbox?InboxEntries(filter).ToArray():search?SearchResults(DateTime.Now).ToArray():data.ForDay(selected,filter).ToArray();
        string heading=carry?"昨日未完成":"批量管理";
        if(items.Length==0){Notice(heading,carry?"昨天没有待处理的任务。":"当前范围没有任务。");return;}
        var w=Form(heading,564);
        string scope=filter==null?"全部分类":data.Cat(filter).Name;
        string hint=carry?"勾选要处理的任务，其余任务留在昨天。":inbox?"收件箱 · "+scope+"。安排日期时可一起调整分类。":search?"当前搜索结果，可跨页选择。":Book.Key(selected)+" · "+scope+"。跨日期操作请切换到列表。";
        var body=Stack(WrapText(hint,13,Sub),Space(8));
        var choices=new HashSet<Entry>(carry?items:new Entry[0]);
        var count=T("",14,Ink,true);
        var error=WrapText("",13,Danger);error.Margin=new Thickness(0,0,0,8);
        Action<string> feedback=message=>{
            error.Text=message;error.Visibility=String.IsNullOrEmpty(message)?Visibility.Collapsed:Visibility.Visible;
        };
        var rows=Stack();
        var list=Scroll(rows);list.MaxHeight=Math.Max(110,Math.Min(320,w.MaxHeight-(carry?255:335)));
        var paging=Stack();
        int block=0;
        Action paint=null;
        Action summary=()=>{count.Text="已选 "+choices.Count+" / "+items.Length+" 项";feedback("");};
        var selectAll=Small("全选",()=>{choices.UnionWith(items);paint();});
        selectAll.ToolTip="选择当前范围内所有 "+items.Length+" 项任务";
        Add(body,Pair(count,H(selectAll,Small("取消全选",()=>{choices.Clear();paint();}))));
        Add(body,Rule());Add(body,list);Add(body,paging);
        paint=()=>{
            rows.Children.Clear();paging.Children.Clear();summary();
            foreach(var e in items.Skip(block*30).Take(30)){
                var cat=data.Cat(e.Cat);
                var label=(search?ScheduleLabel(e)+"  ·  ":"")+cat.Name+"  ·  "+States[e.Status];
                var info=Stack(T(e.Title,14,Ink),Space(3),H(Dot(cat.Color,7),Space(6),T(label,12,Sub)));
                info.Width=414;
                var box=new CheckBox{Style=(Style)FindResource("TaskCheck"),Content=info,ToolTip=e.Title+"\n"+label,IsChecked=choices.Contains(e),Margin=M(1,5)};
                System.Windows.Automation.AutomationProperties.SetName(box,e.Title+"，"+label);
                box.Checked+=delegate{choices.Add(e);summary();};box.Unchecked+=delegate{choices.Remove(e);summary();};
                Add(rows,box);
            }
            if(items.Length>30)Add(paging,CollectionPages(block,items.Length,pageIndex=>{block=pageIndex;paint();list.ScrollToTop();}));
        };
        paint();
        var cats=data.Categories.Select(c=>c.Name);
        var category=Combo((inbox?new[]{"保留各自分类"}.Concat(cats):cats).ToArray(),0);
        var date=new DatePicker{SelectedDate=inbox?DateTime.Today:selected,DisplayDateStart=new DateTime(1902,1,1),DisplayDateEnd=new DateTime(2099,12,31)};
        Action<int> apply=mode=>{
            if(choices.Count==0){feedback("先勾选需要处理的任务。");return;}
            var set=choices.ToArray();
            if(mode==0&&!date.SelectedDate.HasValue){feedback("请选择日期。");date.Focus();return;}
            int index=category.SelectedIndex-(inbox?1:0);
            if(mode==1&&index<0){feedback("请先选择目标分类。");category.Focus();return;}
            if(mode==2){
                if(!Notice("移入回收站",RemovalSummary(set,DateTime.Now),"正在计时的任务将结算。30 天内可恢复。","删除 "+set.Length+" 项",destructive:true))return;
                Archive(set,DateTime.Now);
            }else{
                BeginChange(set);
                if(inbox&&mode==0)inboxScheduled=date.SelectedDate;
                foreach(var e in set){
                    if(mode==0)Reschedule(e,date.SelectedDate.Value);
                    if(mode==1||(mode==0&&inbox&&index>=0)){e.Cat=data.Categories[index].Id;e.Customized=true;e.Record("调整分类   "+data.Cat(e.Cat).Name);}
                    if(mode==3)Reschedule(e,DateTime.Today);
                    if(mode==4)data.SetStatus(e,3,DateTime.Now);
                }
            }
            w.Close();Changed();
        };
        if(!carry){Add(body,Two(Field(inbox?"计划日期":"改期至",date),Field("目标分类",category)));Add(body,Space(6));}
        var footer=carry?(UIElement)RightActions(Small("保留原计划",w.Close),Small("取消所选任务",()=>apply(4)),Primary("顺延至今天",()=>apply(3))):
            Pair(DeleteLink("删除",()=>apply(2)),RightActions(CancelButton(w),Small(inbox?"只改分类":"调整分类",()=>apply(1)),Primary(inbox?"安排日期":"改期",()=>apply(0))));
        Present(w,body,Stack(error,footer),"\uE762",Blue,Pale);
    }
}
}
