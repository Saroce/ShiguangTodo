using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
namespace Shiguang {
partial class App {
    void PaintWidget(string k,Window w){
        var p=data.Windows[k];bool cal=k=="calendar";
        string cat=k=="todo"?deskFilter:cal?null:k;
        var g=Rows(0,-1);
        var drag=Box(null);
        if(cal)drag.Child=H(Logo(),Space(9),T("拾光 Todo",16,Ink,true));
        else{
            var title=T(k=="todo"?(selected==DateTime.Today?"今日计划":"当日计划"):data.Cat(k).Name,19,Ink,true);
            var heading=Pair(title,H(Space(9),T(selected.ToString("M月d日 ddd"),13,Sub)));
            heading.HorizontalAlignment=HorizontalAlignment.Left;drag.Child=heading;
        }
        MoveHandle(drag,w,p,false);
        var menu=I("\uE712",null,"窗口模式、锁定和更多选项");
        menu.Click+=delegate{Dropdown(menu,WidgetChoices(k,cat));};
        var hide=I("\uED1A",()=>HideWidget(k),"隐藏此组件");
        System.Windows.Automation.AutomationProperties.SetName(hide,"隐藏此组件");
        var actions=H(I("\uE8A5",()=>{filter=cat;Open(1);},"打开计划中心"),
            I(p.Mode==1?"\uE77A":"\uE718",()=>{p.Mode=p.Mode==1?0:1;ApplyMode(k);Changed();},p.Mode==1?"取消置顶":"置顶",p.Mode==1?Blue:Sub),hide,menu);
        Add(g,Pair(drag,actions));
        if(cal)Add(g,Calendar(false,null),0,1);
        else Add(g,Todo(cat,k),0,1);
        var back=new LinearGradientBrush(B(data.Dark?"#202D43":"#F9FCFF").Color,B(data.Dark?"#182637":"#DAECFF").Color,70){Opacity=data.Glass};
        var frame=Box(g,Paper,18,0,data.Dark?Line:"#DDFFFFFF");
        frame.Background=back;frame.Padding=new Thickness(17,13,17,14);frame.Margin=new Thickness(9);
        frame.Effect=new DropShadowEffect{Color=B("#142E50").Color,ShadowDepth=2,BlurRadius=14,Opacity=.19};
        var wrap=G();Add(wrap,frame);
        var grip=Icon("\uE784",12,Sub);grip.HorizontalAlignment=HorizontalAlignment.Right;grip.VerticalAlignment=VerticalAlignment.Bottom;
        grip.Margin=new Thickness(0,0,16,14);grip.Opacity=.55;MoveHandle(grip,w,p,true);
        if(!p.Locked)Add(wrap,grip);
        w.Content=wrap;
    }
    MenuChoice[] WidgetChoices(string k,string cat){
        var p=data.Windows[k];
        var options=new List<MenuChoice>();
        string[] modes={"普通窗口","始终置顶","桌面模式"};
        string[] glyphs={"\uE737","\uE718","\uE7F4"};
        for(int i=0;i<3;i++){
            int n=i;
            options.Add(Choice(modes[i],()=>{p.Mode=n;ApplyMode(k);Changed();},glyphs[i],p.Mode==i,
                hint:i==2?"回到桌面时显示，切换应用后可被遮挡":null));
        }
        options.Add(Choice(p.Locked?"解锁位置":"锁定位置",()=>{p.Locked=!p.Locked;Changed();},p.Locked?"\uE785":"\uE72E",group:true));
        if(k!="calendar")options.Add(Choice(data.Fold?"显示已完成":"折叠已完成",()=>{data.Fold=!data.Fold;Changed();},data.Fold?"\uE70D":"\uE70E"));
        options.Add(Choice("时间统计",()=>{filter=cat;Open(2);},"\uE9D9",group:true));
        options.Add(Choice("外观与设置",()=>Open(3),"\uE713"));
        options.Add(Choice("隐藏此组件",()=>HideWidget(k),"\uED1A",group:true));
        options.Add(Choice("退出拾光",Quit,"\uE7E8",warning:true));
        return options.ToArray();
    }
    FrameworkElement Calendar(bool full,string cat){
        var g=Rows(0,30,-1);g.Margin=Top(7);
        var heading=Pair(T(selected.ToString("yyyy年M月"),full?21:22,Ink,true),H(
            I("\uE76B",()=>SelectDay(selected.AddMonths(-1)),"上个月"),
            Small("今天",()=>SelectDay(DateTime.Today),true),
            I("\uE76C",()=>SelectDay(selected.AddMonths(1)),"下个月")));
        if(!full)Add(g,heading);
        var headers=new UniformGridEx(7,1);
        for(int i=0;i<7;i++)Add(headers,T(" "+Week[i],14,i<5?Ink:Blue,true));
        Add(g,headers,0,1);
        var month=new DateTime(selected.Year,selected.Month,1);
        var start=Book.Monday(month);int weeks=full?Math.Max(5,(int)Math.Ceiling((month.AddMonths(1)-start).TotalDays/7)):6;
        var cells=new System.Windows.Controls.Primitives.UniformGrid{Columns=7,Rows=weeks};
        var lookup=data.ByDay();
        for(int i=0;i<weeks*7;i++){
            DateTime day=start.AddDays(i);
            bool active=day==selected,today=day==DateTime.Today,outside=day.Month!=selected.Month;
            var list=lookup[Book.Key(day)].Where(x=>x.Status!=3&&(cat==null||x.Cat==cat)).OrderBy(x=>x.Start).ToList();
            var num=T(day.Day.ToString(),full?17:16,active?"#FFFFFF":today?Blue:Ink,active||today);num.HorizontalAlignment=HorizontalAlignment.Center;
            var info=ChineseDates.Get(day);
            bool special=!String.IsNullOrEmpty(info.Special);
            var lunarText=T(info.Caption,info.Caption!=null&&info.Caption.Length>=4?10:11,active?"#FFFFFF":special?Blue:Sub,special);
            lunarText.HorizontalAlignment=HorizontalAlignment.Center;
            var date=Box(Stack(num,lunarText),active?Accent:today?Pale:"Transparent",22,0,today&&!active?Blue:null);
            date.Width=43;date.Height=40;((StackPanel)date.Child).VerticalAlignment=VerticalAlignment.Center;
            var body=Stack(date);
            if(!full){
                var dots=H();dots.Height=7;dots.HorizontalAlignment=HorizontalAlignment.Center;
                foreach(string id in list.Select(e=>e.Cat).Distinct().Take(4)){
                    var dot=Dot(data.Cat(id).Color,5);dot.Margin=M(1);Add(dots,dot);
                }
                Add(body,dots);
            }else{
                foreach(var e in list.Take(2)){
                    var c=data.Cat(e.Cat);var tag=Box(T((e.Status==2?"✓ ":"")+e.Title,12,Ink),Tint(c.Color,"32"),4,3);tag.Margin=Top(2);Add(body,tag);
                }
                if(list.Count>2)Add(body,T("+"+(list.Count-2),11,Sub));
            }
            if(outside&&!active)body.Opacity=.46;
            string tip=day.ToString("M月d日")+"  "+info.Details+"\n双击添加任务"+string.Concat(list.Take(10).Select(t=>"\n"+TaskTime(t)+"  "+t.Title));
            var b=Btn(full?(UIElement)body:new Viewbox{Child=body,StretchDirection=StretchDirection.DownOnly},null,tip,full&&active?Pale:"Transparent",1,1);
            if(full){b.BorderBrush=B(Line);b.BorderThickness=new Thickness(.5);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.VerticalContentAlignment=VerticalAlignment.Top;EnableDrop(b,day);}
            b.Click+=delegate{
                bool second=lastClickDay==day && (DateTime.Now-lastClickAt).TotalMilliseconds<System.Windows.Forms.SystemInformation.DoubleClickTime;
                lastClickAt=DateTime.Now;lastClickDay=day;
                SelectDay(day);
                if(second){lastClickAt=DateTime.MinValue;Edit(null,day,cat);}
            };
            b.MouseRightButtonUp+=delegate{Popup(b,Choice("查看当日计划",()=>{selected=day;filter=cat;view=0;Open(1);},"\uE787"),Choice("添加任务",()=>Edit(null,day,cat),"\uE710"));};
            Add(cells,b);
        }
        Add(g,cells,0,2);return g;
    }
    DateTime lastClickDay,lastClickAt;
    readonly Dictionary<string,string> quickDrafts=new Dictionary<string,string>();
    FrameworkElement Todo(string cat,string key){
        var g=Rows(0,0,-1,0,0);
        if(key=="todo"){
            var tabs=new WrapPanel{Margin=Top(7)};
            Add(tabs,Small("全部",()=>{deskFilter=null;Refresh();},cat==null));
            foreach(var c in data.Categories)Add(tabs,Btn(H(Dot(c.Color,7),Space(5),T(c.Name,13,c.Id==cat?Blue:Sub,c.Id==cat)),()=>{deskFilter=c.Id;Refresh();},null,c.Id==cat?Pale:"Transparent",8,5));
            Add(g,new ScrollViewer{Content=tabs,MaxHeight=66,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        }
        var top=Stack();
        if(saveError!=null)Add(top,Small("尚未保存 · 点击重试",()=>ShowSaveError(false),true));
        var active=data.ActiveTask();
        if(active!=null&&(active.Day!=Book.Key(selected)||cat!=null&&active.Cat!=cat))
            Add(top,ActiveStrip(active,true));
        else Add(top,Rule());
        Add(g,top,0,1);
        var list=data.ForDay(selected,cat).ToList();
        var panel=Tasks(list,false,DateTime.Now);
        string draft=key+"|"+Book.Key(selected)+"|"+cat;
        ScrollViewer old;double offset=scrollers.TryGetValue(key,out old)&&Equals(old.Tag,draft)?old.VerticalOffset:0;
        var scroll=Scroll(panel);scroll.Tag=draft;scrollers[key]=scroll;scroll.ScrollToVerticalOffset(offset);Add(g,scroll,0,2);
        var date=selected;
        var input=Input(quickDrafts.ContainsKey(draft)?quickDrafts[draft]:"",120);
        input.MinHeight=31;input.FontSize=13;input.Padding=M(8,4);input.Tag="快速添加，回车保存";
        input.ToolTip="输入标题并按回车添加。点击 + 打开完整编辑器。";
        input.TextChanged+=delegate{if(input.Text.Length==0)quickDrafts.Remove(draft);else quickDrafts[draft]=input.Text;};
        input.PreviewKeyDown+=(s,a)=>{
            if(a.Key==Key.Escape){input.Clear();a.Handled=true;}
            if(a.Key!=Key.Return||String.IsNullOrWhiteSpace(input.Text))return;
            a.Handled=true;quickDrafts.Remove(draft);QuickCreate(input.Text,date,cat);
        };
        var plus=I("\uE710",()=>{
            var template=String.IsNullOrWhiteSpace(input.Text)?null:new Entry{Title=input.Text.Trim(),Cat=cat??data.Categories[0].Id};
            int n=data.Items.Count;
            Edit(null,date,cat,template:template);
            if(data.Items.Count>n){quickDrafts.Remove(draft);if(widgets.ContainsKey(key))PaintWidget(key,widgets[key]);}
        },"添加任务 · 完整设置",Blue);
        var quick=G(0,-1,0);quick.Margin=Top(5);Add(quick,plus);Add(quick,input,1);
        Add(quick,H(I("\uE76B",()=>SelectDay(selected.AddDays(-1)),"前一天"),Small("今天",()=>SelectDay(DateTime.Today)),I("\uE76C",()=>SelectDay(selected.AddDays(1)),"后一天")),2);
        Add(g,quick,0,3);
        int done=list.Count(e=>e.Status==2),total=list.Count(e=>e.Status!=3);
        var row=G(0,-1,0);row.Margin=new Thickness(5,7,8,2);
        Add(row,T("已完成 "+done+"/"+total+"    ",13,Sub));
        Add(row,Bar((double)done/Math.Max(1,total),Accent),1);Add(row,T("    "+Pct(done,total),13,Sub),2);
        Add(g,row,0,4);return g;
    }
    static string ExpectedFinish(Entry e){
        var end=TimerDeadline(e);
        return end.HasValue?"预计 "+EndTime(TimerStart(e),end.Value)+" 结束":"未设预计时长 · 请手动完成";
    }
    // The arc always starts at twelve o'clock.
    sealed class CountdownRing:FrameworkElement {
        readonly Pen track,arc;
        public double Fraction {get;private set;}
        public CountdownRing(Brush background,Brush foreground){
            Width=Height=46;
            track=new Pen(background,4);
            arc=new Pen(foreground,4){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
        }
        public void SetRemaining(long left,long total){
            double fraction=Math.Max(0,Math.Min(1,(double)left/total));
            if(fraction==Fraction)return;
            Fraction=fraction;
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc){
            var center=new Point(ActualWidth/2,ActualHeight/2);
            double r=Math.Min(center.X,center.Y)-arc.Thickness/2;
            if(r<=0)return;
            dc.DrawEllipse(null,track,center,r,r);
            if(Fraction<=0)return;
            if(Fraction>=1){dc.DrawEllipse(null,arc,center,r,r);return;}
            double angle=2*Math.PI*Fraction;
            var end=new Point(center.X+r*Math.Sin(angle),center.Y-r*Math.Cos(angle));
            var path=new StreamGeometry();
            using(var c=path.Open()){
                c.BeginFigure(new Point(center.X,center.Y-r),false,false);
                c.ArcTo(end,new Size(r,r),0,Fraction>.5,SweepDirection.Clockwise,true,false);
            }
            dc.DrawGeometry(null,arc,path);
        }
    }
    static string WaitingTip(Entry current){
        return "请先完成「"+current.Title+"」\n"+Book.Date(current.Day).ToString("M月d日")+" · "+PlanTime(current);
    }
    Button StartButton(Entry e,string color,Entry current){
        bool blocked=current!=null&&current!=e;
        var button=I("\uE768",()=>LaunchTimer(e),blocked?WaitingTip(current):"开始计时",color);
        button.IsEnabled=!blocked;
        ToolTipService.SetShowOnDisabled(button,true);
        System.Windows.Automation.AutomationProperties.SetName(button,"开始计时");
        return button;
    }
    FrameworkElement TimerPanel(Entry e,string color,DateTime now){
        long total=e.Estimate*60L;
        long available=total-e.Logged;
        var start=TimerStart(e).ToString("HH:mm")+" 开始";
        if(total<=0){
            var row=Pair(T(start,12,Sub),T(ExpectedFinish(e),12,Sub));
            row.Margin=new Thickness(10,0,10,7);return row;
        }
        var dial=G();
        var ring=Add(dial,new CountdownRing(B(Tint(color,data.Dark?"44":"30")),B(color)));
        var percentage=Add(dial,T("",12,Ink,true));
        percentage.HorizontalAlignment=HorizontalAlignment.Center;
        var body=G(0,12,-1,0);body.Margin=new Thickness(8,2,11,9);
        dial.Margin=M(2,2);Add(body,dial);
        var digits=T("",25,Ink,true);
        digits.FontFamily=new FontFamily("Segoe UI");
        System.Windows.Documents.Typography.SetNumeralAlignment(digits,FontNumeralAlignment.Tabular);
        var caption=T("剩余时间",12,Sub);
        var fitted=new Viewbox{Child=digits,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Left};
        var counter=Stack(fitted,caption);counter.VerticalAlignment=VerticalAlignment.Center;
        counter.Margin=new Thickness(0,0,6,0);
        Add(body,counter,2);
        var times=Stack(T(start,12,Sub),Space(4),T(ExpectedFinish(e),12,Sub));
        foreach(var t in times.Children.OfType<TextBlock>())t.HorizontalAlignment=HorizontalAlignment.Right;
        times.VerticalAlignment=VerticalAlignment.Center;Add(body,times,3);
        Action<DateTime> update=at=>{
            long left=available-e.Elapsed(at);
            ring.SetRemaining(left,total);
            digits.Text=Clock(Math.Max(0,left));
            percentage.Text=((Math.Max(0,left)*100+total-1)/total)+"%";
        };
        update(now);
        body.Loaded+=delegate{clockTick+=update;};
        body.Unloaded+=delegate{clockTick-=update;};
        return body;
    }
    StackPanel Tasks(List<Entry> tasks,bool full,DateTime now,bool forceShow=false,Entry activeTask=null){
        var panel=Stack();
        var current=forceShow?activeTask:data.ActiveTask();
        foreach(var e in tasks){
            if(!forceShow&&data.Fold&&e.Status>=2&&(!full||focusTask!=e.Id))continue;
            var cat=data.Cat(e.Cat);bool active=e.Status==1,done=e.Status==2,closed=e.Status>=2;
            bool showTimer=e.Running!=0;
            bool hasRing=showTimer&&e.Estimate>0;
            bool overdue=e.IsOverdue(now);
            var color=done?"#7D93AB":active?cat.Color:Sub;
            var line=G(0,0,-1,0,0,0);
            var mark=G();mark.Height=mark.Width=19;
            Add(mark,new System.Windows.Shapes.Ellipse{Stroke=B(closed?color:active?cat.Color:"#93A7BB"),StrokeThickness=1.5,Fill=done?B(color):Brushes.Transparent});
            if(active)Add(mark,Dot(cat.Color,10));
            if(closed){var sign=Icon(done?"\uE73E":"\uE711",11,done?"#FFFFFF":Sub);sign.HorizontalAlignment=HorizontalAlignment.Center;Add(mark,sign);}
            var check=Btn(mark,
                ()=>ChangeStatus(e,done?0:2),States[e.Status]+(done?" · 点击重新打开 · 右键查看删除选项":" · 点击完成 · 右键切换状态"),"Transparent",5,7);
            check.MouseRightButtonUp+=delegate{StatusMenu(check,e);};Add(line,check);
            if(!hasRing){var dot=Dot(cat.Color,8);dot.Margin=M(5);Add(line,dot,1);}
            var title=T((e.Priority>0?"!  ":"")+e.Title,full?16:hasRing?15:14,closed?Sub:Ink,active);
            if(closed)title.TextDecorations=TextDecorations.Strikethrough;
            var detail=full?T(cat.Name+"   ·   "+States[e.Status]+"   ·   预计 "+e.Estimate+" 分钟"+
                (e.Running!=0?"   ·   计时中":"   ·   已用 "+SpanText(e.Logged)),12,Sub):null;
            var name=Btn(Stack(title,detail),()=>Edit(e,Book.Date(e.Day),e.Cat),e.Title+"\n"+cat.Name+" · "+States[e.Status]+" · "+(e.Note==""?"点击编辑":e.Note),"Transparent",5,5);
            name.HorizontalContentAlignment=HorizontalAlignment.Stretch;name.MouseRightButtonUp+=delegate{StatusMenu(name,e);};
            if(full||e.Status==0)EnableDrag(name,e);
            Add(line,name,2);
            var plan=!done&&e.Start<0&&!full&&e.Estimate>0?"预计 "+e.Estimate+" 分钟":TaskTime(e);
            var time=T((overdue?"逾期  ":e.Running!=0&&e.Start>=0?"计划 ":"")+plan,13,overdue?Danger:Sub);
            time.ToolTip=TimeTip(e);
            Add(line,time,3);
            if(hasRing)line.Margin=new Thickness(4,1,11,0);
            else if(!closed&&!showTimer)Add(line,StartButton(e,active?cat.Color:Sub,current),4);
            if(full)Add(line,I("\uE712",()=>StatusMenu(line,e),done?"任务菜单":"状态和更多操作"),5);
            var content=showTimer?(UIElement)Stack(line,TimerPanel(e,cat.Color,now)):line;
            var box=Box(content,hasRing?Tint(Paper,"BC"):active?Tint(cat.Color,"28"):"Transparent",
                hasRing?13:9,full?9:3,hasRing?Tint(cat.Color,"50"):null);box.MinHeight=full?65:44;
            if(e.Status==0){
                box.AllowDrop=true;
                box.Drop+=(s,a)=>{
                    var id=a.Data.GetData("ShiguangTask") as string;
                    var moving=data.Items.FirstOrDefault(x=>x.Id==id);
                    if(moving!=null){a.Handled=true;MoveBefore(moving,e);}
                };
            }
            if(full&&e.Id==focusTask){
                box.Background=B(Pale);box.Loaded+=delegate{box.BringIntoView();};focusTask=null;
            }
            Add(panel,box);
            var rule=Rule();rule.Margin=M(3,1);rule.Opacity=.8;Add(panel,rule);
        }
        if(panel.Children.Count==0){
            var hint=T(tasks.Count==0?"这一天还没有安排":"已折叠完成和取消的任务",14,Sub);
            hint.HorizontalAlignment=HorizontalAlignment.Center;hint.Margin=Top(26);Add(panel,hint);
            if(tasks.Count>0)Add(panel,Small("展开查看",()=>{data.Fold=false;Changed();}));
        }
        return panel;
    }
    void StatusMenu(FrameworkElement a,Entry e){
        var remove=Choice("删除任务",()=>Delete(e),"\uE74D",group:e.Status!=2,warning:true);
        if(e.Status==2){Popup(a,remove);return;}
        var dots=new[]{"#9BB0C7","#448FE6","#32B68B","#B5BAC3"};
        var choices=States.Select((s,i)=>Choice(s,()=>ChangeStatus(e,i),selected:e.Status==i,dot:dots[i]))
            .Where((choice,i)=>(e.Running==0||i==1||i==2)&&(i!=1||data.CanActivate(e))).ToList();
        choices.Add(Choice("编辑任务",()=>Edit(e,Book.Date(e.Day),e.Cat),"\uE70F",group:true));
        choices.Add(Choice("顺延一天",()=>ShiftTasks(new[]{e},Book.Date(e.Day).AddDays(1)),"\uE72A"));
        choices.Add(Choice("今天",()=>ShiftTasks(new[]{e},DateTime.Today),"\uE787"));
        choices.Add(Choice("明天",()=>ShiftTasks(new[]{e},DateTime.Today.AddDays(1)),"\uE8B5"));
        choices.Add(Choice("下周一",()=>ShiftTasks(new[]{e},Book.Monday(DateTime.Today).AddDays(7)),"\uE8D1"));
        choices.Add(Choice("选择日期…",()=>{var day=DateChoice(Book.Date(e.Day));if(day.HasValue)ShiftTasks(new[]{e},day.Value);},"\uE823"));
        choices.Add(remove);
        Popup(a,choices.ToArray());
    }
    void EnableDrag(FrameworkElement b,Entry e){
        Point pt=new Point();
        b.PreviewMouseLeftButtonDown+=(s,a)=>pt=a.GetPosition(b);
        b.PreviewMouseMove+=(s,a)=>{if(a.LeftButton==MouseButtonState.Pressed&&(pt-a.GetPosition(b)).Length>8&&b.IsMouseCaptured){
            b.ReleaseMouseCapture();DragDrop.DoDragDrop(b,new DataObject("ShiguangTask",e.Id),DragDropEffects.Move);
        }};
    }
    void EnableDrop(FrameworkElement b,DateTime d,int hour=-1){
        b.AllowDrop=true;b.Drop+=(s,a)=>{
            var id=a.Data.GetData("ShiguangTask") as string;
            var e=data.Items.FirstOrDefault(x=>x.Id==id);if(e==null)return;
            BeginChange(e);Reschedule(e,d,hour<0?-1:hour*60);Changed();
        };
    }
}
class UniformGridEx:System.Windows.Controls.Primitives.UniformGrid {
    public UniformGridEx(int cols,int rows){Columns=cols;Rows=rows;}
    protected override Size ArrangeOverride(Size s){
        foreach(FrameworkElement child in Children)child.HorizontalAlignment=HorizontalAlignment.Center;
        return base.ArrangeOverride(s);
    }
}
}
