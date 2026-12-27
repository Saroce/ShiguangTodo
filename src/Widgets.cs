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
            var title=T(k=="todo"?(selected==DateTime.Today?"今日计划":"当日计划"):data.Cat(k).Name,18,Ink,true);
            title.ToolTip=title.Text;
            var heading=Pair(title,H(Space(10),T(selected.ToString("M月d日  ddd"),12,Sub)));
            heading.HorizontalAlignment=HorizontalAlignment.Left;drag.Child=heading;
        }
        MoveHandle(drag,w,p,false);
        var menu=I("\uE712",null,"窗口模式、锁定和更多选项");
        menu.Click+=delegate{Dropdown(menu,WidgetChoices(k,cat));};
        var hide=I("\uED1A",()=>HideWidget(k),"隐藏此组件");
        System.Windows.Automation.AutomationProperties.SetName(hide,"隐藏此组件");
        var actions=H(I("\uE8D1",()=>{filter=cat;Open(1);},"打开计划中心"),
            I(p.Mode==1?"\uE77A":"\uE718",()=>{p.Mode=p.Mode==1?0:1;ApplyMode(k);Changed();},p.Mode==1?"取消置顶":"置顶",p.Mode==1?Blue:Sub),hide,menu);
        foreach(var button in actions.Children.OfType<Button>())button.Padding=M(6,6);
        Add(g,Pair(drag,actions));
        if(cal)Add(g,Calendar(false,null),0,1);
        else Add(g,Todo(cat,k),0,1);
        var back=new LinearGradientBrush(B(data.Dark?"#203147":"#FCFEFF").Color,B(data.Dark?"#172434":"#F3F8FD").Color,70){Opacity=data.Glass};
        var frame=Box(null,Paper,16,0,data.Dark?Line:"#CBD9E7");
        frame.Background=back;frame.Margin=new Thickness(9);
        frame.Effect=new DropShadowEffect{Color=B("#142E50").Color,ShadowDepth=2,BlurRadius=12,Opacity=.16};
        // Keep labels and live digits out of the bitmap used to draw the shadow.
        g.Margin=new Thickness(24,20,24,22);
        var wrap=G();Add(wrap,frame);Add(wrap,g);
        var grip=Icon("\uE784",12,Sub);grip.HorizontalAlignment=HorizontalAlignment.Right;grip.VerticalAlignment=VerticalAlignment.Bottom;
        grip.Margin=new Thickness(0,0,13,12);grip.Opacity=.55;MoveHandle(grip,w,p,true);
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
        var g=Rows(0,30,-1);
        if(!full){
            g.Margin=Top(7);
            Add(g,Pair(T(selected.ToString("yyyy年M月"),22,Ink,true),H(
                I("\uE76B",()=>SelectDay(selected.AddMonths(-1)),"上个月"),
                Small("今天",()=>SelectDay(DateTime.Today),true),
                I("\uE76C",()=>SelectDay(selected.AddMonths(1)),"下个月"))));
        }
        var headers=new UniformGridEx(7,1);
        for(int i=0;i<7;i++)Add(headers,T((full?"周":"")+Week[i],full?13:14,i>=5?Blue:full?Sub:Ink,true));
        Add(g,full?(UIElement)Box(headers,Soft,7):headers,0,1);
        var month=new DateTime(selected.Year,selected.Month,1);
        var start=Book.Monday(month);int weeks=full?Math.Max(5,(int)Math.Ceiling((month.AddMonths(1)-start).TotalDays/7)):6;
        var cells=new System.Windows.Controls.Primitives.UniformGrid{Columns=7,Rows=weeks};
        var lookup=data.ByDay();
        for(int i=0;i<weeks*7;i++){
            DateTime day=start.AddDays(i);
            bool active=day==selected,today=day==DateTime.Today,outside=day.Month!=selected.Month;
            var list=lookup[Book.Key(day)].Where(x=>x.Status!=3&&(cat==null||x.Cat==cat)).OrderBy(x=>x.Start).ToList();
            var info=ChineseDates.Get(day);
            FrameworkElement content;
            if(full)content=MonthCell(day,info,list,today,active,outside);
            else{
                var num=T(day.Day.ToString(),16,active?"#FFFFFF":today?Blue:Ink,active||today);num.HorizontalAlignment=HorizontalAlignment.Center;
                bool special=!String.IsNullOrEmpty(info.Special);
                var lunarText=T(info.Caption,info.Caption!=null&&info.Caption.Length>=4?10:11,active?"#FFFFFF":special?Blue:Sub,special);
                lunarText.HorizontalAlignment=HorizontalAlignment.Center;
                var date=Box(Stack(num,lunarText),active?Accent:today?Pale:"Transparent",22,0,today&&!active?Blue:null);
                date.Width=43;date.Height=40;((StackPanel)date.Child).VerticalAlignment=VerticalAlignment.Center;
                var dots=H();dots.Height=7;dots.HorizontalAlignment=HorizontalAlignment.Center;
                foreach(string id in list.Select(e=>e.Cat).Distinct().Take(4)){
                    var dot=Dot(data.Cat(id).Color,5);dot.Margin=M(1);Add(dots,dot);
                }
                var body=Stack(date,dots);
                if(outside&&!active)body.Opacity=.46;
                content=new Viewbox{Child=body,StretchDirection=StretchDirection.DownOnly};
            }
            string tip=day.ToString("M月d日")+"  "+info.Details+"\n双击添加任务"+string.Concat(list.Take(10).Select(t=>"\n"+TaskTime(t)+"  "+t.Title));
            var b=Btn(content,null,tip,"Transparent",full?0:1,full?0:1);
            if(full){b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.VerticalContentAlignment=VerticalAlignment.Stretch;EnableDrop(b,day);}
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
            var tabs=new WrapPanel();
            Add(tabs,Btn(T("全部",12,cat==null?Blue:Sub,cat==null),()=>{deskFilter=null;Refresh();},null,cat==null?Pale:"Transparent",9,4));
            foreach(var c in data.Categories)Add(tabs,Btn(H(Dot(c.Color,7),Space(5),T(c.Name,12,c.Id==cat?Blue:Sub,c.Id==cat)),()=>{deskFilter=c.Id;Refresh();},c.Name,c.Id==cat?Pale:"Transparent",7,4));
            var focus=FocusButton(true);focus.VerticalAlignment=VerticalAlignment.Top;
            var header=Pair(new ScrollViewer{Content=tabs,MaxHeight=53,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},focus);
            header.Margin=Top(6);Add(g,header);
        }
        var top=Stack();
        if(key=="todo"&&cat!=null)Add(top,DayFilterNotice(cat,true));
        if(saveError!=null)Add(top,Small("尚未保存 · 点击重试",()=>ShowSaveError(false),true));
        var active=data.ActiveTask();
        if(active!=null&&(active.Inbox||active.Day!=Book.Key(selected)||cat!=null&&active.Cat!=cat))
            Add(top,ActiveStrip(active,true));
        else Add(top,Space(8));
        Add(g,top,0,1);
        var list=data.ForDay(selected,cat).ToList();
        var panel=Tasks(list,false,DateTime.Now,filtered:cat!=null);
        string draft=key+"|"+Book.Key(selected)+"|"+cat;
        ScrollViewer old;double offset=scrollers.TryGetValue(key,out old)&&Equals(old.Tag,draft)?old.VerticalOffset:0;
        var scroll=Scroll(panel);scroll.Tag=draft;scrollers[key]=scroll;scroll.ScrollToVerticalOffset(offset);Add(g,scroll,0,2);
        var date=selected;
        var input=Input(quickDrafts.ContainsKey(draft)?quickDrafts[draft]:"",120);
        var parsed=QuickInputPreview(input,date,cat,draft);
        input.MinHeight=31;input.FontSize=13;input.Padding=M(8,4);input.Tag="快速添加，回车保存";
        input.ToolTip="如 明天下午三点 阅读 30 分钟。回车保存，点击 + 打开完整编辑器。";
        input.TextChanged+=delegate{if(input.Text.Length==0)quickDrafts.Remove(draft);else quickDrafts[draft]=input.Text;};
        input.KeyDown+=(s,a)=>{
            if(a.Key==Key.Escape){input.Clear();a.Handled=true;}
            if(a.Key!=Key.Return||String.IsNullOrWhiteSpace(input.Text))return;
            a.Handled=true;
            var task=parsed.Read();
            input.Clear();selected=Book.Date(task.Day);SaveQuickInput(task);
        };
        var plus=I("\uE710",()=>{
            var template=parsed.Read();
            Edit(null,template==null?date:Book.Date(template.Day),cat,template:template,rawDraft:input.Text.Trim(),onSaved:input.Clear);
        },"添加任务 · 完整设置",Blue);
        var quick=G(0,-1,0);quick.Margin=Top(6);Add(quick,plus);Add(quick,input,1);
        Add(quick,H(I("\uE76B",()=>SelectDay(selected.AddDays(-1)),"前一天"),Small("今天",()=>SelectDay(DateTime.Today)),I("\uE76C",()=>SelectDay(selected.AddDays(1)),"后一天")),2);
        Add(g,Stack(parsed.View,quick),0,4);
        int done=list.Count(e=>e.Status==2),total=list.Count(e=>e.Status!=3);
        var row=G(0,10,-1,10,0);row.Margin=new Thickness(2,6,2,3);
        var percent=Pct(done,total);
        Add(row,T("已完成  "+done+"/"+total,12,Sub));
        Add(row,Bar((double)done/Math.Max(1,total),Blue,5),2);
        var more=T(percent,12,Sub);more.ToolTip="完成率  "+percent;
        Add(row,more,4);
        var rows=panel.Children.OfType<Border>().Where(b=>b.Tag is Entry).ToArray();
        scroll.ScrollChanged+=(s,a)=>{
            if(a.OriginalSource!=scroll)return;
            // Rows have different heights when a task has steps, tags or a timer.
            int lo=0,hi=rows.Length;
            while(lo<hi){
                int i=(lo+hi)/2;var card=rows[i];
                if(VisualTreeHelper.GetOffset(card).Y+card.ActualHeight<=a.VerticalOffset+a.ViewportHeight+1)lo=i+1;
                else hi=i;
            }
            more.Text=lo==rows.Length?percent:"下方 "+(rows.Length-lo)+" 项";
            // Clip partial rows only if at least one complete card fits. A very
            // short viewport must still allow scrolling through a tall timer.
            int last=lo;
            lo=0;hi=last;
            while(lo<hi){
                int i=(lo+hi)/2;
                if(VisualTreeHelper.GetOffset(rows[i]).Y<a.VerticalOffset-1)lo=i+1;
                else hi=i;
            }
            panel.Clip=null;
            if(lo<last&&(lo>0||last<rows.Length)){
                double topY=VisualTreeHelper.GetOffset(rows[lo]).Y;
                double bottom=last<rows.Length?VisualTreeHelper.GetOffset(rows[last]).Y:panel.ActualHeight;
                if(topY-a.VerticalOffset>24)topY=0;
                if(a.VerticalOffset+a.ViewportHeight-bottom>24)bottom=panel.ActualHeight;
                panel.Clip=new RectangleGeometry(new Rect(0,topY,panel.ActualWidth,bottom-topY));
            }
        };
        Add(g,row,0,3);return g;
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
        return "请先完成「"+current.Title+"」\n"+(current.Inbox?"收件箱":Book.Date(current.Day).ToString("M月d日")+" · "+PlanTime(current));
    }
    Button StartButton(Entry e,string color,Entry current){
        bool blocked=current!=null&&current!=e;
        var button=I("\uE768",()=>LaunchTimer(e),blocked?WaitingTip(current):data.UsePomodoro?"开始番茄钟":"开始计时",color);
        button.IsEnabled=!blocked;
        ToolTipService.SetShowOnDisabled(button,true);
        System.Windows.Automation.AutomationProperties.SetName(button,data.UsePomodoro?"开始番茄钟":"开始计时");
        return button;
    }
    FrameworkElement TimerPanel(Entry e,string color,DateTime now,bool withTask=false,bool full=false){
        if(e.Pomodoro!=null){
            var phase=PomodoroPanel(e,color,now,full);
            if(!withTask)return phase;
            var title=TaskButton(e,now,full);
            if(!full)return Stack(title,phase);
            phase.Width=266;
            return Pair(title,phase);
        }
        long total=e.Estimate*60L+e.ExtraSeconds,available=total-e.Logged;
        string start=TimerStart(e).ToString("HH:mm")+" 开始",expected=ExpectedFinish(e);
        var dial=G();
        var ring=new CountdownRing(B(Tint(color,data.Dark?"43":"28")),B(color));
        ring.Width=ring.Height=full?68:withTask?40:46;
        var percentage=T("",full?16:11,Ink,true);
        percentage.HorizontalAlignment=HorizontalAlignment.Center;
        if(total>0){Add(dial,ring);Add(dial,percentage);}
        var digits=T("",full?33:withTask?21:25,Ink,true);
        digits.FontFamily=new FontFamily("Segoe UI");
        System.Windows.Documents.Typography.SetNumeralAlignment(digits,FontNumeralAlignment.Tabular);
        var caption=T("",full?13:12,Sub);
        var fitted=new Viewbox{Child=digits,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Left};
        var counter=Stack(fitted,caption);counter.VerticalAlignment=VerticalAlignment.Center;
        var end=T("",full?13:12,Sub);
        Grid body;
        if(!withTask){
            body=G(0,10,-1,4,0);body.Margin=M(7,5);
            var times=Stack(T(start,12,Sub),Space(4),end);
            times.VerticalAlignment=VerticalAlignment.Center;
            foreach(var line in times.Children.OfType<TextBlock>())line.HorizontalAlignment=HorizontalAlignment.Right;
            Add(body,dial);Add(body,counter,2);Add(body,times,4);
        }else{
            var name=TaskButton(e,now,full,end);
            if(full){
                body=G(-1,12,0,12,0);Add(body,name);Add(body,dial,2);Add(body,counter,4);
            }else{
                body=G(0,8,-1,5,0);Add(body,dial);Add(body,name,2);Add(body,counter,4);
                counter.MaxWidth=86;
                counter.HorizontalAlignment=caption.HorizontalAlignment=HorizontalAlignment.Right;
            }
            body.ToolTip=TimeTip(e);
        }
        Action<DateTime> update=at=>{
            long elapsed=e.Elapsed(at),left=available-elapsed;
            bool overtime=total>0&&left<=0&&e.TimerMode!=Book.AutoFinish;
            if(total>0){
                ring.SetRemaining(left,total);
                percentage.Text=overtime?"超时":((Math.Max(0,left)*100+total-1)/total)+"%";
            }
            digits.Text=Clock(total<=0?elapsed:overtime?-left:Math.Max(0,left));
            digits.Foreground=B(overtime?Danger:Ink);
            caption.Text=total<=0?"已用时间":overtime?"超时计时":"剩余时间";
            end.Text=overtime||total<=0?"请手动完成":expected;
        };
        update(now);
        body.Loaded+=delegate{clockTick+=update;};
        body.Unloaded+=delegate{clockTick-=update;};
        return body;
    }
    Button TaskMarker(Entry e,bool full){
        bool done=e.Status==2,active=e.Status==1,large=full&&e.Running!=0;
        Button check;
        if(large){
            check=Btn(H(Icon("\uE73E",13,Blue),Space(6),T("完成",14,Blue,true)),()=>ChangeStatus(e,2),
                "点击完成 · 右键切换状态",Paper,13,8);
            check.BorderBrush=B(data.Dark?Line:"#C3D9EB");check.BorderThickness=new Thickness(1);
            check.Margin=new Thickness(22,0,8,0);
        }else{
            var mark=G();mark.Height=mark.Width=full?19:16;
            var stroke=B(done?"#8297A9":active?data.Cat(e.Cat).Color:data.Dark?"#7996B2":"#879BAF");
            Add(mark,new System.Windows.Shapes.Ellipse{Stroke=stroke,StrokeThickness=1.5,Fill=done?stroke:Brushes.Transparent});
            if(active)Add(mark,Dot(data.Cat(e.Cat).Color,full?10:8));
            if(e.Status>=2){
                var sign=Icon(done?"\uE73E":"\uE711",11,done?"#FFFFFF":Sub);sign.HorizontalAlignment=HorizontalAlignment.Center;Add(mark,sign);
            }
            check=Btn(mark,()=>ChangeStatus(e,done?0:2),States[e.Status]+
                (done?" · 点击重新打开 · 右键查看删除选项":" · 点击完成 · 右键切换状态"),"Transparent",full?8:5,7);
        }
        check.VerticalAlignment=VerticalAlignment.Center;
        check.MouseRightButtonUp+=delegate{StatusMenu(check,e);};
        System.Windows.Automation.AutomationProperties.SetName(check,(done?"重新打开":"完成")+"「"+e.Title+"」");
        return check;
    }
    Button TaskButton(Entry e,DateTime now,bool full,TextBlock expected=null){
        bool running=e.Running!=0,closed=e.Status>=2,focus=e.FocusDay==Book.Key(now.Date);
        var cat=data.Cat(e.Cat);
        var extra=TaskDetails(e,now,full);
        var title=T(e.Title,full?(running?21:16):running?15:14,closed?Sub:Ink,focus||e.Status==1);
        if(closed)title.TextDecorations=TextDecorations.Strikethrough;
        var caption=G(0,-1,0);caption.HorizontalAlignment=HorizontalAlignment.Left;
        if(e.Priority>0)Add(caption,T("!  ",15,closed?Sub:Danger,true));
        Add(caption,title,1);
        if(focus&&(full||extra==null))Add(caption,H(Space(7),Icon("\uE735",full?14:11,Blue)),2);
        var info=Stack();
        if(full&&running){
            var status=H(Dot(cat.Color,8),Space(7),T(e.Pomodoro==null?"正在专注":"番茄钟",13,data.Dark?"#79DEC0":"#13785B",true),Space(12));
            string target=e.Estimate>0?"    ·    预计 "+e.Estimate+" 分钟":"";
            var top=G(0,-1);Add(top,status);Add(top,T(cat.Name+target,13,Sub),1);
            Add(info,top);Add(info,Space(6));
        }
        Add(info,caption);
        if(running){
            if(full){
                string start=TimerStart(e).ToString("HH:mm")+" 开始";
                Add(info,Space(6));
                Add(info,H(T(start+(expected==null?"":"    ·    "),13,Sub),expected));
                if(e.Start>=0&&!e.Inbox)Add(info,T("计划 "+PlanTime(e),12,Sub));
            }else{
                if(e.Start>=0||e.Estimate>0)Add(info,T(e.Start>=0?"计划 "+PlanTime(e):"预计 "+e.Estimate+" 分钟",12,Sub));
                if(expected!=null)Add(info,expected);
            }
        }
        if(!running&&e.Status==1)Add(info,T("进行中 · 未计时",12,Blue,true));
        if(full&&!running&&e.Logged>0){
            var spent=T("已用 "+SpanText(e.Logged),12,Sub);spent.Margin=Top(3);Add(info,spent);
        }
        if(extra!=null){
            if(focus&&!full){
                var details=G(16,-1);Add(details,Icon("\uE735",11,Blue));Add(details,extra,1);
                details.Margin=Top(3);Add(info,details);
            }else{extra.Margin=Top(3);Add(info,extra);}
        }
        var name=Btn(info,()=>Edit(e,Book.Date(e.Day),e.Cat),
            e.Title+"\n"+cat.Name+" · "+States[e.Status]+" · "+(e.Note==""?"点击编辑":e.Note)+
            (extra==null?"":"\n"+extra.ToolTip)+"\n"+TimeTip(e),"Transparent",full?6:3,running?2:5);
        name.HorizontalContentAlignment=HorizontalAlignment.Stretch;name.VerticalAlignment=VerticalAlignment.Center;
        name.MouseRightButtonUp+=delegate{StatusMenu(name,e);};
        if(full||e.Status==0)EnableDrag(name,e);
        return name;
    }
    Button ScheduleButton(Entry e){
        var schedule=Small("排期",()=>{
            var day=DateChoice(DateTime.Today);if(day.HasValue)ShiftTasks(new[]{e},day.Value);
        },true);
        schedule.VerticalAlignment=VerticalAlignment.Center;
        return schedule;
    }
    Border RunningCard(Entry e,DateTime now,bool full){
        var cat=data.Cat(e.Cat);
        var line=G(0,-1,0,0,0);
        var marker=TaskMarker(e,full);
        Add(line,marker,full?3:0);
        var timer=TimerPanel(e,cat.Color,now,true,full);
        Add(line,timer,1);
        if(e.Inbox){
            var schedule=ScheduleButton(e);schedule.Margin=new Thickness(12,0,0,0);Add(line,schedule,2);
        }
        if(full){
            var more=I("\uE712",()=>StatusMenu(line,e),"状态和更多操作");more.VerticalAlignment=VerticalAlignment.Center;
            Add(line,more,4);
        }
        var card=Box(line,Tint(cat.Color,data.Dark?"24":"12"),full?14:11,0,Tint(cat.Color,data.Dark?"54":"35"));
        card.Padding=full?M(15,15):new Thickness(1,7,9,7);
        card.Margin=new Thickness(0,0,0,full?12:4);
        card.MinHeight=full?110:62;
        return card;
    }
    Border TaskRow(Entry e,DateTime now,bool full,Entry current){
        bool active=e.Status==1,closed=e.Status>=2,overdue=e.IsOverdue(now);
        var cat=data.Cat(e.Cat);
        var line=full?G(36,-1,110,0,37,35):G(26,12,-1,0,0);
        if(full)line.ColumnDefinitions[3].MinWidth=145;
        Add(line,TaskMarker(e,full));
        Add(line,TaskButton(e,now,full),full?1:2);
        var dot=Dot(cat.Color,full?8:7);
        if(full){
            var label=G(10,7,-1);label.Margin=M(5);
            Add(label,dot);Add(label,T(cat.Name,13,Sub),2);label.ToolTip=cat.Name;
            Add(line,label,2);
        }else Add(line,dot,1);
        if(e.Inbox&&!closed){
            var schedule=ScheduleButton(e);schedule.HorizontalAlignment=HorizontalAlignment.Left;
            if(full)schedule.MinWidth=68;
            Add(line,schedule,3);
        }else{
            string plan=e.Status!=2&&e.Start<0&&e.Estimate>0&&!e.Inbox?"预计 "+e.Estimate+" 分钟":TaskTime(e);
            var time=T((overdue?"逾期  ":"")+plan,full?13:12,overdue?Danger:closed?Sub:full?Ink:Sub);
            time.ToolTip=TimeTip(e);
            if(full){
                var stamp=H(Icon("\uE823",14,overdue?Danger:Sub),Space(8),time);
                Add(line,stamp,3);
            }else{
                var stamp=Box(time);stamp.VerticalAlignment=VerticalAlignment.Center;
                if(e.Start>=0&&!closed&&e.Estimate>0){
                    // Keep the full period in the tooltip while a narrow sticky note shows just the start.
                    line.SizeChanged+=delegate{
                        time.Text=(overdue?"逾期  ":"")+(line.ActualWidth<340?HM(e.Start):plan);
                    };
                }
                Add(line,stamp,3);
            }
        }
        if(!closed){
            var start=StartButton(e,active?cat.Color:Sub,current);
            if(!full)start.Padding=M(5,6);
            start.VerticalAlignment=VerticalAlignment.Center;Add(line,start,4);
        }
        if(full){
            var more=I("\uE712",()=>StatusMenu(line,e),e.Status==2?"任务菜单":"状态和更多操作");
            more.VerticalAlignment=VerticalAlignment.Center;Add(line,more,5);
        }
        var box=Box(line,active?Tint(cat.Color,"22"):"Transparent",9);
        if(full)box.Padding=M(2,7);
        box.MinHeight=full?63:34;
        if(e.Status==0&&!e.Inbox){
            box.AllowDrop=true;
            box.Drop+=(s,a)=>{
                var id=a.Data.GetData("ShiguangTask") as string;
                var moving=data.Items.FirstOrDefault(x=>x.Id==id);
                if(moving!=null){a.Handled=true;MoveBefore(moving,e);}
            };
        }
        return box;
    }
    StackPanel Tasks(List<Entry> tasks,bool full,DateTime now,bool forceShow=false,Entry activeTask=null,bool filtered=false){
        var panel=Stack();
        var current=forceShow?activeTask:data.ActiveTask();
        bool daily=full&&!forceShow;
        bool pendingHeader=false,closedHeader=false;
        foreach(var e in tasks){
            if(!forceShow&&data.Fold&&e.Status>=2&&(!full||focusTask!=e.Id))continue;
            bool closed=e.Status>=2;
            if(daily&&e.Running==0&&(closed?!closedHeader:!pendingHeader)){
                string label="待办";int count=tasks.Count(x=>x.Status<2&&x.Running==0);
                if(closed){
                    int done=data.Fold?(e.Status==2?1:0):tasks.Count(x=>x.Status==2);
                    int cancelled=data.Fold?(e.Status==3?1:0):tasks.Count(x=>x.Status==3);
                    count=done+cancelled;
                    label=done==0?"已取消":cancelled==0?"已完成":"已完成与已取消";
                    closedHeader=true;
                }else pendingHeader=true;
                var heading=H(T(label,closed?15:18,closed?Sub:Ink,true),Space(9),T(count.ToString(),15,Sub));
                heading.Margin=new Thickness(1,panel.Children.Count==0?2:12,0,10);
                Add(panel,heading);
                if(!closed){var edge=Rule();edge.Margin=new Thickness(0);Add(panel,edge);}
            }
            var box=e.Running!=0?RunningCard(e,now,full):TaskRow(e,now,full,current);
            box.Tag=e;
            if(full&&e.Id==focusTask){
                box.Background=B(Pale);box.Loaded+=delegate{box.BringIntoView();};focusTask=null;
            }
            Add(panel,box);
            if(full&&e.Running==0){var rule=Rule();rule.Margin=M(2);Add(panel,rule);}
        }
        if(panel.Children.Count==0){
            var hint=T(tasks.Count==0?(filtered?"当前分类暂无安排":"这一天还没有安排"):"已折叠完成和取消的任务",14,Sub);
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
        choices.Add(Choice("步骤与子任务",()=>ManageSubtasks(e),"\uE9D5"));
        if(e.Running==0&&e.Status<2&&data.CanActivate(e))
            choices.Add(Choice(data.UsePomodoro?"用连续计时开始":"用番茄钟开始",()=>LaunchTimer(e,!data.UsePomodoro),"\uE916"));
        if(e.Running!=0)choices.Add(Choice("迷你专注",ShowMiniFocus,"\uE8A7"));
        if(e.Status<2)choices.Add(Choice(e.FocusDay==Book.Key(DateTime.Today)?"移出今日重点":"加入今日重点",
            ()=>ToggleFocus(e),"\uE734"));
        var today=DateTime.Today;
        var dates=new HashSet<DateTime>();
        Action<string,DateTime,string> offer=(label,date,icon)=>{
            if(!dates.Add(date))return;
            choices.Add(Choice(label,()=>ShiftTasks(new[]{e},date),icon,group:dates.Count==1,
                hint:"改期至 "+date.ToString("M月d日 dddd")));
        };
        if(!e.Inbox)offer("顺延一天",Book.Date(e.Day).AddDays(1),"\uE72A");
        offer("今天",today,"\uE787");
        offer("明天",today.AddDays(1),"\uE8B5");
        offer("下周一",Book.Monday(today).AddDays(7),"\uE8D1");
        choices.Add(Choice("选择日期…",()=>{var day=DateChoice(e.Inbox?DateTime.Today:Book.Date(e.Day));if(day.HasValue)ShiftTasks(new[]{e},day.Value);},"\uE823"));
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
