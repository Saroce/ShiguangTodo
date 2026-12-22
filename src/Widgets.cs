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
        var lookup=data.Items.Where(x=>x.Status!=3&&(cat==null||x.Cat==cat)).ToLookup(x=>x.Day);
        for(int i=0;i<weeks*7;i++){
            DateTime day=start.AddDays(i);
            bool active=day==selected,today=day==DateTime.Today,outside=day.Month!=selected.Month;
            var list=lookup[Book.Key(day)].OrderBy(x=>x.Start).ToList();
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
            string tip=day.ToString("M月d日")+"  "+info.Details+"\n双击添加任务"+string.Concat(list.Take(10).Select(t=>"\n"+(t.Start>=0?HM(t.Start)+"  ":"")+t.Title));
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
    FrameworkElement Todo(string cat,string key){
        var g=Rows(0,0,-1,0,0);
        if(key=="todo"){
            var tabs=new WrapPanel{Margin=Top(7)};
            Add(tabs,Small("全部",()=>{deskFilter=null;Refresh();},cat==null));
            foreach(var c in data.Categories)Add(tabs,Btn(H(Dot(c.Color,7),Space(5),T(c.Name,13,c.Id==cat?Blue:Sub,c.Id==cat)),()=>{deskFilter=c.Id;Refresh();},null,c.Id==cat?Pale:"Transparent",8,5));
            Add(g,new ScrollViewer{Content=tabs,MaxHeight=66,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        }
        Add(g,Rule(),0,1);
        var list=data.ForDay(selected,cat).ToList();
        var panel=Tasks(list,false);
        ScrollViewer old;double offset=scrollers.TryGetValue(key,out old)?old.VerticalOffset:0;
        var scroll=Scroll(panel);scrollers[key]=scroll;scroll.ScrollToVerticalOffset(offset);Add(g,scroll,0,2);
        var plus=Btn(H(Icon("\uE710",14,Blue),Space(9),T("添加任务",14,Blue)),()=>Edit(null,selected,cat),null,"Transparent",7,9);
        plus.HorizontalAlignment=HorizontalAlignment.Left;
        Add(g,Pair(plus,H(I("\uE76B",()=>SelectDay(selected.AddDays(-1)),"前一天"),Small("今天",()=>SelectDay(DateTime.Today)),I("\uE76C",()=>SelectDay(selected.AddDays(1)),"后一天"))),0,3);
        int done=list.Count(e=>e.Status==2),total=list.Count(e=>e.Status!=3);
        var row=G(0,-1,0);row.Margin=new Thickness(5,7,8,2);
        Add(row,T("已完成 "+done+"/"+total+"    ",13,Sub));
        Add(row,Bar((double)done/Math.Max(1,total),Accent),1);Add(row,T("    "+Pct(done,total),13,Sub),2);
        Add(g,row,0,4);return g;
    }
    StackPanel Tasks(List<Entry> tasks,bool full,bool forceShow=false){
        var panel=Stack();
        foreach(var e in tasks){
            if(!forceShow&&data.Fold&&e.Status>=2)continue;
            var cat=data.Cat(e.Cat);bool active=e.Status==1,done=e.Status==2,closed=e.Status>=2;
            bool overdue=!closed&&Book.Date(e.Day)<DateTime.Today;
            var color=done?"#7D93AB":active?cat.Color:Sub;
            var line=G(0,0,-1,0,0,0);
            var mark=G();mark.Height=mark.Width=19;
            Add(mark,new System.Windows.Shapes.Ellipse{Stroke=B(closed?color:active?cat.Color:"#93A7BB"),StrokeThickness=1.5,Fill=done?B(color):Brushes.Transparent});
            if(active)Add(mark,Dot(cat.Color,10));
            if(closed){var sign=Icon(done?"\uE73E":"\uE711",11,done?"#FFFFFF":Sub);sign.HorizontalAlignment=HorizontalAlignment.Center;Add(mark,sign);}
            var check=Btn(mark,
                ()=>{data.SetStatus(e,done?0:2,DateTime.Now);Changed();},States[e.Status]+" · 点击"+(done?"重新打开":"完成")+" · 右键切换状态","Transparent",5,7);
            check.MouseRightButtonUp+=delegate{StatusMenu(check,e);};Add(line,check);
            var dot=Dot(cat.Color,8);dot.Margin=M(5);Add(line,dot,1);
            var title=T((e.Priority>0?"!  ":"")+e.Title,full?16:14,closed?Sub:Ink,active);
            if(closed)title.TextDecorations=TextDecorations.Strikethrough;
            var detail=full?T(cat.Name+"   ·   "+States[e.Status]+"   ·   预计 "+e.Estimate+" 分钟   ·   已用 "+SpanText(e.Logged+e.Elapsed(DateTime.Now)),12,Sub):null;
            var name=Btn(Stack(title,detail),()=>Edit(e,Book.Date(e.Day),e.Cat),e.Title+"\n"+cat.Name+" · "+States[e.Status]+" · "+(e.Note==""?"点击编辑":e.Note),"Transparent",5,5);
            name.HorizontalContentAlignment=HorizontalAlignment.Stretch;name.MouseRightButtonUp+=delegate{StatusMenu(name,e);};
            if(full)EnableDrag(name,e);
            Add(line,name,2);
            var time=T(e.Running!=0?Clock(e.Logged+e.Elapsed(DateTime.Now)):overdue?"逾期":e.Start>=0?HM(e.Start):active?"进行中":"",13,overdue?"#E05C57":active?cat.Color:Sub);
            if(e.Running!=0)clocks[time]=e;
            Add(line,time,3);
            if(!closed)Add(line,I(e.Running==0?"\uE768":"\uE769",()=>{data.ToggleTimer(e,DateTime.Now);Changed();},e.Running==0?"开始计时":"暂停计时",active?cat.Color:Sub),4);
            if(full)Add(line,I("\uE712",()=>StatusMenu(line,e),"状态和更多操作"),5);
            var box=Box(line,active?Tint(cat.Color,"28"):"Transparent",9,full?9:3);box.MinHeight=full?65:44;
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
        var dots=new[]{"#9BB0C7","#448FE6","#32B68B","#B5BAC3"};
        var choices=States.Select((s,i)=>Choice(s,()=>{data.SetStatus(e,i,DateTime.Now);Changed();},selected:e.Status==i,dot:dots[i])).ToList();
        choices.Add(Choice("编辑任务",()=>Edit(e,Book.Date(e.Day),e.Cat),"\uE70F",group:true));
        choices.Add(Choice("顺延一天",()=>{e.Day=Book.Key(Book.Date(e.Day).AddDays(1));e.Notified=false;Changed();},"\uE72A"));
        choices.Add(Choice("删除任务",()=>Delete(e),"\uE74D",group:true,warning:true));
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
            e.Day=Book.Key(d);if(hour>=0)e.Start=hour*60;e.Notified=false;Changed();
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
