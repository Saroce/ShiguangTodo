using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Shiguang {
partial class App {
    static readonly string[] TimerModes={"自动完成","超时继续计时","到点询问"};
    FrameworkElement TimerModeSetting(){
        var mode=Combo(TimerModes,data.TimerMode);
        mode.Width=170;
        System.Windows.Automation.AutomationProperties.SetName(mode,"倒计时归零时");
        var explanation=WrapText("",12,Sub);
        Action explain=()=>{
            string[] details={
                "到点自动完成，休眠或退出期间也按归零时刻结算。",
                "到点后继续记录实际用时，直到手动完成。",
                "到点弹出选择，可再计 15 分钟、继续计时或完成。等待选择时仍计时。"
            };
            explanation.Text=details[data.TimerMode]+"设置从下次计时起生效。预计用时为 0 时，需手动完成。";
        };
        explain();
        mode.SelectionChanged+=delegate{
            if(mode.SelectedIndex<0||mode.SelectedIndex==data.TimerMode)return;
            data.TimerMode=mode.SelectedIndex;explain();Save();
        };
        return Stack(SettingRow("\uE916","倒计时归零时",mode),Space(6),explanation);
    }
    static string TimerDisplay(Entry e,DateTime at){
        if(e.Running==0)return "未计时";
        if(e.Estimate<=0)return "已用 "+Clock(e.Elapsed(at));
        long left=e.Estimate*60L+e.ExtraSeconds-e.Logged-e.Elapsed(at);
        return left<=0&&e.TimerMode!=Book.AutoFinish?"超时 "+Clock(-left):"剩余 "+Clock(Math.Max(0,left));
    }
    enum TimerChoice {Continue,Extend,Finish}
    Window overtimeToast;
    Entry promptedTimer;
    static bool AwaitingChoice(Entry e,DateTime now){
        return e!=null&&e.TimerMode==Book.AskAtZero&&e.InOvertime(now);
    }
    void ChooseOvertime(Entry e,TimerChoice choice,DateTime now){
        // Editing, deletion or a restore can invalidate the prompt while it is on screen.
        if(exiting||dialog!=null||!data.Items.Contains(e)||!AwaitingChoice(e,now))return;
        if(choice==TimerChoice.Extend){
            // Restart the countdown from the response, keeping the original plan for reporting.
            long extra=e.Logged+e.Elapsed(now)-e.Estimate*60L+15*60;
            if(extra>Book.MaxExtraSeconds)return;
            BeginChange(e);
            e.ExtraSeconds=extra;
            e.Record("到点后再计 15 分钟",now);
        }else if(choice==TimerChoice.Continue){
            BeginChange(e);
            e.TimerMode=Book.KeepTiming;
            e.Record("到点后继续计时",now);
        }else{
            BeginChange(e);
            data.SetStatus(e,2,now);
        }
        if(overtimeToast!=null)overtimeToast.Close();
        promptedTimer=null;
        Changed();
    }
    FrameworkElement OvertimePanel(Entry e){
        var title=T(e.Title,16,Ink,true);title.ToolTip=e.Title;
        var actions=RightActions(
            Small("继续计时",()=>ChooseOvertime(e,TimerChoice.Continue,DateTime.Now)),
            Small("再计 15 分钟",()=>ChooseOvertime(e,TimerChoice.Extend,DateTime.Now),true),
            Primary("完成",()=>ChooseOvertime(e,TimerChoice.Finish,DateTime.Now)));
        string caption=e.Pomodoro==null?"倒计时已到，仍在计时":"预计专注时间已到，番茄钟仍在运行";
        return Box(Stack(T(caption,13,Blue,true),Space(5),title,Space(12),actions),Paper,14,14,Line);
    }
    Window OvertimeWindow(Entry running){
        var area=SystemParameters.WorkArea;
        var w=new Window{Width=360,Height=120,ShowInTaskbar=false,ShowActivated=false,Topmost=true,
            WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,
            Left=area.Right-376,Top=Math.Max(area.Top,area.Bottom-286),ResizeMode=ResizeMode.NoResize};
        StyleWindow(w);w.Content=OvertimePanel(running);
        return w;
    }
    void CheckOvertime(Entry running,DateTime now){
        bool due=AwaitingChoice(running,now);
        if(!due||running!=promptedTimer){
            if(overtimeToast!=null)overtimeToast.Close();
            promptedTimer=null;
        }
        if(!due||promptedTimer!=null||testing||exiting||dialog!=null)return;
        var w=OvertimeWindow(running);
        promptedTimer=running;overtimeToast=w;
        w.Closed+=delegate{overtimeToast=null;};
        w.Show();
    }
}
}
