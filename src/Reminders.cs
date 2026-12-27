using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Forms=System.Windows.Forms;

namespace Shiguang {
public partial class Entry {
    // SnoozeUtc replaces just this occurrence. It never moves the planned time.
    internal void ResetReminder(){Notified=false;LastReminderUtc=SnoozeUtc=0;}
    internal void MarkNotified(long utc){Notified=true;LastReminderUtc=utc;SnoozeUtc=0;}
    internal bool HasReminder(){return !Inbox&&Status<2&&DeletedAt==null&&Start>=0&&Remind>=0;}
    internal bool ReminderDue(DateTime now){
        if(!HasReminder())return false;
        if(SnoozeUtc>0)return SnoozeUtc<=now.ToUniversalTime().Ticks;
        if(Notified)return false;
        var start=Book.Date(Day).AddMinutes(Start);
        return start.AddMinutes(-Remind)<=now&&start.AddMinutes(Math.Max(Estimate,15))>=now;
    }
    internal DateTime ReminderTime(){
        long at=SnoozeUtc>0?SnoozeUtc:LastReminderUtc;
        return at>0?new DateTime(at,DateTimeKind.Utc).ToLocalTime():
            Book.Date(Day).AddMinutes(Start-Remind);
    }
}
partial class App {
    void CheckReminders(DateTime now){
        var due=data.Items.Where(e=>e.ReminderDue(now)).ToArray();
        if(due.Length==0)return;
        if(!testing){
            string title="拾光 · 计划提醒"+(due.Length>1?"（"+due.Length+" 项）":"");
            string message=String.Join("\n",due.Take(3).Select(e=>HM(e.Start)+"  "+e.Title));
            if(message.Length>175)message=message.Substring(0,175)+"…";
            tray.ShowBalloonTip(10000,title,message+"\n点击查看或稍后提醒",Forms.ToolTipIcon.Info);
        }
        long utc=now.ToUniversalTime().Ticks;
        // Undoing a title, order or focus edit must not re-send the same alert.
        var sent=due.ToDictionary(e=>e.Id);
        foreach(var edit in undo)foreach(var old in edit.Before.Concat(edit.Recycled)){
            Entry e;
            if(sent.TryGetValue(old.Id,out e)&&e.Day==old.Day&&e.Start==old.Start&&
                e.Remind==old.Remind&&e.SnoozeUtc==old.SnoozeUtc)old.MarkNotified(utc);
        }
        foreach(var e in due)e.MarkNotified(utc);
        Save();
        if(refreshReminders!=null)refreshReminders();
    }
    bool Snooze(Entry task,int minutes,DateTime now){
        if(!data.Items.Contains(task)||!task.HasReminder()||!task.Notified)return false;
        if(minutes!=5&&minutes!=15&&minutes!=0)return false;
        BeginChange(task);
        task.SnoozeUtc=minutes==0?0:now.ToUniversalTime().AddMinutes(minutes).Ticks;
        task.Record(minutes==0?"取消稍后提醒":minutes+" 分钟后再次提醒",now);
        Changed();
        return true;
    }
    Entry[] RecentReminders(DateTime now){
        var since=now.ToUniversalTime().AddHours(-24);
        return data.Items.Where(t=>t.HasReminder()&&t.Notified&&
            (t.SnoozeUtc>0||t.ReminderTime().ToUniversalTime()>=since))
            .OrderBy(t=>t.SnoozeUtc>0).ThenByDescending(t=>t.ReminderTime()).ToArray();
    }
    Action refreshReminders;
    void OpenReminders(){
        if(dialog!=null){dialog.Activate();return;}
        var w=Form("计划提醒",568);
        var rows=Stack();
        var body=Stack(WrapText("这里显示最近 24 小时的提醒和等待再次提醒的任务。点击标题可定位任务。",13,Sub),Space(10),rows);
        Entry chosen=null;
        Action paint=null;
        paint=()=>{
            rows.Children.Clear();
            var items=RecentReminders(DateTime.Now);
            if(items.Length==0)Add(rows,T("暂无提醒",15,Ink,true));
            foreach(var e in items){
                bool waiting=e.SnoozeUtc>0;
                var when=e.ReminderTime();
                string time=when.ToString(when.Date==DateTime.Today?"HH:mm":"M/d HH:mm");
                string label=waiting?time+" 将再次提醒":time+" 已提醒";
                var link=Btn(Stack(T(e.Title,15,Ink,true),T(label+"  ·  计划 "+HM(e.Start),12,waiting?Blue:Sub)),
                    ()=>{chosen=e;w.Close();},e.Title+"\n"+e.Day+" · "+PlanTime(e),"Transparent",6,5);
                link.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                Action<int> change=n=>{Snooze(e,n,DateTime.Now);paint();};
                var actions=waiting?RightActions(Small("取消稍后提醒",()=>change(0))):
                    RightActions(Small("5 分钟后",()=>change(5),true),Small("15 分钟后",()=>change(15),true));
                Add(rows,Box(Pair(link,actions),Soft,9,6));Add(rows,Space(6));
            }
        };
        paint();
        refreshReminders=paint;
        try{Present(w,body,RightActions(Primary("关闭",w.Close)),"\uE91C",Blue,Pale);}
        finally{refreshReminders=null;}
        if(chosen!=null)Locate(chosen);
    }
}
}
