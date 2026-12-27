using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;

namespace Shiguang {
partial class App {
    FrameworkElement PomodoroSetting(){
        var mode=Combo(new[]{"连续计时","番茄钟"},data.UsePomodoro?1:0);
        mode.Width=144;AutomationProperties.SetName(mode,"默认计时方式");
        mode.SelectionChanged+=delegate{
            if(mode.SelectedIndex<0)return;
            data.UsePomodoro=mode.SelectedIndex==1;
            Changed();
        };
        var r=data.Rhythm;
        var details=WrapText("专注 "+r.Focus+" 分钟，短休息 "+r.Short+" 分钟，每 "+r.Rounds+
            " 轮长休息 "+r.Long+" 分钟。右键任务可单独切换计时方式。阶段切换沿用计时结束弹窗和提示音设置。",12,Sub);
        return Stack(SettingRow("\uE823","默认计时方式",H(Small("设置番茄钟",EditRhythm,true),Space(10),mode)),Space(6),details);
    }
    void EditRhythm(){
        var w=Form("番茄钟",504);
        var r=data.Rhythm;
        var focus=Input(r.Focus.ToString(),3);var rest=Input(r.Short.ToString(),2);
        var longer=Input(r.Long.ToString(),3);var rounds=Input(r.Rounds.ToString(),2);
        string[] labels={"专注时长","短休息","长休息","长休息间隔"};
        var fields=new[]{focus,rest,longer,rounds};
        for(int i=0;i<fields.Length;i++)AutomationProperties.SetName(fields[i],labels[i]);
        var message=WrapText("",13,Blue,true);
        var preview=Stack(message);
        var body=Stack(WrapText("按节奏自动交替。休息不计入实际用时，达到预计专注时长时按归零设置处理。",14,Sub),
            Two(Field(labels[0],WithSuffix(focus,T("分钟",13,Sub))),Field(labels[1],WithSuffix(rest,T("分钟",13,Sub)))),
            Two(Field(labels[2],WithSuffix(longer,T("分钟",13,Sub))),Field(labels[3],WithSuffix(rounds,T("轮",13,Sub)))),
            Space(16),Box(preview,Pale,10,13),Space(12),
            WrapText("从下次开始计时起生效。程序退出或电脑休眠期间，已开始的番茄钟仍按原节奏推算。",12,Sub));
        var draft=new PomodoroRhythm();
        var save=Primary("保存节奏",()=>{data.Rhythm=draft;w.Close();Changed();});
        Action update=()=>{
            string error=null;
            if(!int.TryParse(focus.Text,out draft.Focus)||draft.Focus<1||draft.Focus>180)error="专注时长请填写 1 至 180 分钟。";
            else if(!int.TryParse(rest.Text,out draft.Short)||draft.Short<1||draft.Short>60)error="短休息请填写 1 至 60 分钟。";
            else if(!int.TryParse(longer.Text,out draft.Long)||draft.Long<draft.Short||draft.Long>120)error="长休息须在 "+draft.Short+" 至 120 分钟之间。";
            else if(!int.TryParse(rounds.Text,out draft.Rounds)||draft.Rounds<1||draft.Rounds>12)error="每 1 至 12 轮安排一次长休息。";
            save.IsEnabled=error==null;
            message.Foreground=B(error==null?Blue:Danger);
            int work=draft.Focus*draft.Rounds;
            message.Text=error??("一组 "+draft.Rounds+" 轮，共专注 "+work+" 分钟，含休息共 "+
                (work+(draft.Rounds-1)*draft.Short+draft.Long)+" 分钟。");
        };
        foreach(var field in fields)field.TextChanged+=delegate{update();};
        update();
        var reset=Small("恢复默认",()=>{
            var d=new PomodoroRhythm();
            focus.Text=d.Focus.ToString();rest.Text=d.Short.ToString();longer.Text=d.Long.ToString();rounds.Text=d.Rounds.ToString();
        });
        Present(w,body,Pair(reset,RightActions(CancelButton(w),save)),"\uE916",Blue,Pale);
    }
    FrameworkElement PomodoroPanel(Entry e,string color,DateTime now,bool full=false){
        var dial=G();
        var ring=Add(dial,new CountdownRing(B(Tint(color,data.Dark?"44":"30")),B(color)));
        ring.Width=ring.Height=full?56:40;
        var round=Add(dial,T("",full?16:13,Ink,true));round.HorizontalAlignment=HorizontalAlignment.Center;
        var digits=T("",full?29:23,Ink,true);digits.FontFamily=new FontFamily("Segoe UI");
        System.Windows.Documents.Typography.SetNumeralAlignment(digits,FontNumeralAlignment.Tabular);
        var label=T("",12,Sub);
        var view=new Viewbox{Child=digits,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Left};
        var readout=Stack(view,label);readout.VerticalAlignment=VerticalAlignment.Center;
        var summary=T("",12,Sub);var end=T("",12,Sub);
        summary.HorizontalAlignment=end.HorizontalAlignment=HorizontalAlignment.Right;
        var skip=Small("跳过休息",()=>SkipPomodoroBreak(e),true);
        skip.HorizontalAlignment=HorizontalAlignment.Right;
        var right=Stack(summary,Space(2),end,skip);right.VerticalAlignment=VerticalAlignment.Center;
        var body=G(0,10,-1,6,0);
        if(!full)body.Margin=new Thickness(3,4,2,1);
        Add(body,dial);Add(body,readout,2);Add(body,right,4);
        string expected=e.Estimate==0?"手动完成":ExpectedFinish(e);
        Action<DateTime> update=at=>{
            if(e.Pomodoro==null)return;
            var phase=e.PomodoroPhase(at);
            round.Text=phase.Round>99?"99+":phase.Round.ToString();
            ring.SetRemaining(phase.Remaining,phase.Duration);
            label.Text="第 "+phase.Round+" 轮 · "+phase.Label;
            digits.Text=Clock(phase.Remaining);
            digits.Foreground=B(phase.Rest?(data.Dark?"#6EDCC2":"#067C66"):Ink);
            summary.Text="任务"+TimerDisplay(e,at);
            summary.Foreground=B(e.InOvertime(at)?Danger:Sub);
            end.Text=e.InOvertime(at)?"请手动完成":expected;
            end.Visibility=phase.Rest?Visibility.Collapsed:Visibility.Visible;
            skip.Visibility=phase.Rest?Visibility.Visible:Visibility.Collapsed;
            dial.ToolTip="番茄钟 · "+label.Text+" · 本次专注 "+SpanText(phase.Worked);
        };
        update(now);
        body.Loaded+=delegate{clockTick+=update;};
        body.Unloaded+=delegate{clockTick-=update;};
        return body;
    }
    void SkipPomodoroBreak(Entry e){
        if(exiting||dialog!=null||e==null||!data.Items.Contains(e)||e.Pomodoro==null)return;
        var now=DateTime.Now;
        if(!e.PomodoroPhase(now).Rest)return;
        BeginChange(e);
        if(!e.SkipBreak(now)){pending=null;return;}
        observedRun=null;Changed();
    }
    PomodoroRun observedRun;
    long observedPhase;
    void CheckPomodoroPhase(Entry e,DateTime now){
        if(e==null||e.Pomodoro==null){observedRun=null;return;}
        var phase=e.PomodoroPhase(now);
        long id=phase.Round*2+(phase.Rest?1:0);
        bool changed=observedRun==e.Pomodoro&&id>observedPhase;
        observedRun=e.Pomodoro;observedPhase=id;
        if(changed&&!AwaitingChoice(e,now))FinishNotice(e,"第 "+phase.Round+" 轮 · "+phase.Label+"   "+Clock(phase.Remaining));
    }
}
}
