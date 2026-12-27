using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using Forms=System.Windows.Forms;
namespace Shiguang {
partial class App {
    Place SecondaryTestPlace(string k){
        var screen=Forms.Screen.AllScreens.FirstOrDefault(s=>!s.Primary);
        if(screen!=null)return PlaceIn(k,WidgetArea(screen));
        var p=DefaultPlace(k);p.X=55000;return p;
    }
    void CheckSecondaryDrop(string k){
        var screen=Forms.Screen.AllScreens.FirstOrDefault(s=>!s.Primary);
        if(screen==null)return;
        var w=widgets[k];var p=data.Windows[k];var original=new Point(p.X,p.Y);
        var size=new Point(p.W,p.H);
        var area=WidgetArea(screen);
        var drop=new Point(area.Left+10,area.Top+10);
        var cursor=new System.Drawing.Point(screen.WorkingArea.Left+65,screen.WorkingArea.Top+42);
        DropWidget(w,p,drop,cursor);
        RefreshScreen();
        var handle=new System.Windows.Interop.WindowInteropHelper(w).Handle;
        Assert(Forms.Screen.FromHandle(handle).Equals(screen)&&p.X==drop.X&&p.Y==drop.Y,
            "secondary drop survives work area refresh: "+k);
        ResizeWidget(w,p,new Point(area.Width+20,area.Height+20),area);
        Assert(Math.Abs(p.X+p.W-area.Right)<.01&&Math.Abs(p.Y+p.H-area.Bottom)<.01,
            "resize respects secondary work area: "+k);
        p.W=size.X;p.H=size.Y;
        DropWidget(w,p,original,Forms.Screen.PrimaryScreen.WorkingArea.Location);
        Assert(Forms.Screen.FromHandle(handle).Primary&&OnPrimary(p),"drag back to primary: "+k);
    }
    IEnumerable<T> ChildrenOf<T>(DependencyObject obj) where T:DependencyObject{
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(obj);i++){
            var child=VisualTreeHelper.GetChild(obj,i);
            if(child is T)yield return (T)child;
            foreach(var nested in ChildrenOf<T>(child))yield return nested;
        }
    }
    void EditorPreview(Window w,string name){
        w.UpdateLayout();
        const double scale=1.5;
        PreviewControl((FrameworkElement)w.Content,name,scale);
    }
    void PreviewControl(FrameworkElement element,string name,double scale=1.5){
        element.UpdateLayout();
        var bitmap=new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth*scale),(int)Math.Ceiling(element.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);
        bitmap.Render(element);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var file=File.Create(Path.Combine(root,name+".png")))encoder.Save(file);
    }
    void AfterRender(Action callback){
        var delay=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(550)};
        delay.Tick+=delegate{delay.Stop();callback();};delay.Start();
    }
    void Smoke(){
        File.WriteAllText(Path.Combine(root,"result.txt"),"");
        AfterRender(SmokeStart);
    }
    void SmokeStart(){
        Assert(pairKeys.All(k=>OnPrimary(data.Windows[k])),"startup discards saved secondary position");
        Assert(widgets.Count==2&&widgets.Values.All(v=>v.IsVisible),"desktop windows visible");
        var desk=widgets["todo"];
        desk.UpdateLayout();
        foreach(var k in pairKeys)Assert(Native.VisibleAtTitle(widgets[k]),"startup desktop widget reachable on screen: "+k);
        var p=data.Windows["todo"];
        Native.Move(desk,p.X-20,p.Y);
        Assert(Native.VisibleAtTitle(desk),"moved widget hit");
        Native.Move(desk,p.X,p.Y);
        foreach(var k in pairKeys)CheckSecondaryDrop(k);
        data.Windows["calendar"].Mode=0;ApplyMode("calendar");
        data.Windows["calendar"].Mode=2;ApplyMode("calendar");
        AfterRender(CheckSingle);
    }
    void ClickHide(string key){
        var widget=widgets[key];widget.UpdateLayout();
        var button=ChildrenOf<Button>(widget).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="隐藏此组件");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(!widget.IsVisible&&db.Load().Windows[key].Hidden&&activeMenu==null,"one click hides and saves "+key);
    }
    void CheckSingle(){
        Assert(pairKeys.All(k=>!widgets[k].Topmost&&Native.VisibleAtTitle(widgets[k])),"single calendar desktop mode, both visible");
        var desk=widgets["todo"];
        Open(1);main.UpdateLayout();
        AssertWeekCentered("live week opens at current time");
        weekScroll.ScrollToVerticalOffset(130);main.UpdateLayout();
        Refresh();main.UpdateLayout();
        Assert(Math.Abs(weekScroll.VerticalOffset-130)<1,"week refresh respects manual scroll");
        var today=ChildrenOf<Button>(main).First(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text=="今天");
        today.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));main.UpdateLayout();
        AssertWeekCentered("today recenters the current week");
        weekScroll.ScrollToVerticalOffset(130);main.UpdateLayout();
        main.Hide();Open(1);main.UpdateLayout();
        AssertWeekCentered("reopening plan recenters the week");
        weekScroll.ScrollToVerticalOffset(130);main.UpdateLayout();
        main.WindowState=WindowState.Minimized;main.WindowState=WindowState.Normal;main.UpdateLayout();
        AssertWeekCentered("restoring minimized plan recenters the week");
        weekScroll.ScrollToVerticalOffset(130);main.UpdateLayout();
        view=0;Refresh();view=1;Refresh();main.UpdateLayout();
        AssertWeekCentered("returning from day view recenters the week");
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{
            var w=dialog;
            try{
                w.UpdateLayout();
                EditorPreview(w,"editor");
                var fields=ChildrenOf<TextBox>(w).ToList();
                fields[0].Text="测试日程";
                var date=ChildrenOf<DatePicker>(w).First();
                var cal=(Button)date.Template.FindName("PART_Button",date);
                cal.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(date.IsDropDownOpen,"calendar picker opens");
                var calendar=(System.Windows.Controls.Primitives.Popup)date.Template.FindName("PART_Popup",date);
                PreviewControl((FrameworkElement)calendar.Child,"date-picker");
                date.IsDropDownOpen=false;
                var cat=ChildrenOf<ComboBox>(w).First();
                cat.IsDropDownOpen=true;w.UpdateLayout();Assert(cat.IsDropDownOpen,"category picker opens");cat.SelectedIndex=1;cat.IsDropDownOpen=false;
                var extra=ChildrenOf<Button>(w).First(b=>ChildrenOf<TextBlock>(b).Any(t=>t.Text=="优先级、提醒与重复"));
                extra.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));w.UpdateLayout();
                var repeat=ChildrenOf<ComboBox>(w).Last();
                repeat.SelectedIndex=1;EditorPreview(w,"editor-more");repeat.SelectedIndex=0;
                var btn=ChildrenOf<Button>(w).First(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text=="保存任务");
                btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }finally{if(w.IsVisible)w.Close();}
        }));
        Edit(null,DateTime.Today,null,540);
        Assert(data.Items.Count==1&&data.Items[0].Title=="测试日程"&&data.Items[0].Start==540&&data.Items[0].Cat==data.Categories[1].Id,"editor save");
        desk.UpdateLayout();
        var play=ChildrenOf<Button>(desk).Single(b=>Convert.ToString(b.ToolTip)=="开始计时");
        play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        AfterRender(CheckLiveCountdown);
    }
    void CheckLiveCountdown(){
        var desk=widgets["todo"];var p=data.Windows["todo"];
        var entry=data.Items.Single();
        var start=new DateTime(entry.Running,DateTimeKind.Utc).ToLocalTime();
        var ring=ChildrenOf<CountdownRing>(desk).Single();
        Assert(clockTick!=null&&ring.Fraction>.99&&ChildrenOf<TextBlock>(desk).Any(t=>t.Text=="计划 09:00 – 09:30"),
            "running widget keeps scheduled time visible");
        main.UpdateLayout();
        Assert(ChildrenOf<TextBlock>(weekScroll).Any(t=>t.Text=="▶ "+entry.Title)&&
            WeekStart(entry)==start.Hour*60+start.Minute&&WeekDuration(entry)==30,
            "widget play button immediately moves the week card to the timer start");
        TickTimers(start.AddMinutes(15));desk.UpdateLayout();
        Assert(ring.Fraction==.5&&ChildrenOf<TextBlock>(desk).Any(t=>t.Text=="15:00")&&
            ChildrenOf<TextBlock>(desk).Any(t=>t.Text=="50%"),"live countdown ring, percentage and digits agree at half");
        Assert(!ChildrenOf<Button>(desk).Any(b=>ChildrenOf<CountdownRing>(b).Any()||Convert.ToString(b.ToolTip).Contains("计时")),
            "no pause or resume control during countdown");
        var next=new Entry{Title="后续任务",Day=entry.Day,Start=720,Cat=data.Categories[0].Id};
        data.Items.Add(next);Refresh();desk.UpdateLayout();
        var disabled=ChildrenOf<Button>(desk).Single(b=>Convert.ToString(b.ToolTip)==WaitingTip(entry));
        var edit=ChildrenOf<Button>(desk).Single(b=>ChildrenOf<TextBlock>(b).Any(t=>t.Text==next.Title));
        Assert(!disabled.IsEnabled&&edit.IsEnabled&&Event(next,true).IsEnabled,
            "only start is disabled on another task in the widget and week view");
        WithDialog(w=>{
            var status=ChildrenOf<ComboBox>(w).ElementAt(1);
            Assert(!((ComboBoxItem)status.Items[1]).IsEnabled,"edit cannot start a second task");
            ChildrenOf<TextBox>(w).First().Text="修改后续任务";
            ChildrenOf<Button>(w).First(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text=="保存任务")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
        edit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(next.Title=="修改后续任务"&&next.Status==0&&entry.Running!=0,"edit another task without interrupting timer");
        StatusMenu(desk,next);
        var actions=activeMenu.Items.OfType<MenuItem>().ToDictionary(m=>System.Windows.Automation.AutomationProperties.GetName(m));
        Assert(!actions.ContainsKey("进行中")&&actions.ContainsKey("编辑任务")&&actions.ContainsKey("删除任务"),
            "context menu blocks only starting another task");
        actions["顺延一天"].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert(next.Day==Book.Key(Book.Date(entry.Day).AddDays(1))&&entry.Running!=0,"reschedule another task during countdown");
        next.Day=entry.Day;
        var extra=new Entry{Title="临时待办",Day=entry.Day,Cat=next.Cat};
        data.Items.Add(extra);
        WithDialog(w=>{
            ChildrenOf<Button>(w).First(b=>ChildrenOf<TextBlock>(b).Any(t=>t.Text=="删除任务")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
        Assert(Delete(extra)&&!data.Items.Contains(extra)&&entry.Running==start.ToUniversalTime().Ticks,
            "delete another task without changing active timer");
        WithDialog(w=>{
            var status=ChildrenOf<ComboBox>(w).ElementAt(1);
            Assert(!((ComboBoxItem)status.Items[1]).IsEnabled&&((ComboBoxItem)status.Items[0]).IsEnabled,
                "new task editor allows planning but not a second in-progress task");
        });
        Edit(null,selected,null);
        TickTimers(start.AddMinutes(30).AddSeconds(1));desk.UpdateLayout();
        var saved=db.Load().Items.Single(t=>t.Id==entry.Id);
        Assert(ChildrenOf<Button>(desk).Any(b=>b.IsEnabled&&Convert.ToString(b.ToolTip)=="开始计时")&&Event(next,true).IsEnabled,
            "automatic completion unlocks next task across views");
        Assert(saved.Status==2&&saved.Logged==1800&&saved.Running==0&&saved.DoneAt==start.AddMinutes(30).ToString("s")
            &&!ChildrenOf<CountdownRing>(desk).Any()&&ChildrenOf<TextBlock>(desk).Any(t=>t.Text==TaskTime(saved)),
            "auto completion persists actual time and removes timer");
        var early=new Entry{Title="提前完成",Start=550,Cat=entry.Cat,Day=entry.Day};
        data.Items.Add(early);data.StartTimer(early,DateTime.Now.AddMinutes(-3));Changed();desk.UpdateLayout();
        var done=ChildrenOf<Button>(desk).First(b=>Convert.ToString(b.ToolTip).Contains("点击完成"));
        done.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));desk.UpdateLayout();
        Assert(early.Status==2&&early.Running==0&&early.Logged>=180&&early.Logged<190&&
            ChildrenOf<TextBlock>(desk).Any(t=>t.Text==TaskTime(early)),"checkbox finishes running timer early");
        Assert(ChildrenOf<Button>(desk).Any(b=>Convert.ToString(b.ToolTip)=="开始计时"),"early completion unlocks next task");
        data.Items.Remove(early);data.Items.Remove(next);Changed();
        Open(3);main.WindowState=WindowState.Maximized;main.UpdateLayout();
        ClickHide("todo");
        Assert(widgets["calendar"].IsVisible,"hiding note leaves calendar visible");
        var secondary=SecondaryTestPlace("todo");p.X=secondary.X;p.Y=secondary.Y;
        var show=ChildrenOf<Button>(main).First(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text=="显示月历和便签");
        show.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(desk.IsVisible,"hide and reopen");
        AfterRender(CheckVisible);
    }
    void CheckVisible(){
        Assert(clockTick==null,"closed timer releases live countdown callbacks");
        foreach(var k in pairKeys)Assert(Native.VisibleAtTitle(widgets[k]),"foreground hit after settings reveal: "+k);
        main.UpdateLayout();
        Assert(!ChildrenOf<TextBlock>(main).Any(t=>t.Text=="移到主屏"||t.Text=="显示农历"),"removed both obsolete settings");
        var flag=data.Fold;var dark=data.Dark;
        var foldButton=ChildrenOf<Button>(main).First(b=>System.Windows.Automation.AutomationProperties.GetName(b).StartsWith("折叠完成"));
        foldButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));main.UpdateLayout();
        Assert(data.Fold!=flag&&data.Dark==dark,"fold toggle only changes matching setting");
        var darkButton=ChildrenOf<Button>(main).First(b=>System.Windows.Automation.AutomationProperties.GetName(b).StartsWith("深色外观"));
        darkButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));main.UpdateLayout();
        Assert(data.Dark!=dark&&data.Fold!=flag,"theme toggle only changes matching setting");
        var slider=ChildrenOf<Slider>(main).Single();
        slider.Value=.75;main.UpdateLayout();Assert(data.Glass==.75,"opacity slider and value");
        data.Fold=flag;data.Dark=dark;Changed();main.UpdateLayout();
        Assert(pairKeys.All(k=>OnPrimary(data.Windows[k])),"reveal goes to primary");
        var secondary=SecondaryTestPlace("calendar");var p=data.Windows["calendar"];p.X=secondary.X;p.Y=secondary.Y;
        Native.Move(widgets["calendar"],p.X,p.Y);
        main.UpdateLayout();
        var dock=ChildrenOf<Button>(main).First(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text=="贴回桌面");
        dock.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        AfterRender(CheckReturn);
    }
    bool OnPrimary(Place p){return SystemParameters.WorkArea.Contains(new Rect(p.X,p.Y,p.W,p.H));}
    void CheckReturn(){
        Assert(main.WindowState==WindowState.Minimized,"settings minimized");
        Assert(pairKeys.All(k=>OnPrimary(data.Windows[k])),"docking keeps primary monitor placement");
        foreach(var k in pairKeys)Assert(data.Windows[k].Mode==2&&!widgets[k].Topmost&&Native.VisibleAtTitle(widgets[k]),"desktop hit after docking: "+k);
        widgets["calendar"].WindowState=WindowState.Minimized;
        AfterRender(CheckRecovery);
    }
    void CheckRecovery(){
        Assert(widgets["calendar"].WindowState==WindowState.Normal&&Native.VisibleAtTitle(widgets["calendar"]),"desktop mode recovers from minimization");
        ClickHide("calendar");Pulse();
        Assert(!widgets["calendar"].IsVisible&&widgets["todo"].IsVisible,"hidden calendar stays hidden without hiding note");
        Open(3);main.UpdateLayout();
        var reset=ChildrenOf<Button>(main).First(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text=="重置位置");
        reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(pairKeys.All(k=>widgets[k].IsVisible&&data.Windows[k].Mode==0),"reset desktop widgets");
        data.Dark=true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{
            try{
                EditorPreview(dialog,"editor-dark");
                var date=ChildrenOf<DatePicker>(dialog).First();
                date.IsDropDownOpen=true;
                var popup=(System.Windows.Controls.Primitives.Popup)date.Template.FindName("PART_Popup",date);
                var picker=(Calendar)popup.Child;
                PreviewControl(picker,"date-picker-dark");
                picker.DisplayMode=CalendarMode.Year;
                PreviewControl(picker,"date-months-dark");
                Assert(ChildrenOf<System.Windows.Controls.Primitives.CalendarButton>(picker).Count(b=>b.IsVisible)==12,"month selector shows all months");
                date.IsDropDownOpen=false;
            }finally{dialog.Close();}
        }));
        Edit(data.Items.First(),DateTime.Today,null);data.Dark=false;
        Pin(data.Categories[0].Id);Assert(widgets.Count==3,"pin category");
        CheckSecondaryDrop(data.Categories[0].Id);
        ClickHide(data.Categories[0].Id);
        Assert(widgets.Count==2&&pairKeys.All(k=>widgets[k].IsVisible)&&!data.Pins.Contains(data.Categories[0].Id),"hiding pinned note preserves both main widgets");
        Pin(data.Categories[0].Id);
        Assert(widgets[data.Categories[0].Id].IsVisible&&!db.Load().Windows[data.Categories[0].Id].Hidden,"restore hidden category note");
        HideWidget(data.Categories[0].Id);
        view=3;Open(1);main.UpdateLayout();Open(2);main.UpdateLayout();Open(3);main.UpdateLayout();
        Assert(true,"live statistics and settings");
        CheckDialogs();
        CheckFeatureDialogs();
        FocusReminderDialogChecks();
        HotkeyDialogChecks();
        SubtaskDialogChecks();
        SmartDialogChecks();
        InboxDialogChecks();
        EstimateDialogChecks();
        HabitDialogChecks();
        PomodoroDialogChecks();
        MiniFocusSmoke();
        DayInputSmoke();
        Quit();
    }
    void WithDialog(Action<Window> inspect){
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{
            var w=dialog;
            try{inspect(w);}
            finally{if(w.IsVisible)w.Close();}
        }));
    }
    void CheckDialogs(){
        var task=data.Items.Single();
        var desk=widgets["todo"];
        foreach(bool dark in new[]{false,true}){
            var suffix=dark?"-dark":"";
            data.Dark=dark;Refresh();desk.UpdateLayout();
            var cal=widgets["calendar"];cal.UpdateLayout();
            var more=ChildrenOf<Button>(cal).First(b=>Convert.ToString(b.ToolTip)=="窗口模式、锁定和更多选项");
            more.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PreviewControl(activeMenu,"calendar-menu"+suffix);
            Assert(activeMenu.Items.OfType<MenuItem>().Count()==8,"calendar menu "+suffix);
            activeMenu.IsOpen=false;
            var button=ChildrenOf<Button>(desk).First(b=>Convert.ToString(b.ToolTip)=="窗口模式、锁定和更多选项");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PreviewControl(activeMenu,"widget-menu"+suffix);
            Assert(activeMenu.Items.OfType<MenuItem>().Count()==9,"widget menu "+suffix);
            activeMenu.IsOpen=false;
            data.SetStatus(task,0,DateTime.Now);
            StatusMenu(desk,task);PreviewControl(activeMenu,"status-menu"+suffix);
            activeMenu.Items.OfType<MenuItem>().ElementAt(1).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert(task.Status==1&&db.Load().Items.Single().Status==1,"status menu updates and saves task "+suffix);
            StatusMenu(desk,task);activeMenu.Items.OfType<MenuItem>().ElementAt(2).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            ShowTrayMenu();PreviewControl(activeMenu,"tray-menu"+suffix);activeMenu.IsOpen=false;
            if(dark)task.Title=String.Concat(Enumerable.Repeat("准备周会材料并核对各项目的时间安排与交付进度，",4))+"整理记录";
            StatusMenu(desk,task);PreviewControl(activeMenu,"completed-menu"+suffix);
            var remove=activeMenu.Items.OfType<MenuItem>().Single();
            Assert(activeMenu.Items.Count==1&&System.Windows.Automation.AutomationProperties.GetName(remove)=="删除任务","completed menu only offers delete "+suffix);
            WithDialog(w=>{
                EditorPreview(w,"delete"+suffix);
                Assert(ChildrenOf<Button>(w).Any(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text=="删除任务"),"explicit delete action "+suffix);
            });
            remove.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert(data.Items.Contains(task)&&task.Status==2,"closing deletion preserves task "+suffix);
            task.Title="测试日程";
            WithDialog(w=>EditorPreview(w,"migration"+suffix));
            Assert(!Notice("更改数据目录","校验后切换到新目录，并保留原文件。",root,"开始迁移"),"dismiss migration "+suffix);
            var empty=data.Categories.First(c=>c.Id!=task.Cat&&!data.Trash.Concat(data.Templates).Any(x=>x.Cat==c.Id));
            WithDialog(w=>{
                EditorPreview(w,"category"+suffix);
                WithDialog(confirm=>EditorPreview(confirm,"delete-category"+suffix));
                ChildrenOf<Button>(w).First(b=>ChildrenOf<TextBlock>(b).Any(t=>t.Text=="删除分类")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert(dialog==w&&data.Categories.Contains(empty),"dismiss category delete returns to editor "+suffix);
            });
            CategoryForm(empty);
        }
        data.Dark=false;Refresh();
        task.Series="test";
        var later=new Entry{Series=task.Series,Title=task.Title,Cat=task.Cat,Day=Book.Key(DateTime.Today.AddDays(1))};
        data.Items.Add(later);
        WithDialog(w=>{
            ChildrenOf<Button>(w).First(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text=="删除任务").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
        Assert(Delete(task)&&data.Items.Single()==later,"default delete keeps later tasks");
        Recover(new[]{task});Changed();
        Assert(!data.Trash.Contains(task)&&data.Items.Contains(task),"restore from trash before series deletion");
        WithDialog(w=>{
            var cb=ChildrenOf<CheckBox>(w).Single();Assert(cb.IsChecked==false,"series delete defaults to current only");
            cb.IsChecked=true;EditorPreview(w,"delete-series");
            var action=ChildrenOf<Button>(w).First(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text=="删除 2 条任务");
            action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
        Assert(Delete(task)&&!data.Items.Any(),"delete series in isolated test database");
    }
    void MigrationTests(){
        var appDir=Path.Combine(root,"storage-"+Guid.NewGuid().ToString("N"));
        var target=Path.Combine(appDir,"数据 目录");
        var final=Path.Combine(appDir,"再迁移");
        Assert(Storage.Resolve(appDir)==appDir,"default storage root");
        using(var initial=new Database(appDir)){
            initial.Save(data);
            using(var moved=Storage.Migrate(appDir,appDir,target,initial,data)){
                Assert(Storage.Resolve(appDir)==target&&moved.Load().Items[0].Title==data.Items[0].Title,"migrate unicode and remember");
                Assert(Directory.GetFiles(target,"*.bak").Length==1&&File.Exists(Path.Combine(appDir,"shiguang.db")),"retain source & backup");
                var snapshot=moved.Load();snapshot.Items[0].Title="仅新目录";moved.Save(snapshot);
                Assert(initial.Load().Items[0].Title!=snapshot.Items[0].Title,"future writes isolated");
                bool conflict=false;
                try{Storage.Migrate(appDir,target,appDir,moved,snapshot);}catch(IOException){conflict=true;}
                Assert(conflict&&Storage.Resolve(appDir)==target&&initial.Load().Items[0].Title!=snapshot.Items[0].Title,"existing database protected");
                using(var other=Storage.Migrate(appDir,target,final,moved,snapshot)){
                    Assert(Storage.Resolve(appDir)==final&&other.Load().Items[0].Title=="仅新目录","replace saved location on second migration");
                }
                var brokenHome=Path.Combine(appDir,"未创建");var aborted=Path.Combine(appDir,"应回滚");
                bool rolled=false;
                try{Storage.Migrate(brokenHome,target,aborted,moved,snapshot);}catch(IOException){rolled=true;}
                Assert(rolled&&!Directory.EnumerateFileSystemEntries(aborted).Any()&&moved.Load().Items.Count>0,"rollback on location write failure");
            }
        }
        using(var reopened=new Database(Storage.Resolve(appDir)))Assert(reopened.Load().Items[0].Title=="仅新目录","reopen migrated data after restart");
    }
    void Assert(bool ok,string label){
        if(!ok)throw new Exception(label);
        File.AppendAllText(Path.Combine(root,"result.txt"),"PASS "+label+"\n");
    }
    void Shot(FrameworkElement element,string label,int width,int height){
        var frame=Box(element,Paper);frame.Width=width;frame.Height=height;
        frame.FontSetup();frame.Measure(new Size(width,height));frame.Arrange(new Rect(0,0,width,height));frame.UpdateLayout();
        var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        bitmap.Render(frame);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var file=File.Create(Path.Combine(root,label+".png")))encoder.Save(file);
        frame.Child=null;
    }
    void AssertWeekCentered(string message){
        double middle=DateTime.Now.TimeOfDay.TotalHours*WeekHourHeight-weekScroll.ViewportHeight/2;
        double expected=Math.Max(0,Math.Min(middle,weekScroll.ScrollableHeight));
        Assert(weekScroll.ViewportHeight>0&&Math.Abs(weekScroll.VerticalOffset-expected)<2,message);
    }
    void CheckWeekHours(){
        var monday=Book.Monday(selected);
        var cat=data.Categories.First().Id;
        var first=new Entry{Day=Book.Key(monday),Title="零点任务",Start=0,Estimate=60,Cat=cat};
        var last=new Entry{Day=Book.Key(monday.AddDays(6)),Title="夜间任务",Start=23*60,Estimate=60,Cat=cat};
        var late=new Entry{Day=Book.Key(monday.AddDays(5)),Title="跨日任务",Start=1439,Estimate=30,Cat=cat};
        page=1;view=1;
        PaintMain();
        var rootView=(FrameworkElement)main.Content;
        main.Content=null;
        Shot(rootView,"week-empty",1228,780);
        AssertWeekCentered("empty week centers current time");
        Assert(CenteredWeekOffset(10,500,820)==0&&CenteredWeekOffset(1290,500,820)==820&&
            CenteredWeekOffset(810,500,820)==560&&CenteredWeekOffset(810,1500,0)==0,
            "week centering clamps at midnight, end of day and full-day viewport");
        var cells=ChildrenOf<Border>(rootView).Where(b=>b.AllowDrop).ToList();
        Assert(cells.Count==7*24&&Enumerable.Range(0,24).All(h=>cells.Count(b=>Convert.ToString(b.ToolTip)=="双击添加 "+HM(h*60)+" 的任务")==7),"empty week has 24 editable hours for all seven days");
        data.Items.AddRange(new[]{first,last,late,new Entry{Day=Book.Key(monday),Title="全天任务",Cat=cat}});
        weekScroll=null;
        PaintMain();rootView=(FrameworkElement)main.Content;main.Content=null;
        Shot(rootView,"week-centered",960,632);
        AssertWeekCentered("short week viewport below all-day tasks centers current time");
        weekScroll.ScrollToTop();
        Shot(rootView,"week-start",1228,780);
        var scroll=ChildrenOf<ScrollViewer>(rootView).Single(v=>v.ExtentHeight>1200);
        var labels=ChildrenOf<TextBlock>(scroll).ToList();
        Func<string,bool> visible=text=>labels.Any(t=>t.Text==text&&t.TranslatePoint(new Point(),scroll).Y>=0&&t.TranslatePoint(new Point(0,t.ActualHeight),scroll).Y<=scroll.ActualHeight+1);
        Assert(visible("00:00")&&visible(first.Title),"week starts at midnight with first task visible");
        scroll.ScrollToBottom();
        Shot(rootView,"week-end",1228,780);
        Assert(visible("23:00")&&visible("24:00")&&visible(last.Title)&&visible(late.Title),"week ends at 24:00 with 23:59 task visible");
        Assert(Convert.ToString(Event(late,false).ToolTip).Contains("23:59 – 次日 00:29"),"overnight task uses next-day time");
        data.Items.Clear();weekScroll=null;
    }
    void CheckRunningWeek(){
        var at=Book.Monday(selected).AddDays(4).AddHours(10).AddMinutes(14).AddSeconds(12);
        var task=new Entry{Day=Book.Key(at),Title="复习笔记",Cat=data.Categories[1].Id,Estimate=60};
        var other=new Entry{Day=task.Day,Title="未定时间",Cat=data.Categories[0].Id};
        data.Items.AddRange(new[]{task,other});
        data.SetStatus(task,1,at);
        Assert(WeekStart(task)<0,"manual in-progress status has no invented start time");
        data.StartTimer(task,at);
        PaintMain();var rootView=(FrameworkElement)main.Content;main.Content=null;
        Shot(rootView,"week-running",978,620);
        var title="▶ "+task.Title;
        var labels=ChildrenOf<TextBlock>(weekScroll).ToList();
        Assert(labels.Any(t=>t.Text==title)&&ChildrenOf<TextBlock>(rootView).Count(t=>t.Text==title)==1&&
            !labels.Any(t=>t.Text==other.Title)&&ChildrenOf<TextBlock>(rootView).Any(t=>t.Text==other.Title),
            "starting an all-day task moves only that task onto the week timeline, once");
        var button=ChildrenOf<Button>(weekScroll).Single(b=>ChildrenOf<TextBlock>(b).Any(t=>t.Text==title));
        var position=button.TranslatePoint(new Point(),(UIElement)weekScroll.Content);
        Assert(Math.Abs(position.Y-614*WeekHourHeight/60)<1&&Math.Abs(button.ActualHeight-WeekHourHeight)<1&&
            labels.Any(t=>t.Text=="10:14 – 11:14")&&Convert.ToString(button.ToolTip).Contains("预计结束")&&
            task.Start==-1&&PlanTime(task)=="全天","week shows the live 10:14 to 11:14 slot without editing the plan");
        weekScroll=null;
        var now=at.AddMinutes(22);
        var week=WeekGrid(Book.Monday(at),now);
        Shot(week,"week-now",900,520);
        var line=ChildrenOf<Border>(weekScroll).Single(b=>b.Background==B("#F2545F"));
        var grid=(Grid)line.Parent;
        Assert(Grid.GetColumn(line)==5&&Math.Abs(line.ActualWidth-grid.ColumnDefinitions[5].ActualWidth)<1&&
            line.ActualHeight>0&&line.ActualHeight<=2,"current time spans Friday even over a running task");
        var card=ChildrenOf<Button>(grid).Single(b=>ChildrenOf<TextBlock>(b).Any(t=>t.Text==title));
        var point=line.TranslatePoint(new Point(line.ActualWidth/2,line.ActualHeight/2),grid);
        Assert(VisualTreeHelper.HitTest(grid,point).VisualHit==line&&!line.IsHitTestVisible&&
            VisualTreeHelper.HitTest(card,grid.TranslatePoint(point,card))!=null,
            "line draws above the task card without intercepting clicks");
        Func<double> centerY=()=>line.TranslatePoint(new Point(0,line.ActualHeight/2),grid).Y;
        Assert(Math.Abs(centerY()-now.TimeOfDay.TotalHours*WeekHourHeight)<1,"week line marks local time");
        line.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        double before=centerY();
        TickTimers(now.AddMinutes(5));
        Assert(Math.Abs(centerY()-before-5*WeekHourHeight/60)<1,"week line follows the clock without rebuilding the view");
        line.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));
        Assert(clockTick==null,"leaving the week releases the time indicator");
        data.SetStatus(task,2,at.AddMinutes(18));
        Assert(WeekStart(task)==614&&WeekDuration(task)==18&&TaskTime(task)=="实际 10:14 – 10:32",
            "finishing early replaces the live week slot with actual time");
        data.Items.Clear();weekScroll=null;
    }
    void CheckCountdown(){
        var book=Book.New();var cat=book.Categories[1];
        var at=new DateTime(2026,12,23,23,40,0,DateTimeKind.Local);
        var task=new Entry{Start=1420,Day=Book.Key(at),Estimate=60,Cat=cat.Id};
        book.Items.Add(task);
        book.StartTimer(task,at);
        var initial=TimerPanel(task,cat.Color,at);
        var quarter=TimerPanel(task,cat.Color,at.AddMinutes(45).AddSeconds(6));
        Assert(PlanTime(task)=="23:40 – 次日 00:40"&&ExpectedFinish(task)=="预计 次日 00:40 结束"&&
            WeekTime(task)=="23:40 – 次日 00:40",
            "schedule and expected finish cross midnight");
        Shot(Stack(initial,quarter),"timer-states",284,144);
        Assert(ChildrenOf<CountdownRing>(initial).Single().Fraction==1&&ChildrenOf<TextBlock>(initial).Any(t=>t.Text=="01:00:00"),
            "full timer ring keeps hours for long durations");
        var fitted=ChildrenOf<Viewbox>(initial).Single();
        var digits=(TextBlock)fitted.Child;
        Assert(fitted.ActualWidth>65&&digits.ActualWidth>=digits.DesiredSize.Width-.1,
            "compact overnight countdown fits hour digits");
        Assert(ChildrenOf<TextBlock>(quarter).Any(t=>t.Text=="14:54")&&ChildrenOf<TextBlock>(quarter).Any(t=>t.Text=="25%"),
            "countdown omits leading zero hours");
        book.SetStatus(task,0,at.AddMinutes(1));
        Assert(!book.StartTimer(task,at.AddMinutes(2))&&task.Running==at.ToUniversalTime().Ticks&&task.Status==1,
            "repeated start and status change cannot pause timer");
        Assert(!book.CompleteDue(at.AddHours(1).AddTicks(-1))&&book.CompleteDue(at.AddHours(1))&&
            !book.CompleteDue(at.AddHours(2))&&task.Logged==3600&&task.Seconds[task.Day]==1200&&
            TaskTime(task)=="实际 23:40 – 次日 00:40","timer completes exactly once at zero across midnight");
        var legacy=new Entry{Day=task.Day,Start=60,Estimate=60,Cat=cat.Id};
        legacy.Seconds[task.Day]=3094;book.Items.Add(legacy);
        var launch=at.Date.AddHours(13).AddMinutes(56).AddSeconds(29);
        book.StartTimer(legacy,launch);db.Save(book);
        var reload=db.Load();var restored=reload.Items.Last();
        Assert(WeekStart(restored)==836&&WeekDuration(restored)==9&&WeekTime(restored)=="13:56 – 14:04"&&
            PlanTime(restored)=="01:00 – 02:00",
            "restored timer uses this run's start and remaining budget instead of the original schedule");
        Assert(restored.Snapshot(launch.AddDays(1)).Logged==3600&&restored.Running!=0&&
            reload.CompleteDue(launch.AddDays(1))&&restored.Logged==3600&&
            restored.DoneAt==launch.AddSeconds(506).ToString("s")&&TaskTime(restored)=="实际 13:56 – 14:04",
            "restart caps old timer at deadline and preserves previously logged seconds");
        var manual=new Entry{Day=task.Day,Estimate=0,Cat=cat.Id};
        reload.Items.Add(manual);reload.StartTimer(manual,at);
        Assert(WeekStart(manual)==1420&&WeekDuration(manual)>=0&&WeekTime(manual)=="23:40 开始"&&!TimeTip(manual).Contains("预计结束"),
            "open-ended timer has a week start without a fabricated deadline");
        var untimed=TimerPanel(manual,cat.Color,at.AddMinutes(1));
        Assert(!reload.CompleteDue(at.AddHours(1))&&!manual.IsOverdue(at.AddHours(1))&&!ChildrenOf<CountdownRing>(untimed).Any(),
            "zero duration waits for manual completion across midnight without an overdue warning");
        reload.SetStatus(manual,2,at.AddMinutes(4));
        Assert(TaskTime(manual)=="实际 23:40 – 23:44"&&WeekStart(manual)==1420&&WeekDuration(manual)==4,
            "manual completion uses actual time without a scheduled start");
    }
    void CheckOvernightCountdown(){
        var start=new DateTime(2026,12,26,22,16,0,DateTimeKind.Local);
        var midnight=start.Date.AddDays(1);
        var now=midnight.AddMinutes(13).AddSeconds(45);
        var end=midnight.AddMinutes(16);
        var task=new Entry{Title="跨日计时",Day=Book.Key(start),Cat=data.Categories[1].Id,Estimate=120};
        var pending=new Entry{Title="未开始任务",Day=task.Day,Cat=data.Categories[0].Id,Estimate=30};
        data.Items.AddRange(new[]{task,pending});
        data.SetStatus(task,1,start);
        Assert(!pending.IsOverdue(start)&&pending.IsOverdue(midnight)&&task.IsOverdue(midnight),
            "past plans without timers remain overdue, including manual in-progress tasks");
        Assert(data.StartTimer(task,start)&&!data.CompleteDue(now)&&!task.IsOverdue(midnight)&&!task.IsOverdue(now),
            "a live countdown stays in progress across midnight");
        var rows=Tasks(data.Items,false,now);
        Shot(rows,"timer-overnight",420,180);
        var labels=ChildrenOf<TextBlock>(rows).Select(t=>t.Text).ToList();
        Assert(labels.Contains("02:15")&&labels.Contains("预计 次日 00:16 结束")&&labels.Contains("预计 120 分钟")&&
            labels.Count(t=>t.StartsWith("逾期"))==1&&labels.Contains("逾期  预计 30 分钟"),
            "with 02:15 left the widget flags only the unstarted plan as overdue");
        data.SetStatus(pending,3,now);
        Assert(!data.CompleteDue(end.AddTicks(-1))&&data.CompleteDue(end)&&task.Status==2&&task.Logged==7200&&
            !task.IsOverdue(end)&&!pending.IsOverdue(end),
            "the timer finishes at 00:16 and completed and cancelled plans stay out of overdue results");
        data.Items.Clear();
    }
    void CheckOverdueSearch(){
        var now=DateTime.Now;
        var yesterday=Book.Key(now.AddDays(-1));
        var active=new Entry{Title="正在计时的计划",Day=yesterday,Cat=data.Categories[0].Id};
        var pending=new Entry{Title="未开始的计划",Day=yesterday,Cat=active.Cat};
        data.Items.AddRange(new[]{active,pending});
        data.StartTimer(active,now.AddMinutes(-5));
        page=1;view=3;searchState=5;
        PaintMain();var list=(FrameworkElement)main.Content;main.Content=null;
        Shot(list,"search-overdue",980,620);
        var labels=ChildrenOf<TextBlock>(list).Select(t=>t.Text).ToList();
        Assert(labels.Contains(pending.Title)&&!labels.Contains(active.Title),
            "overdue search includes yesterday's unstarted plan but excludes the live timer");
        searchState=0;data.Items.Clear();
    }
    void CheckExclusiveTask(){
        var book=Book.New();var at=DateTime.Now;
        var a=new Entry{Day=Book.Key(at),Cat=book.Categories[0].Id,Start=480};
        var b=new Entry{Day=Book.Key(at.AddDays(1)),Cat=book.Categories[1].Id,Start=600};
        book.Items.AddRange(new[]{a,b});
        book.SetStatus(a,1,at);
        book.SetStatus(b,1,at);
        Assert(book.ActiveTask()==a&&!book.CanActivate(b)&&b.Status==0&&!book.StartTimer(b,at),
            "manual in-progress status blocks a second task across dates and categories");
        Assert(book.StartTimer(a,at)&&book.CanActivate(a),"manual in-progress task may start its own timer");
        book.SetStatus(b,1,at);
        Assert(b.Status==0&&!book.StartTimer(b,at)&&a.Running!=0,"running timer blocks manual and timed starts");
        book.SetStatus(b,2,at);
        Assert(b.Status==2&&b.DoneAt!=null&&a.Running!=0,"complete another task during countdown");
        book.SetStatus(b,3,at);
        Assert(b.Status==3&&b.DoneAt==null&&a.Running!=0,"cancel another task during countdown");
        book.SetStatus(a,2,at.AddMinutes(3));
        book.SetStatus(b,1,at.AddMinutes(4));
        Assert(book.ActiveTask()==b&&b.Status==1&&book.CanActivate(b),"manual completion releases the active task");
        book.SetStatus(a,1,at.AddMinutes(5));
        Assert(a.Status==2&&a.DoneAt!=null&&a.StartedAt!=null,"blocked status change preserves finished task timestamps");
    }
    void Tests(){
        File.WriteAllText(Path.Combine(root,"result.txt"),"");
        MakeIcon();
        data=Book.New();ApplyTheme();var c=data.Categories[0];
        CheckCountdown();
        CheckOvernightCountdown();
        CheckExclusiveTask();
        DatabaseTests();
        MobileCodecTests();
        MobileSyncTests();
        CheckInsights();
        var side=new Rect(-1600,-200,1600,860);
        var testPlace=new Place{X=-1700,Y=640,W=430,H=365};
        FitWidget(testPlace,side,360,365);
        Assert(testPlace.X==-1600&&testPlace.Y==295&&FitsScreen(testPlace,new[]{side}),
            "drop on left monitor respects negative coordinates and taskbar");
        testPlace.W=1800;testPlace.H=1080;
        FitWidget(testPlace,side,360,365);
        Assert(testPlace.W==1600&&testPlace.H==860&&testPlace.Y==-200,
            "oversized widget fits smaller monitor");
        Assert(!FitsScreen(testPlace,new[]{new Rect(0,0,1920,1080)}),"disconnected monitor is unavailable");
        var invisible=DefaultPlace("calendar");invisible.Hidden=true;
        data.Windows["calendar"]=invisible;
        var note=DefaultPlace("todo");data.Windows["todo"]=note;
        var dpi=VisualTreeHelper.GetDpi(new DrawingVisual());
        int left=(int)Math.Ceiling(invisible.X*dpi.DpiScaleX);
        int top=(int)Math.Ceiling(invisible.Y*dpi.DpiScaleY);
        RestoreTodoPosition(new[]{"--todo-position",left.ToString(),top.ToString()});
        Assert(!PreparePair()&&note.X==left/dpi.DpiScaleX&&note.Y==top/dpi.DpiScaleY,"hidden calendar leaves restored note in place");
        RestoreTodoPosition(new[]{"--todo-position","55000","55000"});
        Assert(note.X==left/dpi.DpiScaleX&&note.Y==top/dpi.DpiScaleY,"reject offscreen note restore");
        Assert(PreparePair(true)&&OnPrimary(note)&&OnPrimary(invisible),"resolve overlap when showing both");
        data.Windows.Clear();
        DateTime d=new DateTime(2026,12,19,23,54,0,DateTimeKind.Local);
        var e=new Entry{Title="测试 ' “🌊”",Day=Book.Key(d),Cat=c.Id};data.Items.Add(e);
        data.StartTimer(e,d);data.SetStatus(e,2,d.AddMinutes(9));
        Assert(e.Seconds[e.Day]==360&&e.Seconds[Book.Key(d.AddDays(1))]==180,"cross-midnight time");
        data.Repeat(e,3,d.AddDays(14));Assert(data.Items.Count==3&&data.Items[1].Status==0,"repeat");
        data.StartTimer(data.Items[1],d);
        Assert(!data.StartTimer(data.Items[2],d.AddMinutes(2))&&data.Items[1].Running!=0&&data.Items[2].Running==0,"single timer cannot be interrupted");
        data.SetStatus(data.Items[1],2,d.AddMinutes(3));
        data.Windows["todo"]=new Place{W=450};db.Save(data);data=db.Load();
        Assert(data.Items[0].Title==e.Title&&data.Items[0].Logged==540&&data.Windows["todo"].W==450,"SQLite unicode roundtrip");
        var rep=new Report(data,d,d,c.Id,d);
        Assert(rep.Total==540&&rep.Done==1&&rep.Count==1,"day report");
        Assert(ChineseDates.Get(d).Day=="十一"&&Book.Monday(d).Day==14,"Chinese calendar");
        Assert(ChineseDates.Get(d).FromWindows,"Windows.Globalization ChineseLunar");
        foreach(var sample in new[]{"2026-12-07 大雪","2026-12-09 冬月","2026-12-20 十二","2026-12-22 冬至","2026-12-25 圣诞节","2027-01-01 元旦","2027-01-05 小寒","2027-01-15 腊八","2025-07-25 闰六月","2026-02-16 除夕","2026-02-17 春节","2026-06-19 端午节","2026-09-25 中秋节"}){
            var v=sample.Split(' ');var info=ChineseDates.Get(Book.Date(v[0]));
            Assert(info.Caption==v[1]&&info.FromWindows,"Win11 "+sample+" / "+info.Caption);
        }
        Assert(Enumerable.Range(0,365).Count(i=>SolarTerms.ForDate(new DateTime(2026,1,1).AddDays(i))!=null)==24,"24 solar terms in 2026");
        Assert(ChineseDates.Get(new DateTime(2020,10,1)).Details.Contains("中秋节、国庆节"),"coinciding festivals");
        MigrationTests();
        var monthEnd=new Entry{Day="2028-01-31",Cat=c.Id};data.Repeat(monthEnd,4,new DateTime(2028,3,31));
        Assert(data.Items.Any(x=>x.Day=="2028-02-29")&&data.Items.Any(x=>x.Day=="2028-03-31"),"leap month end recurrence");
        var testReport=new Report(data,d,d.AddDays(1),c.Id,d);
        Assert(testReport.Total==720&&testReport.ByCat(c.Id)==720,"time range and category totals");
        Assert(new Report(data,d,d.AddDays(1),data.Categories[1].Id,d).Total==0,"category isolation");
        db.Dispose();db=new Database(root);Assert(db.Load().Items[0].Logged==540,"reopen SQLite");
        data=Book.New();selected=new DateTime(2026,12,23);var monday=Book.Monday(selected);
        Assert(data.Items.Count==0&&data.Categories.Select(x=>x.Name).SequenceEqual(new[]{"工作","学习","生活"}),"new profile has three categories and no tasks");
        main=new Window();CheckWeekHours();CheckRunningWeek();CheckWeekEnhancements();CalendarLayoutChecks();CheckOverdueSearch();
        CheckTaskFeatures();
        FilterChecks();
        OvertimeChecks();
        HotkeyChecks();
        FocusReminderChecks();
        QuickInputChecks();
        SubtaskChecks();
        SmartChecks();
        InboxChecks();
        EstimateChecks();
        HabitChecks();
        PomodoroChecks();
        MiniFocusTests();
        // 仅供界面截图使用。按分类名添加，避免调整分类顺序后任务错位。
        Action<int,int,int,string,string> plan=(day,hour,minutes,category,title)=>{
            var date=monday.AddDays(day);
            var key=Book.Key(date);
            var item=new Entry{Title=title,Day=key,Original=key,Cat=data.Categories.Single(x=>x.Name==category).Id,
                Start=hour<0?-1:hour*60,Estimate=minutes};
            if(date<selected||(date==selected&&hour>=0&&hour<12)){
                item.Status=2;item.Seconds[key]=minutes*60;
            }
            data.Items.Add(item);
        };
        plan(0,9,60,"工作","项目周会");
        plan(0,11,60,"学习","英语听力");
        plan(0,14,120,"工作","梳理需求");
        plan(0,17,60,"生活","采购食材");
        plan(1,8,60,"生活","晨跑");
        plan(1,10,90,"工作","原型评审");
        plan(1,13,120,"工作","整理文档");
        plan(1,16,60,"学习","阅读笔记");
        plan(2,9,90,"工作","数据分析");
        plan(2,11,60,"工作","进度同步");
        plan(2,14,90,"学习","设计课程");
        plan(2,17,60,"生活","游泳");
        plan(2,-1,30,"学习","复习单词");
        data.StartTimer(data.Items.Last(),DateTime.Now.AddMinutes(-12));
        plan(3,8,60,"学习","英语听力");
        plan(3,10,120,"工作","编写方案");
        plan(3,15,90,"工作","团队讨论");
        plan(4,9,90,"工作","验收测试");
        plan(4,13,60,"学习","技术分享");
        plan(4,16,60,"工作","每周复盘");
        plan(5,9,120,"生活","公园骑行");
        plan(5,14,90,"学习","图书馆阅读");
        plan(6,10,90,"生活","整理房间");
        plan(6,15,60,"生活","准备晚餐");
        foreach(var k in new[]{"calendar","todo"}){
            var w=new Window();data.Windows[k]=new Place();PaintWidget(k,w);
            var ui=(FrameworkElement)w.Content;w.Content=null;Shot(ui,k,448,456);
            Shot(ui,k+"-compact",360,456);
        }
        page=3;PaintMain();var compact=(FrameworkElement)main.Content;main.Content=null;Shot(compact,"settings-compact",900,655);
        data.Dark=true;PaintMain();var wide=(FrameworkElement)main.Content;main.Content=null;Shot(wide,"settings-wide",1540,950);data.Dark=false;
        foreach(var name in new[]{"week","stats","month","day","settings","search","dark"}){
            data.Dark=name=="dark";page=name=="stats"||data.Dark?2:name=="settings"?3:1;
            view=name=="month"?2:name=="day"?0:name=="search"?3:1;
            PaintMain();var ui=(FrameworkElement)main.Content;main.Content=null;Shot(ui,name,1240,860);
        }
        page=2;period=3;PaintMain();var custom=(FrameworkElement)main.Content;main.Content=null;Shot(custom,"custom-range-dark",1130,754);
        CheckStatisticsLayout();
        Assert(true,"WPF rendered 12 views");
        PreviewCountdown();
    }
    void CheckStatisticsLayout(){
        var oldFrom=from;var oldUntil=until;var oldFilter=filter;var oldPeriod=period;var oldDark=data.Dark;
        try{
            from=Book.Monday(selected);until=from.AddDays(6);
            foreach(bool compact in new[]{false,true}){
                data.Dark=compact;filter=compact?data.Categories[0].Id:null;
                var positions=new List<double[]>();
                foreach(int mode in new[]{0,1,2,3}){
                    period=mode;PaintMain();var ui=(FrameworkElement)main.Content;main.Content=null;
                    Shot(ui,"stats-range-"+(compact?"compact-":"")+mode,compact?900:1226,compact?650:782);
                    var labels=ChildrenOf<TextBlock>(ui).ToList();
                    positions.Add(new[]{"导出 CSV","实际投入","概览","每日投入","目标进度"}.Select(label=>
                        labels.Single(t=>t.Text==label).TranslatePoint(new Point(),ui).Y).ToArray());
                }
                Assert(positions.All(p=>p.SequenceEqual(positions[0])),
                    "statistics controls, cards and charts stay aligned across all ranges (compact="+compact+"): "+
                    string.Join(" / ",positions.Select(p=>string.Join(",",p))));
            }
        }finally{from=oldFrom;until=oldUntil;filter=oldFilter;period=oldPeriod;data.Dark=oldDark;ApplyTheme();}
    }
    void PreviewCountdown(){
        data=Book.New();selected=DateTime.Today;
        var sample=new Entry{Title="复习课程笔记",Day=Book.Key(selected),Cat=data.Categories[1].Id,
            Start=13*60+5,Estimate=60};
        data.Items.Add(sample);
        data.StartTimer(sample,DateTime.Now.AddMinutes(-15).AddSeconds(-6));
        sample.Seconds[sample.Day]=30*60;
        data.Items.Add(new Entry{Title="整理复习要点",Day=sample.Day,Cat=data.Categories[1].Id,Start=14*60+10});
        data.Windows["todo"]=new Place();
        foreach(bool dark in new[]{false,true}){
            data.Dark=dark;ApplyTheme();
            var w=new Window();PaintWidget("todo",w);
            var ui=(FrameworkElement)w.Content;w.Content=null;
            Shot(ui,dark?"timer-dark":"timer-light",dark?360:448,340);
        }
        data.Dark=false;ApplyTheme();
        data.SetStatus(sample,2,DateTime.Now);
        var completed=new Window();PaintWidget("todo",completed);
        var result=(FrameworkElement)completed.Content;completed.Content=null;
        Shot(result,"timer-completed",448,340);
    }
    void MakeIcon(){
        var logo=Logo();logo.Measure(new Size(34,34));logo.Arrange(new Rect(0,0,34,34));logo.UpdateLayout();
        var img=new RenderTargetBitmap(136,136,384,384,PixelFormats.Pbgra32);img.Render(logo);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(img));
        using(var ms=new MemoryStream()){
            enc.Save(ms);
            using(var writer=new BinaryWriter(File.Create(Path.Combine(root,"app.ico")))){
                writer.Write(new byte[]{0,0,1,0,1,0,136,136,0,0,1,0,32,0});
                writer.Write((int)ms.Length);writer.Write(22);writer.Write(ms.ToArray());
            }
        }
    }
}
static class UIExt {
    public static void FontSetup(this Border item){
        item.SetValue(TextBlock.FontFamilyProperty,new FontFamily("Microsoft YaHei UI"));
        item.SetValue(TextBlock.FontSizeProperty,14.0);
        item.Language=System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN");
        item.UseLayoutRounding=true;
    }
}
}
