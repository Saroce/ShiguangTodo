using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;
namespace Shiguang {
partial class App {
    static readonly string home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ShiguangTodo");
    static string root=home;
    Database db;
    Forms.NotifyIcon tray;
    Dictionary<string,Window> widgets=new Dictionary<string,Window>();
    Dictionary<string,ScrollViewer> scrollers=new Dictionary<string,ScrollViewer>();
    Window main,dialog;
    string filter,deskFilter;
    DateTime selected=DateTime.Today, lastDay=DateTime.Today;
    int page=1,view=1,period=1;
    DateTime from=DateTime.Today.AddDays(-6),until=DateTime.Today;
    bool exiting,testing;
    Dictionary<TextBlock,Entry> clocks=new Dictionary<TextBlock,Entry>();
    DispatcherTimer tick=new DispatcherTimer(),saveTimer=new DispatcherTimer();
    DateTime nextReminderCheck=DateTime.MinValue,lastMinute=DateTime.MinValue;
    [STAThread] static int Main(string[] args){
        var app=new App();
        app.testing=args.Contains("--test")||args.Contains("--smoke");
        if(app.testing)root=Path.Combine(Path.GetDirectoryName(typeof(App).Assembly.Location),"测试");
        bool first;
        using(var mutex=new Mutex(true,app.testing?Guid.NewGuid().ToString():"Local\\Shiguang_Todo_2026",out first)){
            if(!first){Native.ShowExisting(args.Contains("--show"));return 0;}
            try{
                app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
                using(var s=typeof(App).Assembly.GetManifestResourceStream("skin"))
                    app.Resources.MergedDictionaries.Add((ResourceDictionary)System.Windows.Markup.XamlReader.Load(s));
                if(!app.testing)root=Storage.Resolve(home);
                app.db=new Database(root);
                app.data=app.db.Load();
                if(args.Contains("--test")){app.Tests();return 0;}
                if(app.testing){
                    app.data=Book.New();
                    // Simulate an upgrade with previously saved secondary-monitor positions.
                    foreach(var key in pairKeys)app.data.Windows[key]=app.SecondaryTestPlace(key);
                }
                app.RestoreTodoPosition(args);
                app.Initialize();
                if(args.Contains("--show"))app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(app.Reveal));
                if(app.testing)app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(app.Smoke));
                app.Run();return 0;
            }catch(Exception ex){
                try{var log=app.testing?root:home;Directory.CreateDirectory(log);File.WriteAllText(Path.Combine(log,"error.log"),ex.ToString());}catch(IOException){}catch(UnauthorizedAccessException){}
                if(!app.testing)MessageBox.Show("无法运行拾光 Todo\n"+ex.Message+"\n"+root,"拾光 Todo");
                return 1;
            }finally{if(app.tray!=null)app.tray.Dispose();if(app.db!=null)app.db.Dispose();}
        }
    }
    void Initialize(){
        bool firstLaunch=data.Windows.Count==0;
        tray=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(typeof(App).Assembly.Location),Text="拾光 Todo",Visible=true};
        tray.MouseUp+=(s,e)=>{if(e.Button==Forms.MouseButtons.Right)ShowTrayMenu();};
        tray.DoubleClick+=delegate{Open(1);};
        tray.BalloonTipClicked+=delegate{Open(0);};
        main=new Window{Title="拾光 Todo · 计划中心",MinWidth=900,MinHeight=600,
            Width=Math.Min(SystemParameters.WorkArea.Width*.92,1240),Height=Math.Min(SystemParameters.WorkArea.Height*.9,820),
            WindowStartupLocation=WindowStartupLocation.Manual};
        CenterOnPrimary();
        StyleWindow(main);MainWindow=main;
        main.Closing+=(s,e)=>{if(!exiting){e.Cancel=true;main.Hide();}};
        main.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.N && Keyboard.Modifiers==ModifierKeys.Control)Edit(null,selected,filter);};
        var source=(HwndSource)HwndSource.FromHwnd(new WindowInteropHelper(main).EnsureHandle());
        ApplyTheme();
        source.AddHook((IntPtr handle,int msg,IntPtr w,IntPtr l,ref bool handled)=>{
            if(msg==Native.ActivateMessage){Dispatcher.BeginInvoke(new Action(()=>{if(w==new IntPtr(1))Reveal();else Open(1);}));handled=true;}
            if(msg==0x007E||msg==0x001A&&w==new IntPtr(47))
                Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(RefreshScreen));
            return IntPtr.Zero;
        });
        saveTimer.Interval=TimeSpan.FromMilliseconds(500);saveTimer.Tick+=delegate{saveTimer.Stop();Save();};
        PreparePair();
        AddWidget("calendar");AddWidget("todo");
        foreach(var k in data.Pins.ToArray())if(data.Cat(k)!=null)AddWidget(k);
        if(firstLaunch&&!testing)Open(0);
        else if(widgets.Values.All(w=>!w.IsVisible))Open(1);
        Refresh();
        tick.Interval=TimeSpan.FromSeconds(1);tick.Tick+=delegate{Pulse();};tick.Start();
        SessionEnding+=delegate{StopAll();};
        Save();
    }
    void StopAll(){foreach(var e in data.Items)e.Pause(DateTime.Now);Save();}
    void Quit(){
        if(dialog!=null){dialog.Activate();return;}
        exiting=true;tick.Stop();StopAll();tray.Visible=false;
        Shutdown();
    }
    void Save(){
        try{db.Save(data);}
        catch(Exception ex){Notice("无法保存更改","请检查磁盘空间和文件权限。",ex.Message);}
    }
    void Changed(){Save();Refresh();}
    void Refresh(){
        ApplyTheme();
        clocks.Clear();
        foreach(var pair in widgets.ToArray())if(pair.Value.IsVisible)PaintWidget(pair.Key,pair.Value);
        if(main!=null&&main.IsVisible)PaintMain();
    }
    void Pulse(){
        // Show Desktop can put an otherwise visible window behind the shell without minimizing it.
        foreach(var pair in widgets){
            var p=data.Windows[pair.Key];
            if(p.Mode==2&&!p.Hidden&&pair.Value.IsVisible)Native.RecoverDesktop(pair.Value);
        }
        var now=DateTime.Now;
        foreach(var p in clocks)p.Key.Text=Clock(p.Value.Logged+p.Value.Elapsed(now));
        if(lastDay!=now.Date){
            if(selected==lastDay)selected=now.Date;lastDay=now.Date;Refresh();Save();
        }
        if(now>=nextReminderCheck){
            nextReminderCheck=now.AddSeconds(10);
            var due=data.Items.Where(e=>e.Status<2&&!e.Notified&&e.Remind>=0&&e.Start>=0&&
                Book.Date(e.Day).AddMinutes(e.Start-e.Remind)<=now && Book.Date(e.Day).AddMinutes(e.Start+Math.Max(e.Estimate,15))>=now).ToList();
            if(due.Count>0){
                tray.ShowBalloonTip(10000,"拾光 · 计划提醒",string.Join("\n",due.Select(e=>HM(e.Start)+"  "+e.Title)),Forms.ToolTipIcon.Info);
                foreach(var e in due)e.Notified=true;Save();
            }
            if(now.Hour!=lastMinute.Hour||now.Minute!=lastMinute.Minute){
                lastMinute=now;
                if(main.IsVisible && (page==2 || (page==1&&view==1)))Refresh();
            }
        }
    }
    void SelectDay(DateTime d){selected=d.Date;Refresh();}
    void CenterOnPrimary(){
        var a=SystemParameters.WorkArea;
        main.Left=a.Left+Math.Max(0,(a.Width-main.Width)/2);
        main.Top=a.Top+Math.Max(0,(a.Height-main.Height)/2);
    }
    void Open(int which){
        if(dialog!=null){dialog.Activate();return;}
        page=which;if(which==0)selected=DateTime.Today;
        if((!main.IsVisible||main.WindowState==WindowState.Minimized)&&
            !SystemParameters.WorkArea.Contains(new Point(main.Left+80,main.Top+32))){
            main.WindowState=WindowState.Normal;
            CenterOnPrimary();
        }
        if(!main.IsVisible)main.Show();
        if(main.WindowState==WindowState.Minimized)main.WindowState=WindowState.Normal;
        Refresh();main.Activate();
    }
    static readonly string[] pairKeys={"calendar","todo"};
    void ResetBounds(string key){
        var p=data.Windows[key];var d=DefaultPlace(key);
        p.X=d.X;p.Y=d.Y;p.W=d.W;p.H=d.H;
    }
    // Optional launch-time layout recovery. Coordinates are physical screen pixels.
    void RestoreTodoPosition(string[] args){
        int i=Array.IndexOf(args,"--todo-position");
        int x,y;Place p;
        if(i<0||i+2>=args.Length||!int.TryParse(args[i+1],out x)||!int.TryParse(args[i+2],out y)
            ||!data.Windows.TryGetValue("todo",out p))return;
        var dpi=VisualTreeHelper.GetDpi(new DrawingVisual());
        var bounds=new Rect(x/dpi.DpiScaleX,y/dpi.DpiScaleY,p.W,p.H);
        if(SystemParameters.WorkArea.Contains(bounds)){p.X=bounds.X;p.Y=bounds.Y;}
    }
    bool PreparePair(bool showingBoth=false){
        var area=SystemParameters.WorkArea;
        foreach(var k in pairKeys)if(!data.Windows.ContainsKey(k))data.Windows[k]=DefaultPlace(k);
        var a=data.Windows["calendar"];var b=data.Windows["todo"];
        var ra=new Rect(a.X,a.Y,a.W,a.H);var rb=new Rect(b.X,b.Y,b.W,b.H);
        if(!showingBoth&&(a.Hidden||b.Hidden)){
            if(!area.Contains(ra))ResetBounds("calendar");
            if(!area.Contains(rb))ResetBounds("todo");
            return !area.Contains(ra)||!area.Contains(rb);
        }
        var overlap=Rect.Intersect(ra,rb);
        if(area.Contains(ra)&&area.Contains(rb)&&(overlap.Width<=24||overlap.Height<=24))return false;
        foreach(var k in pairKeys)ResetBounds(k);
        return true;
    }
    void RefreshScreen(){
        if(exiting||widgets.Count<2)return;
        bool moved=PreparePair();
        foreach(var k in widgets.Keys){
            var p=data.Windows[k];
            if(pairKeys.Contains(k)){if(!moved)continue;}
            else if(!SystemParameters.WorkArea.Contains(new Rect(p.X,p.Y,p.W,p.H)))ResetBounds(k);
            else continue;
            if(!p.Hidden&&widgets[k].IsVisible)Native.PlaceWithoutActivation(widgets[k],p);
        }
        Save();
    }
    void Reveal(){ShowPair(false);}
    void DockPair(){ShowPair(true);}
    void ShowPair(bool dock){
        if(dialog!=null){dialog.Activate();return;}
        PreparePair(true);
        if(dock&&main.IsVisible)main.WindowState=WindowState.Minimized;
        foreach(var k in pairKeys){
            var w=widgets[k];var p=data.Windows[k];
            p.Hidden=false;
            if(dock)p.Mode=2;
            if(w.WindowState==WindowState.Minimized)w.WindowState=WindowState.Normal;
            if(!w.IsVisible)w.Show();
            ApplyMode(k);
        }
        Changed();
    }
    Place DefaultPlace(string k){
        return PlaceIn(k,SystemParameters.WorkArea);
    }
    Place PlaceIn(string k,Rect a){
        double w=Math.Min(448,Math.Max(362,a.Width*.29)),h=Math.Min(464,Math.Max(362,a.Height*.45));
        bool column=a.Height>=2*h+48;
        if(!column)w=Math.Max(360,Math.Min(w,(a.Width-46)/2));
        double x=a.Right-w-16,y=a.Top+18;
        if(k=="calendar"&&!column)x-=w+14;
        if(k=="todo"&&column)y+=h+12;
        if(k!="calendar"&&k!="todo"){x=Math.Min(a.Right-w-10,a.Left+30+24*data.Pins.IndexOf(k));y+=40;}
        return new Place{X=Math.Max(a.Left,x),Y=y,W=w,H=Math.Max(k=="calendar"?365:320,h),Mode=2};
    }
    void AddWidget(string k){
        if(widgets.ContainsKey(k))return;
        if(!data.Windows.ContainsKey(k))data.Windows[k]=DefaultPlace(k);
        var p=data.Windows[k];
        if(!SystemParameters.WorkArea.Contains(new Rect(p.X,p.Y,p.W,p.H)))ResetBounds(k);
        var w=new Window{Title=k=="calendar"?"拾光 · 月历":k=="todo"?"拾光 · 便签":data.Cat(k).Name+" · 拾光",
            WindowStyle=WindowStyle.None,AllowsTransparency=true,ShowInTaskbar=false,Background=Brushes.Transparent,
            ResizeMode=ResizeMode.NoResize,MinWidth=360,MinHeight=k=="calendar"?365:320,Width=p.W,Height=p.H,Left=p.X,Top=p.Y};
        StyleWindow(w);widgets[k]=w;
        w.ShowActivated=false;
        w.StateChanged+=delegate{
            if(!exiting&&w.WindowState==WindowState.Minimized&&p.Mode==2&&!p.Hidden)
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                    if(!exiting&&w.IsVisible&&!p.Hidden&&p.Mode==2)Native.RecoverDesktop(w);
                }));
        };
        w.Closing+=(s,e)=>{if(!exiting){e.Cancel=true;HideWidget(k);}};
        if(!p.Hidden){w.Show();PaintWidget(k,w);ApplyMode(k);}
    }
    void HideWidget(string k){
        var w=widgets[k];data.Windows[k].Hidden=true;w.Hide();
        if(data.Pins.Remove(k)){
            widgets.Remove(k);scrollers.Remove(k);
            if(main.IsVisible)PaintMain();
        }
        Save();
    }
    void Pin(string k){
        if(!data.Pins.Contains(k))data.Pins.Add(k);
        if(data.Windows.ContainsKey(k))data.Windows[k].Hidden=false;
        AddWidget(k);widgets[k].Show();ApplyMode(k);Changed();
    }
    void ApplyMode(string k){
        var w=widgets[k];var p=data.Windows[k];
        w.Topmost=p.Mode==1;
        if(w.IsVisible&&!p.Hidden)Native.Raise(w,p);
    }
    void MoveHandle(FrameworkElement h,Window w,Place p,bool resize){
        Point start=new Point();double x=0,y=0;bool moving=false;
        h.Cursor=p.Locked?Cursors.Arrow:resize?Cursors.SizeNWSE:Cursors.SizeAll;
        h.MouseLeftButtonDown+=(s,e)=>{
            if(p.Locked||e.Handled)return;
            start=h.PointToScreen(e.GetPosition(h));x=resize?w.Width:p.X;y=resize?w.Height:p.Y;
            moving=true;h.CaptureMouse();e.Handled=true;
        };
        h.MouseMove+=(s,e)=>{
            if(!moving||!h.IsMouseCaptured)return;
            var diff=h.PointToScreen(e.GetPosition(h))-start;
            diff=PresentationSource.FromVisual(w).CompositionTarget.TransformFromDevice.Transform(diff);
            var area=SystemParameters.WorkArea;
            if(resize){
                w.Width=p.W=Math.Max(w.MinWidth,Math.Min(area.Right-p.X,x+diff.X));
                w.Height=p.H=Math.Max(w.MinHeight,Math.Min(area.Bottom-p.Y,y+diff.Y));
            }
            else{
                p.X=Math.Max(area.Left,Math.Min(x+diff.X,area.Right-p.W));
                p.Y=Math.Max(area.Top,Math.Min(y+diff.Y,area.Bottom-p.H));
                Native.Move(w,p.X,p.Y);
            }
            saveTimer.Stop();saveTimer.Start();
        };
        h.MouseLeftButtonUp+=delegate{if(moving){moving=false;h.ReleaseMouseCapture();}};
    }
}
static class Native {
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int attribute,ref int value,int size);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr handle);
    public static void TitleTheme(Window w,bool dark){
        var h=new WindowInteropHelper(w).Handle;
        if(h==IntPtr.Zero)return;
        int v=dark?1:0;
        if(DwmSetWindowAttribute(h,20,ref v,4)!=0)DwmSetWindowAttribute(h,19,ref v,4);
    }
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr w,int command);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr w,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr w,System.Text.StringBuilder name,int count);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr w,IntPtr after,int x,int y,int cx,int cy,int flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w,out RectI r);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(System.Drawing.Point p);
    public static bool VisibleAtTitle(Window win){
        var h=new WindowInteropHelper(win).Handle;RectI r;
        return IsWindowVisible(h)&&GetWindowRect(h,out r)&&WindowFromPoint(new System.Drawing.Point(r.left+65,r.top+42))==h;
    }
    public static void PlaceWithoutActivation(Window w,Place p){Position(w,p,false);}
    public static void Raise(Window w,Place p){Position(w,p,true);}
    static void Position(Window w,Place p,bool raise){
        var h=new WindowInteropHelper(w).Handle;
        var transform=PresentationSource.FromVisual(w).CompositionTarget.TransformToDevice;
        var pos=transform.Transform(new Point(p.X,p.Y));
        var size=transform.Transform(new Vector(p.W,p.H));
        // Explicit show/dock requests must get above the former foreground window,
        // even while the settings window is still animating out.
        SetWindowPos(h,raise?new IntPtr(-1):IntPtr.Zero,(int)Math.Round(pos.X),(int)Math.Round(pos.Y),(int)Math.Round(size.X),(int)Math.Round(size.Y),raise?0x40:0x14);
        if(raise&&p.Mode!=1)SetWindowPos(h,new IntPtr(-2),0,0,0,0,0x03);
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string cls,string name);
    [DllImport("user32.dll")] static extern int RegisterWindowMessage(string s);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
    struct RectI {public int left,top,right,bottom;}
    public static int ActivateMessage=RegisterWindowMessage("Shiguang.Todo.Open.1");
    public static void ShowExisting(bool show){var h=FindWindow(null,"拾光 Todo · 计划中心");if(h!=IntPtr.Zero)PostMessage(h,ActivateMessage,new IntPtr(show?1:0),IntPtr.Zero);}
    public static void Move(Window w,double x,double y){
        var h=new WindowInteropHelper(w).Handle;
        var p=PresentationSource.FromVisual(w).CompositionTarget.TransformToDevice.Transform(new Point(x,y));
        SetWindowPos(h,IntPtr.Zero,(int)Math.Round(p.X),(int)Math.Round(p.Y),0,0,0x15);
    }
    // Keep WPF layered windows top-level. Reparenting into Explorer can leave
    // them hit-testable inside DefView but absent from the composed desktop.
    public static void RecoverDesktop(Window win){
        var h=new WindowInteropHelper(win).Handle;
        if(h==IntPtr.Zero||!IsWindowVisible(h))return;
        if(IsIconic(h))ShowWindow(h,4); // SW_SHOWNOACTIVATE
        RectI r;if(!GetWindowRect(h,out r))return;
        var hit=WindowFromPoint(new System.Drawing.Point(r.left+65,r.top+42));
        if(hit==h||hit==IntPtr.Zero)return;
        var shell=GetAncestor(hit,2);
        var cls=new System.Text.StringBuilder(64);GetClassName(shell,cls,cls.Capacity);
        if(cls.ToString()!="Progman"&&cls.ToString()!="WorkerW")return;
        // Insert right above the shell, leaving other foreground apps undisturbed.
        var above=GetWindow(shell,3);
        if(above!=h)SetWindowPos(h,above,0,0,0,0,0x13);
    }
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint command);
}
}
