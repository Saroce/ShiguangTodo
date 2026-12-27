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
    event Action<DateTime> clockTick;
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
                if(!app.testing)app.CheckEmergencyCopies();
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
            }finally{
                app.mobileService.Dispose();
                if(app.tray!=null)app.tray.Dispose();if(app.db!=null)app.db.Dispose();
            }
        }
    }
    void Initialize(){
        PurgeExpired(DateTime.Now);data.CompleteDue(DateTime.Now);
        bool firstLaunch=data.Windows.Count==0;
        tray=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(typeof(App).Assembly.Location),Text="拾光 Todo",Visible=true};
        tray.MouseUp+=(s,e)=>{if(e.Button==Forms.MouseButtons.Right)ShowTrayMenu();};
        tray.DoubleClick+=delegate{Open(1);};
        tray.BalloonTipClicked+=delegate{OpenReminders();};
        main=new Window{Title="拾光 Todo · 计划中心",MinWidth=900,MinHeight=600,
            Width=Math.Min(SystemParameters.WorkArea.Width*.92,1240),Height=Math.Min(SystemParameters.WorkArea.Height*.9,820),
            WindowStartupLocation=WindowStartupLocation.Manual};
        CenterOnPrimary();
        StyleWindow(main);MainWindow=main;
        main.Closing+=(s,e)=>{if(!exiting){e.Cancel=true;main.Hide();}};
        bool minimized=false;
        main.StateChanged+=delegate{
            bool restored=minimized&&main.WindowState!=WindowState.Minimized;
            minimized=main.WindowState==WindowState.Minimized;
            if(restored&&page==1&&view==1){weekScroll=null;PaintMain();}
        };
        main.PreviewKeyDown+=Shortcuts;
        var source=(HwndSource)HwndSource.FromHwnd(new WindowInteropHelper(main).EnsureHandle());
        ApplyTheme();
        source.AddHook((IntPtr handle,int msg,IntPtr w,IntPtr l,ref bool handled)=>{
            if(msg==Native.ActivateMessage){Dispatcher.BeginInvoke(new Action(()=>{if(w==new IntPtr(1))Reveal();else Open(1);}));handled=true;}
            if(msg==0x007E||msg==0x001A&&w==new IntPtr(47))
                Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(RefreshScreen));
            return IntPtr.Zero;
        });
        InitHotkey(source);
        saveTimer.Interval=TimeSpan.FromMilliseconds(500);saveTimer.Tick+=delegate{saveTimer.Stop();Save(true);};
        PreparePair();
        AddWidget("calendar");AddWidget("todo");
        foreach(var k in data.Pins.ToArray())if(data.Cat(k)!=null)AddWidget(k);
        if(firstLaunch&&!testing)Open(0);
        else if(widgets.Values.All(w=>!w.IsVisible))Open(1);
        Refresh();
        tick.Interval=TimeSpan.FromSeconds(1);tick.Tick+=delegate{Pulse();};tick.Start();
        SessionEnding+=(s,e)=>{
            data.CompleteDue(DateTime.Now);
            if(!Save(false,true)){
                try{Database.Export(data,Path.Combine(testing?root:home,"应急备份-"+DateTime.Now.ToString("yyyyMMddHHmmss")+".db"));}
                catch(Exception){e.Cancel=true;ShowSaveError(false);}
            }
        };
        Save();
        InitMobileSync();
    }
    void Quit(){
        if(dialog!=null){dialog.Activate();return;}
        data.CompleteDue(DateTime.Now);
        if(!Save(false,true)&&!ShowSaveError(true))return;
        exiting=true;tick.Stop();saveTimer.Stop();tray.Visible=false;
        Shutdown();
    }
    void Changed(){
        var edit=pending;RememberChange();Save();RefreshAffected(edit);
    }
    void TickTimers(DateTime now){
        var running=data.Items.FirstOrDefault(e=>e.Running!=0);
        if(running!=null&&data.CompleteDue(now)){
            ClearUndo();Changed();RefreshDailyDialogs();FinishNotice(running);
        }
        else if(clockTick!=null)clockTick(now);
        CheckOvertime(running,now);
        CheckPomodoroPhase(running,now);
        RefreshMiniFocus(now);
    }
    void RefreshDailyDialogs(){
        if(refreshFocus!=null)refreshFocus();
        if(refreshReminders!=null)refreshReminders();
        if(refreshSubtasks!=null)refreshSubtasks();
        if(refreshCapture!=null)refreshCapture();
        if(refreshHabitHistory!=null)refreshHabitHistory();
    }
    void Refresh(){RefreshAffected(null);}
    void RefreshAffected(EditFrame edit){
        ApplyTheme();
        var changed=edit==null?null:edit.Before.Concat(data.Items.Where(t=>edit.Ids.Contains(t.Id))).ToList();
        bool all=changed==null||lastRenderDay!=selected||changed.Any(t=>t.Status==1||t.ParentId!=null);
        lastRenderDay=selected;
        data.Render(()=>{
            foreach(var pair in widgets.ToArray()){
                if(!pair.Value.IsVisible)continue;
                // The main note also shows hidden tasks and today's cross-date focus count.
                if(!all&&pair.Key!="calendar"&&!changed.Any(t=>pair.Key=="todo"?
                    t.Day==Book.Key(selected)||t.FocusDay==Book.Key(DateTime.Today):
                    t.Day==Book.Key(selected)&&pair.Key==t.Cat))continue;
                PaintWidget(pair.Key,pair.Value);
            }
            if(main!=null&&main.IsVisible)PaintMain();
            RefreshMiniFocus();
        });
    }
    DateTime lastRenderDay;
    void Pulse(){
        // Show Desktop can put an otherwise visible window behind the shell without minimizing it.
        foreach(var pair in widgets){
            var p=data.Windows[pair.Key];
            if(p.Mode==2&&!p.Hidden&&pair.Value.IsVisible)Native.RecoverDesktop(pair.Value);
        }
        var now=DateTime.Now;
        TickTimers(now);
        if(lastDay!=now.Date){
            if(selected==lastDay)selected=now.Date;lastDay=now.Date;PurgeExpired(now);Refresh();RefreshDailyDialogs();Save();
        }
        if(now>=nextReminderCheck||nextReminderCheck>now.AddSeconds(10)){
            nextReminderCheck=now.AddSeconds(10);
            CheckReminders(now);
            if(now.Hour!=lastMinute.Hour||now.Minute!=lastMinute.Minute){
                lastMinute=now;
                if(main.IsVisible&&dialog==null&&Mouse.Captured==null){
                    if(page==2)RefreshStatistics();
                    if(page==1&&view==1&&data.Items.Any(e=>e.Running!=0&&(e.Estimate==0||e.InOvertime(now))))PaintMain();
                    if(main.IsActive)MaybeCarry();
                }
            }
        }
        MobileSyncTick();
    }
    void SelectDay(DateTime d){selected=d.Date;Refresh();}
    void CenterOnPrimary(){
        var a=SystemParameters.WorkArea;
        main.Left=a.Left+Math.Max(0,(a.Width-main.Width)/2);
        main.Top=a.Top+Math.Max(0,(a.Height-main.Height)/2);
    }
    void Open(int which){
        if(dialog!=null){dialog.Activate();return;}
        weekScroll=null;
        page=which;if(which==0)selected=DateTime.Today;
        if((!main.IsVisible||main.WindowState==WindowState.Minimized)&&
            !SystemParameters.WorkArea.Contains(new Point(main.Left+80,main.Top+32))){
            main.WindowState=WindowState.Normal;
            CenterOnPrimary();
        }
        if(!main.IsVisible)main.Show();
        if(main.WindowState==WindowState.Minimized)main.WindowState=WindowState.Normal;
        Refresh();main.Activate();
        if(which<2&&!testing)Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(MaybeCarry));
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
        // A work-area notification (e.g. a taskbar change) isn't a request to dock.
        var areas=Forms.Screen.AllScreens.Select(WidgetArea).ToArray();
        bool moved=pairKeys.Any(k=>!FitsScreen(data.Windows[k],areas))&&PreparePair();
        foreach(var k in widgets.Keys){
            var p=data.Windows[k];
            if(pairKeys.Contains(k)){if(!moved)continue;}
            else if(!FitsScreen(p,areas))ResetBounds(k);
            else continue;
            if(!p.Hidden&&widgets[k].IsVisible)Native.PlaceWithoutActivation(widgets[k],p);
        }
        FitMiniFocusScreen();
        Save(true);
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
        var area=SystemParameters.WorkArea;
        var p=PlaceIn(k,area);
        // Keep the smoke windows clear of the user's pinned widgets on the right.
        if(testing&&main!=null&&pairKeys.Contains(k))p.X=area.Left+(area.Right-p.X-p.W);
        return p;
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
    void AddWidget(string k,bool keepDisplay=false){
        if(widgets.ContainsKey(k))return;
        if(!data.Windows.ContainsKey(k))data.Windows[k]=DefaultPlace(k);
        var p=data.Windows[k];
        bool visible=keepDisplay?FitsScreen(p,Forms.Screen.AllScreens.Select(WidgetArea).ToArray()):
            SystemParameters.WorkArea.Contains(new Rect(p.X,p.Y,p.W,p.H));
        if(!visible)ResetBounds(k);
        var w=new Window{Title=k=="calendar"?"拾光 · 月历":k=="todo"?"拾光 · 便签":data.Cat(k).Name+" · 拾光",
            WindowStyle=WindowStyle.None,AllowsTransparency=true,ShowInTaskbar=false,Background=Brushes.Transparent,
            ResizeMode=ResizeMode.NoResize,MinWidth=360,MinHeight=k=="calendar"?365:320,Width=p.W,Height=p.H,Left=p.X,Top=p.Y};
        StyleWindow(w);widgets[k]=w;
        w.PreviewKeyDown+=Shortcuts;
        w.ShowActivated=false;
        w.StateChanged+=delegate{
            if(!exiting&&w.WindowState==WindowState.Minimized&&p.Mode==2&&!p.Hidden)
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                    if(!exiting&&w.IsVisible&&!p.Hidden&&p.Mode==2)Native.RecoverDesktop(w);
                }));
        };
        w.Closing+=(s,e)=>{
            if(exiting||!widgets.ContainsKey(k)||widgets[k]!=w)return;
            if(pairKeys.Contains(k)){e.Cancel=true;HideWidget(k);}
            else RemovePinned(k,w,false);
        };
        if(!p.Hidden){w.Show();PaintWidget(k,w);ApplyMode(k);}
    }
    void HideWidget(string k){
        var w=widgets[k];data.Windows[k].Hidden=true;w.Hide();
        if(data.Pins.Contains(k))RemovePinned(k,w,true);
        else Save(true);
    }
    void RemovePinned(string k,Window w,bool close){
        data.Windows[k].Hidden=true;
        data.Pins.Remove(k);widgets.Remove(k);scrollers.Remove(k);
        w.Content=null;if(close)w.Close();
        if(main!=null&&main.IsVisible)PaintMain();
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
    // The manifest uses system DPI. Screen coordinates are pixels, Place uses WPF units.
    static Rect WidgetArea(Forms.Screen screen){
        var a=screen.WorkingArea;
        var dpi=VisualTreeHelper.GetDpi(new DrawingVisual());
        return new Rect(a.Left/dpi.DpiScaleX,a.Top/dpi.DpiScaleY,a.Width/dpi.DpiScaleX,a.Height/dpi.DpiScaleY);
    }
    static bool FitsScreen(Place p,Rect[] areas){
        var bounds=new Rect(p.X,p.Y,p.W,p.H);
        return areas.Any(a=>a.Contains(bounds));
    }
    static void FitWidget(Place p,Rect area,double minW,double minH){
        p.W=Math.Max(minW,Math.Min(p.W,area.Width));
        p.H=Math.Max(minH,Math.Min(p.H,area.Height));
        p.X=Math.Max(area.Left,Math.Min(p.X,area.Right-p.W));
        p.Y=Math.Max(area.Top,Math.Min(p.Y,area.Bottom-p.H));
    }
    static void DropWidget(Window w,Place p,Point position,System.Drawing.Point cursor){
        p.X=position.X;p.Y=position.Y;
        FitWidget(p,WidgetArea(Forms.Screen.FromPoint(cursor)),w.MinWidth,w.MinHeight);
        w.Width=p.W;w.Height=p.H;
        Native.PlaceWithoutActivation(w,p);
    }
    static void ResizeWidget(Window w,Place p,Point requested,Rect area){
        w.Width=p.W=Math.Max(w.MinWidth,Math.Min(area.Right-p.X,requested.X));
        w.Height=p.H=Math.Max(w.MinHeight,Math.Min(area.Bottom-p.Y,requested.Y));
    }
    void MoveHandle(FrameworkElement h,Window w,Place p,bool resize){
        System.Drawing.Point start=new System.Drawing.Point();
        Point origin=new Point();bool moving=false;Rect area=Rect.Empty;
        Func<System.Drawing.Point,Point> target=cursor=>origin+
            PresentationSource.FromVisual(w).CompositionTarget.TransformFromDevice.Transform(
                new Vector(cursor.X-start.X,cursor.Y-start.Y));
        h.Cursor=p.Locked?Cursors.Arrow:resize?Cursors.SizeNWSE:Cursors.SizeAll;
        h.MouseLeftButtonDown+=(s,e)=>{
            if(p.Locked||e.Handled)return;
            start=Forms.Cursor.Position;origin=resize?new Point(w.Width,w.Height):new Point(p.X,p.Y);
            if(resize)area=WidgetArea(Forms.Screen.FromPoint(start));
            moving=h.CaptureMouse();e.Handled=true;
        };
        h.MouseMove+=(s,e)=>{
            if(!moving||!h.IsMouseCaptured)return;
            var next=target(Forms.Cursor.Position);
            if(resize){
                ResizeWidget(w,p,next,area);
                saveTimer.Stop();saveTimer.Start();
            }
            // Follow the pointer across monitor edges. Only constrain the final drop.
            else Native.Move(w,next.X,next.Y);
        };
        h.MouseLeftButtonUp+=delegate{if(moving)h.ReleaseMouseCapture();};
        h.LostMouseCapture+=delegate{
            if(!moving)return;
            moving=false;
            if(resize||exiting)return;
            var cursor=Forms.Cursor.Position;
            DropWidget(w,p,target(cursor),cursor);
            saveTimer.Stop();saveTimer.Start();
        };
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
