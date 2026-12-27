using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Forms=System.Windows.Forms;

namespace Shiguang {
partial class App {
    const string MiniKey="mini-focus";
    const int MiniWidth=328,MiniHeight=132,MiniShortWidth=286,MiniShortHeight=64;
    Window miniFocusWindow;
    Place miniFocusPlace;
    Action<DateTime> miniFocusTick;

    // Keep the chosen monitor on reopen and expansion. If it was unplugged,
    // fall back to the primary work area, just like the other desktop tools.
    static void FitMiniPlace(Place p,Rect[] areas,Rect primary,bool fold=false){
        Rect bounds=new Rect(p.X,p.Y,p.W,p.H),area=primary;
        double best=0;
        foreach(var screen in areas){
            var hit=Rect.Intersect(screen,bounds);
            if(hit.IsEmpty||hit.Width*hit.Height<=best)continue;
            best=hit.Width*hit.Height;area=screen;
        }
        // Pick the screen from the old footprint before expanding across an edge.
        bool compact=(p.H==MiniShortHeight)!=fold;
        p.W=compact?MiniShortWidth:MiniWidth;
        p.H=compact?MiniShortHeight:MiniHeight;
        p.Locked=false;
        if(p.Mode!=1)p.Mode=0;
        FitWidget(p,area,p.W,p.H);
    }
    void FitMiniFocusScreen(bool fold=false){
        var w=miniFocusWindow;var p=miniFocusPlace;
        if(w==null)return;
        FitMiniPlace(p,Forms.Screen.AllScreens.Select(WidgetArea).ToArray(),SystemParameters.WorkArea,fold);
        w.MinWidth=w.Width=p.W;w.MinHeight=w.Height=p.H;
        if(w.IsVisible)Native.PlaceWithoutActivation(w,p);
        else{w.Left=p.X;w.Top=p.Y;}
    }
    void ShowMiniFocus(){
        if(exiting)return;
        if(dialog!=null){dialog.Activate();return;}
        Place p;
        if(!data.Windows.TryGetValue(MiniKey,out p)){
            var area=SystemParameters.WorkArea;
            data.Windows[MiniKey]=p=new Place{X=area.Right-MiniWidth-18,Y=area.Top+24,W=MiniWidth,H=MiniHeight,Mode=1};
        }
        p.Hidden=false;
        RefreshMiniFocus();
        FitMiniFocusScreen();
        if(miniFocusWindow.WindowState==WindowState.Minimized)miniFocusWindow.WindowState=WindowState.Normal;
        Native.Raise(miniFocusWindow,p);
        Save(true);
    }
    void RefreshMiniFocus(){
        if(exiting)return;
        Place p;
        data.Windows.TryGetValue(MiniKey,out p);
        // Restoring a backup can replace every saved Place, even for a visible window.
        if(miniFocusWindow!=null&&(miniFocusPlace!=p||p.Hidden))miniFocusWindow.Close();
        if(p==null||p.Hidden)return;
        if(miniFocusWindow==null){
            var w=new Window{Title="拾光 · 迷你专注",ShowActivated=false,ShowInTaskbar=false,
                WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,
                WindowStartupLocation=WindowStartupLocation.Manual,ResizeMode=ResizeMode.NoResize};
            StyleWindow(w);
            miniFocusWindow=w;miniFocusPlace=p;FitMiniFocusScreen();
            w.PreviewKeyDown+=Shortcuts;
            w.KeyDown+=(s,a)=>{if(a.Key==Key.Escape){a.Handled=true;w.Close();}};
            w.Closed+=delegate{
                miniFocusWindow=null;miniFocusPlace=null;miniFocusTick=null;
                Place current;
                if(!exiting&&data.Windows.TryGetValue(MiniKey,out current)&&current==p&&!p.Hidden){
                    p.Hidden=true;Save(true);
                }
            };
        }
        miniFocusWindow.Topmost=p.Mode==1;
        miniFocusWindow.Content=MiniPanel(miniFocusWindow,p,data.ActiveTask(),out miniFocusTick);
        RefreshMiniFocus(DateTime.Now);
        if(!miniFocusWindow.IsVisible)miniFocusWindow.Show();
    }
    // Do not rebuild the visual tree on a tick. A click or drag may be in progress.
    void RefreshMiniFocus(DateTime now){
        if(miniFocusTick!=null)miniFocusTick(now);
    }
    void ToggleMiniMode(bool fold){
        var p=miniFocusPlace;
        if(fold)FitMiniFocusScreen(true);
        else p.Mode=p.Mode==1?0:1;
        RefreshMiniFocus();Save(true);
    }
    FrameworkElement MiniPanel(Window w,Place p,Entry e,out Action<DateTime> update){
        bool compact=p.H==MiniShortHeight;
        bool running=e!=null&&e.Running!=0;
        var cat=e==null?null:data.Cat(e.Cat);
        string color=cat==null?Blue:cat.Color;
        var dot=Dot(color,8);
        var caption=T(e==null?"迷你专注":running?"连续计时":"进行中 · 未计时",12,Sub,true);
        var title=T(e==null?"暂无进行中的任务":e.Title,compact?13:16,Ink,true);
        var timer=T("",compact?14:26,Blue,true);
        timer.FontFamily=new FontFamily("Segoe UI");
        System.Windows.Documents.Typography.SetNumeralAlignment(timer,FontNumeralAlignment.Tabular);
        var fitTime=new Viewbox{Child=timer,StretchDirection=StretchDirection.DownOnly,
            HorizontalAlignment=HorizontalAlignment.Left};
        CountdownRing ring=null;
        var skip=Btn(compact?(UIElement)Icon("\uE893",14,Blue):T("跳过休息",12,Blue,true),
            ()=>{if(dialog==null&&data.ActiveTask()==e)SkipPomodoroBreak(e);},"跳过休息",Pale,7,6);
        skip.Visibility=Visibility.Collapsed;
        var controls=H();
        if(e!=null){
            if(!running)Add(controls,Btn(compact?(UIElement)Icon("\uE768",14,Blue):T("开始计时",12,Blue,true),
                ()=>{if(dialog==null&&data.ActiveTask()==e)LaunchTimer(e);},"开始计时",Pale,7,6));
            else Add(controls,skip);
            Add(controls,Space(5));
            var done=Btn(compact?(UIElement)Icon("\uE73E",14,"#FFFFFF"):H(Icon("\uE73E",13,"#FFFFFF"),Space(5),T("完成",13,"#FFFFFF",true)),
                ()=>{if(dialog==null&&data.ActiveTask()==e)ChangeStatus(e,2);},"完成当前任务",Accent,compact?7:10,6);
            Add(controls,done);
        }else Add(controls,Btn(compact?(UIElement)Icon("\uE8D1",14,Blue):T("打开计划",13,Blue,true),()=>Open(0),
            "打开计划中心",Pale,9,6));
        var fold=I(compact?"\uE70D":"\uE70E",()=>ToggleMiniMode(true),compact?"展开":"收起");
        var close=I("\uE711",w.Close,"关闭迷你专注，不结束计时");
        var drag=Box(null);MoveHandle(drag,w,p,false);
        drag.ToolTip=e==null?"拖动窗口":e.Title+" · 拖动窗口";
        FrameworkElement body;
        if(compact){
            var digits=G(0,6,-1);Add(digits,caption);Add(digits,fitTime,2);
            var names=G(8,6,-1);Add(names,dot);Add(names,title,2);
            drag.Child=Stack(names,digits);
            body=Pair(drag,H(controls,fold,close));
        }else{
            var label=G(8,7,-1);Add(label,dot);
            Add(label,new Viewbox{Child=caption,StretchDirection=StretchDirection.DownOnly,
                HorizontalAlignment=HorizontalAlignment.Left},2);drag.Child=label;
            var pin=I(p.Mode==1?"\uE77A":"\uE718",()=>ToggleMiniMode(false),p.Mode==1?"取消置顶":"置顶",p.Mode==1?Blue:Sub);
            var rows=Rows(27,30,-1);
            Add(rows,Pair(drag,H(pin,fold,close)));
            if(e==null)Add(rows,title,0,1);
            else{
                var locate=Btn(title,()=>Locate(e),e.Title+" · 点击定位",px:0,py:1);
                locate.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                Add(rows,locate,0,1);
            }
            FrameworkElement counter;
            if(running){
                var row=G(0,0,-1);
                ring=Add(row,new CountdownRing(B(Tint(color,data.Dark?"43":"28")),B(color)){Width=26,Height=26});
                ring.Margin=new Thickness(0,1,8,0);
                Add(row,fitTime,2);counter=row;
            }else counter=T(e==null?"开始计时后自动显示":data.UsePomodoro?"番茄钟":"连续计时",12,Sub);
            Add(rows,Pair(counter,controls),0,2);
            body=rows;
        }
        body.VerticalAlignment=VerticalAlignment.Center;
        var frame=Box(null,Paper,14,0,Line);frame.Margin=new Thickness(7);
        frame.Effect=new DropShadowEffect{Color=B("#142E50").Color,ShadowDepth=2,BlurRadius=10,Opacity=.16};
        body.Margin=new Thickness(20,12,15,12);
        var surface=G();Add(surface,frame);Add(surface,body);
        update=at=>{
            if(!running)return;
            string overall=TimerDisplay(e,at);
            if(e.Pomodoro!=null){
                var phase=e.PomodoroPhase(at);
                caption.Text=compact?phase.Label:"第"+phase.Round+"轮 · "+phase.Label+"   任务"+overall;
                timer.Text=Clock(phase.Remaining);
                timer.Foreground=B(phase.Rest?(data.Dark?"#6EDCC2":"#067C66"):Ink);
                if(ring!=null)ring.SetRemaining(phase.Remaining,phase.Duration);
                skip.Visibility=phase.Rest?Visibility.Visible:Visibility.Collapsed;
            }else{
                int separator=overall.IndexOf(' ');
                caption.Text=(compact?"":"连续计时 · ")+(separator<0?overall:overall.Substring(0,separator));
                timer.Text=separator<0?"":overall.Substring(separator+1);
                timer.Foreground=B(e.InOvertime(at)?Danger:Ink);
                if(ring!=null){
                    long total=e.Estimate*60L+e.ExtraSeconds;
                    ring.Visibility=total>0&&!e.InOvertime(at)?Visibility.Visible:Visibility.Collapsed;
                    if(total>0)ring.SetRemaining(total-e.Logged-e.Elapsed(at),total);
                }
            }
        };
        return surface;
    }
}
}
