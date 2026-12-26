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
        var body=Stack(WrapText(trash?"删除后保留 30 天，恢复时保留原日期和计时记录。":"选择模板添加到 "+Book.Key(selected)+"。编辑任务时展开更多设置，可勾选「保存为常用模板」。",13,Sub),Space(6));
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
                var info=Stack(T(e.Title,14,Ink,true),T(data.Cat(e.Cat).Name+" · "+formatted,12,Sub));
                info.ToolTip=e.Title+"\n"+e.Day+" · "+e.Note;
                var use=Small(trash?"恢复":"使用",()=>{
                    if(trash){Recover(new[]{e});Changed();paint();}
                    else{chosen=e;w.Close();}
                },true);
                var remove=I("\uE74D",()=>{
                    if(!Notice(trash?"永久删除":"移除模板",trash?"删除后不能从回收站恢复。":"原任务不受影响。",e.Title,"确认删除",destructive:true))return;
                    if(trash)ClearUndo();
                    source.Remove(e);Changed();paint();
                },"永久删除",Danger);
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
            if(all.Count>30)Add(rows,Pair(Small("上一页",()=>{block=Math.Max(0,block-1);paint();}),
                H(T((block+1)+" / "+((all.Count+29)/30),13,Sub),Small("下一页",()=>{block++;paint();}))));
        };
        paint();
        Present(w,body,RightActions(Primary("关闭",w.Close)),trash?"\uE74D":"\uE8A5",Blue,Pale);
        if(chosen!=null)Edit(null,selected,chosen.Cat,template:chosen);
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
        var items=carry?yesterday:search?SearchResults(DateTime.Now).ToArray():data.ForDay(selected,filter).ToArray();
        string heading=carry?"昨日未完成":"批量管理";
        if(items.Length==0){Notice(heading,carry?"昨天没有待处理的任务。":"当前范围没有任务。");return;}
        var w=Form(heading,564);
        string hint=carry?"选中需要处理的待办，其余任务留在昨天。":search?"当前搜索结果，可跨页选择。":Book.Key(selected)+" · 当前分类。跨日期操作请先切换到列表。";
        var body=Stack(WrapText(hint,13,Sub));
        var choices=new HashSet<Entry>(carry?items:new Entry[0]);
        var count=T("",14,Blue,true);
        var rows=Stack();
        int block=0;
        Action paint=null;
        Action summary=()=>count.Text="已选 "+choices.Count+" / "+items.Length;
        Add(body,Pair(count,H(Small("全选",()=>{choices.UnionWith(items);paint();}),Small("清空",()=>{choices.Clear();paint();}))));
        Add(body,rows);
        paint=()=>{
            rows.Children.Clear();summary();
            foreach(var e in items.Skip(block*30).Take(30)){
                var label=(search?e.Day+"   ":"")+data.Cat(e.Cat).Name+" · "+States[e.Status]+"   "+e.Title;
                var box=new CheckBox{Style=(Style)FindResource("TaskCheck"),Content=T(label,14,Ink),ToolTip=label,IsChecked=choices.Contains(e),Margin=M(0,5)};
                box.Checked+=delegate{choices.Add(e);summary();};box.Unchecked+=delegate{choices.Remove(e);summary();};
                Add(rows,box);
            }
            if(items.Length>30)Add(rows,Pair(Small("上一页",()=>{block=Math.Max(0,block-1);paint();}),
                H(T((block+1)+" / "+((items.Length+29)/30),13,Sub),Small("下一页",()=>{block=Math.Min(block+1,(items.Length-1)/30);paint();}))));
        };
        paint();
        var error=T("",13,Danger);Add(body,error);
        var category=Combo(data.Categories.Select(c=>c.Name).ToArray(),0);
        var date=new DatePicker{SelectedDate=selected,DisplayDateStart=new DateTime(1902,1,1),DisplayDateEnd=new DateTime(2099,12,31)};
        Action<int> apply=mode=>{
            if(choices.Count==0){error.Text="先勾选需要处理的任务。";return;}
            var set=choices.ToArray();
            if(mode==0&&!date.SelectedDate.HasValue){error.Text="请选择日期。";return;}
            if(mode==2){
                if(!Notice("移入回收站",RemovalSummary(set,DateTime.Now),"正在计时的任务将结算。30 天内可恢复。","删除 "+set.Length+" 项",destructive:true))return;
                Archive(set,DateTime.Now);
            }else{
                BeginChange(set);
                foreach(var e in set){
                    if(mode==0)Reschedule(e,date.SelectedDate.Value);
                    if(mode==1){e.Cat=data.Categories[category.SelectedIndex].Id;e.Customized=true;e.Record("调整分类   "+data.Cat(e.Cat).Name);}
                    if(mode==3)Reschedule(e,DateTime.Today);
                    if(mode==4)data.SetStatus(e,3,DateTime.Now);
                }
            }
            w.Close();Changed();
        };
        if(!carry){Add(body,Two(Field("改期至",date),Field("目标分类",category)));Add(body,Space(8));}
        var footer=carry?RightActions(Small("保留原计划",w.Close),Small("取消所选任务",()=>apply(4)),Primary("顺延至今天",()=>apply(3))):
            RightActions(CancelButton(w),RemoveButton("删除",()=>apply(2)),Small("调整分类",()=>apply(1),true),Primary("改期",()=>apply(0)));
        Present(w,body,footer,"\uE762",Blue,Pale);
    }
}
}
