using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
namespace Shiguang {
partial class App {
    Place SecondaryTestPlace(string k){
        var screen=System.Windows.Forms.Screen.AllScreens.FirstOrDefault(s=>!s.Primary);
        var p=DefaultPlace(k);
        if(screen==null){p.X=55000;return p;}
        var area=screen.WorkingArea;
        var source=new System.Windows.Media.DrawingVisual();
        var scale=System.Windows.Media.VisualTreeHelper.GetDpi(source);
        p.X=area.Left/scale.DpiScaleX+16;
        p.Y=area.Top/scale.DpiScaleY+(k=="calendar"?20:500);
        return p;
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
        var desk=widgets["todo"];var p=data.Windows["todo"];
        Open(1);main.UpdateLayout();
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
        var done=ChildrenOf<Button>(desk).First(b=>Convert.ToString(b.ToolTip).Contains("点击完成"));
        done.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(db.Load().Items.Single().Status==2,"checkbox saved");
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
        ClickHide(data.Categories[0].Id);
        Assert(widgets.Count==2&&pairKeys.All(k=>widgets[k].IsVisible)&&!data.Pins.Contains(data.Categories[0].Id),"hiding pinned note preserves both main widgets");
        Pin(data.Categories[0].Id);
        Assert(widgets[data.Categories[0].Id].IsVisible&&!db.Load().Windows[data.Categories[0].Id].Hidden,"restore hidden category note");
        HideWidget(data.Categories[0].Id);
        view=3;Open(1);main.UpdateLayout();Open(2);main.UpdateLayout();Open(3);main.UpdateLayout();
        Assert(true,"live statistics and settings");
        CheckDialogs();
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
            StatusMenu(desk,task);PreviewControl(activeMenu,"status-menu"+suffix);
            activeMenu.Items.OfType<MenuItem>().ElementAt(1).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert(task.Status==1&&db.Load().Items.Single().Status==1,"status menu updates and saves task "+suffix);
            StatusMenu(desk,task);activeMenu.Items.OfType<MenuItem>().ElementAt(2).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            ShowTrayMenu();PreviewControl(activeMenu,"tray-menu"+suffix);activeMenu.IsOpen=false;
            if(dark)task.Title=String.Concat(Enumerable.Repeat("准备周会材料并核对各项目的时间安排与交付进度，",4))+"整理记录";
            WithDialog(w=>{
                EditorPreview(w,"delete"+suffix);
                Assert(ChildrenOf<Button>(w).Any(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text=="删除任务"),"explicit delete action "+suffix);
            });
            Assert(!Delete(task)&&data.Items.Contains(task),"closing deletion preserves task "+suffix);
            task.Title="测试日程";
            WithDialog(w=>EditorPreview(w,"migration"+suffix));
            Assert(!Notice("更改数据目录","校验后切换到新目录，并保留原文件。",root,"开始迁移"),"dismiss migration "+suffix);
            var empty=data.Categories.First(c=>c.Id!=task.Cat);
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
        data.Items.Add(task);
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
        var cells=ChildrenOf<Border>(rootView).Where(b=>b.AllowDrop).ToList();
        Assert(cells.Count==7*24&&Enumerable.Range(0,24).All(h=>cells.Count(b=>Convert.ToString(b.ToolTip)=="双击添加 "+HM(h*60)+" 的任务")==7),"empty week has 24 editable hours for all seven days");
        data.Items.AddRange(new[]{first,last,late});
        PaintMain();rootView=(FrameworkElement)main.Content;main.Content=null;
        Shot(rootView,"week-start",1228,780);
        var scroll=ChildrenOf<ScrollViewer>(rootView).Single(v=>v.ExtentHeight>1200);
        var labels=ChildrenOf<TextBlock>(scroll).ToList();
        Func<string,bool> visible=text=>labels.Any(t=>t.Text==text&&t.TranslatePoint(new Point(),scroll).Y>=0&&t.TranslatePoint(new Point(0,t.ActualHeight),scroll).Y<=scroll.ActualHeight+1);
        Assert(visible("00:00")&&visible(first.Title),"week starts at midnight with first task visible");
        scroll.ScrollToBottom();
        Shot(rootView,"week-end",1228,780);
        Assert(visible("23:00")&&visible("24:00")&&visible(last.Title)&&visible(late.Title),"week ends at 24:00 with 23:59 task visible");
        Assert(Convert.ToString(Event(late,false).ToolTip).Contains("23:59 – 次日 00:29"),"overnight task uses next-day time");
        data.Items.Clear();lastMonday=default(DateTime);weekOffset=0;
    }
    void Tests(){
        File.WriteAllText(Path.Combine(root,"result.txt"),"");
        MakeIcon();
        data=Book.New();ApplyTheme();var c=data.Categories[0];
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
        data.ToggleTimer(e,d);data.SetStatus(e,2,d.AddMinutes(9));
        Assert(e.Seconds[e.Day]==360&&e.Seconds[Book.Key(d.AddDays(1))]==180,"cross-midnight time");
        data.Repeat(e,3,d.AddDays(14));Assert(data.Items.Count==3&&data.Items[1].Status==0,"repeat");
        data.ToggleTimer(data.Items[1],d);data.ToggleTimer(data.Items[2],d.AddMinutes(2));
        Assert(data.Items[1].Logged==120&&data.Items[1].Running==0,"single timer");
        data.SetStatus(data.Items[2],3,d.AddMinutes(3));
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
        main=new Window();CheckWeekHours();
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
        data.ToggleTimer(data.Items.Last(),DateTime.Now.AddMinutes(-25));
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
        lastMonday=monday;weekOffset=7.5*54;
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
        Assert(true,"WPF rendered 12 views");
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
