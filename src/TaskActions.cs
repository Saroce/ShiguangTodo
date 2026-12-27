using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Shiguang {
partial class App {
    // Capture only touched entries. Automatic timer transitions are boundaries for undo.
    sealed class EditFrame {
        public readonly List<Entry> Before=new List<Entry>(), Recycled=new List<Entry>();
        public readonly Dictionary<string,int> Indices=new Dictionary<string,int>();
        public readonly HashSet<string> Ids=new HashSet<string>();
    }
    readonly List<EditFrame> undo=new List<EditFrame>();
    EditFrame pending;
    void BeginChange(params Entry[] entries){
        pending=new EditFrame();
        foreach(var e in entries){
            if(!pending.Ids.Add(e.Id))continue;
            (e.DeletedAt==null?pending.Before:pending.Recycled).Add(e.Copy());
        }
        if(pending.Before.Count>0)CaptureOrder(data.Items);
        if(pending.Recycled.Count>0)CaptureOrder(data.Trash);
    }
    void CaptureOrder(List<Entry> entries){
        for(int i=0;i<entries.Count;i++)
            if(pending.Ids.Contains(entries[i].Id))pending.Indices[entries[i].Id]=i;
    }
    static void RestoreOrder(List<Entry> target,List<Entry> originals,EditFrame frame){
        if(originals.Count==0)return;
        var restored=new List<Entry>(target.Count+originals.Count);
        int i=0;
        foreach(var e in originals.OrderBy(x=>frame.Indices[x.Id])){
            while(i<target.Count&&restored.Count<frame.Indices[e.Id])restored.Add(target[i++]);
            restored.Add(e);
        }
        while(i<target.Count)restored.Add(target[i++]);
        target.Clear();target.AddRange(restored);
    }
    void TrackAdditions(int oldCount){
        for(int i=oldCount;i<data.Items.Count;i++)pending.Ids.Add(data.Items[i].Id);
    }
    void ClearUndo(){undo.Clear();pending=null;}
    void RememberChange(){
        if(pending==null)return;
        if(pending.Ids.Count>0){
            undo.Add(pending);
            if(undo.Count>30)undo.RemoveAt(0);
        }
        pending=null;
    }
    void UndoChange(){
        if(dialog!=null||undo.Count==0)return;
        var frame=undo.Last();
        var active=data.ActiveTask();
        if((active!=null&&!frame.Ids.Contains(active.Id)&&frame.Before.Any(e=>e.Status==1))||
            frame.Before.Any(e=>data.Cat(e.Cat)==null)){
            Notice("暂时无法撤销","请先完成当前任务，或检查原分类是否存在。");return;
        }
        undo.RemoveAt(undo.Count-1);
        inboxScheduled=null;
        data.Items.RemoveAll(x=>frame.Ids.Contains(x.Id));
        data.Trash.RemoveAll(x=>frame.Ids.Contains(x.Id));
        RestoreOrder(data.Items,frame.Before,frame);RestoreOrder(data.Trash,frame.Recycled,frame);
        data.CompleteDue(DateTime.Now);
        Changed();
    }
    void Shortcuts(object sender,KeyEventArgs e){
        if(dialog!=null||Keyboard.Modifiers!=ModifierKeys.Control)return;
        if(e.Key==Key.Z&&!(Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase)){
            e.Handled=true;UndoChange();
        }
        if(e.Key==Key.N){
            if(sender==main&&page==HabitPage){e.Handled=true;EditHabit();return;}
            var key=widgets.FirstOrDefault(x=>x.Value==sender).Key;
            if(sender==main&&page==InboxPage){e.Handled=true;Edit(null,DateTime.Today,filter,inbox:true);return;}
            e.Handled=true;Edit(null,selected,sender==main?filter:key=="todo"?deskFilter:key=="calendar"?null:key);
        }
    }
    void ChangeStatus(Entry e,int state){
        if(e.Status==state||!data.Items.Contains(e))return;
        BeginChange(e);data.SetStatus(e,state,DateTime.Now);Changed();
    }
    void LaunchTimer(Entry e,bool? pomodoro=null){
        var now=DateTime.Now;
        if(data.CompleteDue(now)){ClearUndo();Changed();}
        if(!data.Items.Contains(e)||e.Status>=2||e.Running!=0||!data.CanActivate(e))return;
        if(e.Estimate>0&&e.Logged>=e.Estimate*60L){
            var w=Form("预计时间已用完",466);
            int choice=0;
            var body=Stack(WrapText("「"+e.Title+"」已累计 "+SpanText(e.Logged)+"。可以增加预计时长，或改为手动完成后开始计时。",14,Ink));
            Present(w,body,RightActions(CancelButton(w),Small("修改时长",()=>{choice=1;w.Close();},true),
                Primary("手动完成模式",()=>{choice=2;w.Close();})),"\uE916",Blue,Pale);
            if(choice==1){Edit(e,Book.Date(e.Day),e.Cat);return;}
            if(choice!=2)return;
            e.Estimate=0;e.Record("改为手动完成");
        }
        if(data.StartTimer(e,DateTime.Now,pomodoro)){ClearUndo();Changed();}
    }
    void Reschedule(Entry e,DateTime date,int minute=-1){
        string old=ScheduleLabel(e);var start=e.Start;
        bool wasInbox=e.Inbox;
        e.Inbox=false;
        e.Day=Book.Key(date);
        if(wasInbox&&e.Original==null)e.Original=e.Day;
        if(minute>=0)e.Start=minute;
        if(old==e.Day&&e.Start==start)return;
        if(old!=e.Day)e.Order=0;
        e.ResetReminder();e.Customized=true;
        e.Record("改期   "+old+(start<0?"":" "+HM(start))+" → "+e.Day+(e.Start<0?"":" "+HM(e.Start)));
    }
    void ShiftTasks(Entry[] entries,DateTime date){
        BeginChange(entries);
        if(page==InboxPage)inboxScheduled=date;
        foreach(var e in entries)Reschedule(e,date);
        Changed();
    }
    DateTime? DateChoice(DateTime day){
        var w=Form("选择日期",390);
        var input=new DatePicker{SelectedDate=day,DisplayDateStart=new DateTime(1902,1,1),DisplayDateEnd=new DateTime(2099,12,31)};
        DateTime? result=null;
        Present(w,Stack(Field("新计划日期",input),Space(12)),
            RightActions(CancelButton(w),Primary("确定",()=>{if(input.SelectedDate.HasValue){result=input.SelectedDate;w.Close();}})),
            "\uE787",Blue,Pale);
        return result;
    }
    void Archive(Entry[] entries,DateTime now){
        BeginChange(entries);
        string group=Guid.NewGuid().ToString("N");
        foreach(var e in entries){
            if(e.Running!=0)data.SetStatus(e,2,now);
            if(e.Status==1)data.SetStatus(e,0,now);
            e.DeletedAt=now.ToString("s");e.DeleteGroup=group;
            e.FocusDay=null;e.SnoozeUtc=0;
            e.Record("移入回收站",now);
            data.Trash.Add(e);
        }
        data.Items.RemoveAll(e=>pending.Ids.Contains(e.Id));
    }
    void Recover(Entry[] entries){
        BeginChange(entries);
        foreach(var e in entries){
            if(!data.Trash.Remove(e))continue;
            if(data.Cat(e.Cat)==null)e.Cat=data.Categories[0].Id;
            e.DeletedAt=e.DeleteGroup=null;e.Record("从回收站恢复");
            data.Items.Add(e);
        }
    }
    void PurgeExpired(DateTime now){
        var cutoff=now.AddDays(-30).ToString("s");
        var expired=data.Trash.Where(e=>!String.IsNullOrEmpty(e.DeletedAt)&&String.CompareOrdinal(e.DeletedAt,cutoff)<0).ToArray();
        if(expired.Length>0){
            ClearUndo();DetachOrphans(expired);
            var removed=new HashSet<Entry>(expired);
            data.Trash.RemoveAll(removed.Contains);
        }
    }
    static string RemovalSummary(Entry[] items,DateTime now){
        return "共 "+items.Length+" 项，其中已完成 "+items.Count(x=>x.Status==2)+" 项、进行中 "+
            items.Count(x=>x.Status==1)+" 项，累计用时 "+SpanText(items.Sum(x=>x.Logged+x.Elapsed(now)))+"。";
    }
    Entry[] LaterPlans(Entry e){
        return data.Items.Where(x=>e.Series!=null&&x.Series==e.Series&&x!=e&&
            String.CompareOrdinal(x.Original??x.Day,e.Original??e.Day)>0&&x.Status==0&&
            !x.Customized&&x.Logged==0).ToArray();
    }
    void ApplySeries(Entry original,Entry edited,Entry[] later){
        int offset=(Book.Date(edited.Day)-Book.Date(original.Day)).Days;
        foreach(var t in later){
            if(original.Title!=edited.Title)t.Title=edited.Title;
            if(original.Note!=edited.Note)t.Note=edited.Note;
            if(original.Cat!=edited.Cat)t.Cat=edited.Cat;
            if(original.Estimate!=edited.Estimate)t.Estimate=edited.Estimate;
            if(original.Priority!=edited.Priority)t.Priority=edited.Priority;
            if(!original.Tags.SequenceEqual(edited.Tags))t.Tags=new List<string>(edited.Tags);
            if(original.Start!=edited.Start||original.Remind!=edited.Remind||offset!=0)t.ResetReminder();
            if(original.Start!=edited.Start)t.Start=edited.Start;
            if(original.Remind!=edited.Remind)t.Remind=edited.Remind;
            if(offset!=0){t.Day=Book.Key(Book.Date(t.Day).AddDays(offset));t.Order=0;}
            if(original.DueDay!=edited.DueDay)t.DueDay=edited.DueFor(Book.Date(t.Day));
            t.Record("系列更新   "+t.Title+" · "+t.Day+" · "+PlanTime(t));
        }
    }
    void QuickCreate(string text,DateTime day,string cat){
        if(!String.IsNullOrWhiteSpace(text))SaveQuickInput(PlainQuickInput(text,day,cat));
    }
    void MoveBefore(Entry moving,Entry target){
        if(moving==target||moving.Inbox||target.Inbox||moving.Day!=target.Day||moving.Status!=0||target.Status!=0)return;
        var list=data.ForDay(Book.Date(target.Day)).Where(x=>x.Status==0).ToList();
        BeginChange(list.ToArray());
        int position=list.IndexOf(target);
        list.Remove(moving);list.Insert(position,moving);
        for(int i=0;i<list.Count;i++)list[i].Order=i+1;
        moving.Record("调整当天排序");Changed();
    }
    void Locate(Entry e){
        if(!data.Items.Contains(e)||dialog!=null)return;
        if(e.Inbox){focusTask=e.Id;OpenInbox();return;}
        filter=deskFilter=null;view=0;selected=Book.Date(e.Day);
        focusTask=e.Id;Open(1);
    }
    string focusTask;
    FrameworkElement ActiveStrip(Entry e,bool compact){
        var label=T("",compact?12:13,Ink,true);
        var clock=T("",12,Blue,true);
        label.Text="进行中 · "+e.Title;
        Action<DateTime> update=at=>{
            if(e.Pomodoro==null)clock.Text=TimerDisplay(e,at);
            else{
                var phase=e.PomodoroPhase(at);
                clock.Text=phase.Label+" "+Clock(phase.Remaining);
                clock.ToolTip=TimerDisplay(e,at);
            }
        };
        update(DateTime.Now);
        if(e.Running!=0){
            clock.Loaded+=delegate{clockTick+=update;};clock.Unloaded+=delegate{clockTick-=update;};
        }
        var link=Btn(Pair(label,clock),()=>Locate(e),e.Title+" · "+ScheduleLabel(e)+"，点击定位","Transparent",5,4);
        link.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        var actions=H(I("\uE81D",()=>Locate(e),"定位进行中的任务",Blue),
            I("\uE73E",()=>ChangeStatus(e,2),"完成当前任务",Blue));
        var bar=Box(Pair(link,actions),Pale,9,3);bar.Margin=M(0,3);
        return bar;
    }
    void ShowHistory(Entry e){
        var lines=Stack(WrapText(e.Title,16,Ink,true),Space(7),T("累计 "+SpanText(e.Logged+e.Elapsed(DateTime.Now)),13,Blue),Space(8));
        foreach(var h in e.History.AsEnumerable().Reverse())Add(lines,WrapText(h,13,Sub));
        if(e.History.Count==0)Add(lines,WrapText("尚无操作记录。升级前的任务保留原有用时。",13,Sub));
        foreach(var p in e.Snapshot(DateTime.Now).Seconds.OrderByDescending(x=>x.Key))
            Add(lines,T(p.Key+"   "+SpanText(p.Value),13,Blue));
        var w=Form("任务历史",532);
        Present(w,lines,RightActions(Primary("关闭",w.Close)),"\uE81C",Blue,Pale);
    }
}
}
