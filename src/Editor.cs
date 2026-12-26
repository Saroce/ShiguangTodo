using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
namespace Shiguang {
partial class App {
    Window Form(string title,int width=536){
        ApplyTheme();
        var w=new Window{Title=title,Width=width,SizeToContent=SizeToContent.Height,MaxHeight=SystemParameters.WorkArea.Height*.93,
            ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=B(Paper),Topmost=widgets.Values.Any(v=>v.Topmost&&v.IsVisible)};
        var owner=dialog??(main!=null&&main.IsActive?main:null);
        if(owner!=null&&owner.IsVisible){w.Owner=owner;w.WindowStartupLocation=WindowStartupLocation.CenterOwner;}
        w.WindowStyle=WindowStyle.None;w.AllowsTransparency=true;w.Background=Brushes.Transparent;
        StyleWindow(w);w.KeyDown+=(s,a)=>{if(a.Key==Key.Escape){a.Handled=true;w.Close();}};
        return w;
    }
    void ShowForm(Window w,StackPanel body,TextBox focus,Action save){
        var actions=(UIElement)body.Children[body.Children.Count-1];body.Children.Remove(actions);
        w.ContentRendered+=delegate{focus.Focus();focus.SelectAll();};
        w.PreviewKeyDown+=(s,a)=>{if((a.Key==Key.Return && (Keyboard.Modifiers==ModifierKeys.Control || Keyboard.FocusedElement==focus))){a.Handled=true;save();}};
        Present(w,body,actions,w.Title.Contains("分类")?"\uE8EC":"\uE8FD",Blue,Pale);
    }
    void Present(Window w,StackPanel body,UIElement actions,string glyph,string fg,string tint){
        var header=Pair(H(Box(Icon(glyph,18,fg),tint,10,10),Space(11),T(w.Title,20,Ink,true)),
           I("\uE711",w.Close,"关闭  Esc"));
        var head=Box(header,"Transparent");head.Padding=new Thickness(23,18,20,8);
        head.MouseLeftButtonDown+=(s,e)=>{if(e.ButtonState==MouseButtonState.Pressed)w.DragMove();};
        var footer=Box(actions,Soft);
        footer.CornerRadius=new CornerRadius(0,0,16,16);footer.Padding=new Thickness(24,13,24,15);
        body.Margin=new Thickness(24,6,24,14);
        var shell=Rows(0,-1,0);
        Add(shell,head);Add(shell,Scroll(body),0,1);Add(shell,footer,0,2);
        var frame=Box(shell,Paper,17,0,Line);frame.Margin=new Thickness(14);
        var shadow=Box(null,Paper,17);shadow.Margin=frame.Margin;
        shadow.Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=19,ShadowDepth=3,Opacity=.24,Color=B("#0E3154").Color};
        var layers=G();Add(layers,shadow);Add(layers,frame);w.Content=layers;
        var old=dialog;dialog=w;try{w.ShowDialog();}finally{dialog=old;}
    }
    FrameworkElement Field(string name,FrameworkElement input){
        var label=T(name,13,Sub);label.Margin=new Thickness(0,11,0,5);return Stack(label,input);
    }
    static Grid Two(UIElement a,UIElement b){var g=G(-1,14,-1);Add(g,a);Add(g,b,2);return g;}
    static ComboBox Combo(string[] items,int index=0){return new ComboBox{ItemsSource=items,SelectedIndex=index,MinHeight=38};}
    static TextBox Input(string value,int max=100){return new TextBox{Text=value,MaxLength=max,MinHeight=38};}
    FrameworkElement WithSuffix(TextBox input,UIElement suffix){
        var row=G();input.Padding=new Thickness(11,6,52,6);Add(row,input);
        var label=Box(suffix);label.Margin=M(13);label.HorizontalAlignment=HorizontalAlignment.Right;
        label.IsHitTestVisible=false;Add(row,label);return row;
    }
    void MarkOptions(ComboBox box,string[] palette){
        var labels=(string[])box.ItemsSource;
        int index=box.SelectedIndex;
        box.ItemsSource=labels.Select((label,i)=>new ComboBoxItem{Content=H(Dot(palette[i]),Space(8),T(label,14)),HorizontalContentAlignment=HorizontalAlignment.Left}).ToList();
        box.SelectedIndex=index;
    }
    bool Delete(Entry e){
        var later=data.Items.Where(t=>e.Series!=null&&t.Series==e.Series&&String.CompareOrdinal(t.Day,e.Day)>0).ToList();
        bool include=false;
        var cat=data.Cat(e.Cat);
        var name=WrapText(e.Title,15,Ink,true);
        var meta=WrapText(Book.Date(e.Day).ToString("yyyy年M月d日")+"   ·   "+cat.Name+"   ·   已用 "+SpanText(e.Logged+e.Elapsed(DateTime.Now)),12,Sub);
        var task=G(19,-1);var marker=Dot(cat.Color,9);marker.HorizontalAlignment=HorizontalAlignment.Left;
        Add(task,marker);Add(task,Stack(name,Space(4),meta),1);
        var summary=WrapText(RemovalSummary(new[]{e},DateTime.Now),13,Sub);
        var body=Stack(Space(2),Box(task,Soft,10,13),Space(13),WrapText("任务与用时将移入回收站，30 天内可以恢复。正在计时的任务会在此刻结算。",14,Sub),Space(8),summary);
        var w=Form("删除任务",456);
        bool confirmed=false;
        var remove=RemoveButton("删除任务",()=>{confirmed=true;w.Close();});
        if(later.Count>0){
            var check=new CheckBox{Content="同时删除之后的 "+later.Count+" 条重复任务",Style=(Style)FindResource("TaskCheck")};
            check.Checked+=delegate{include=true;remove.Content=T("删除 "+(later.Count+1)+" 条任务",14,"#FFFFFF",true);summary.Text=RemovalSummary(later.Concat(new[]{e}).ToArray(),DateTime.Now);};
            check.Unchecked+=delegate{include=false;remove.Content=T("删除任务",14,"#FFFFFF",true);summary.Text=RemovalSummary(new[]{e},DateTime.Now);};
            Add(body,Space(13));Add(body,check);
        }
        var cancel=CancelButton(w);
        Present(w,body,RightActions(cancel,remove),"\uE74D",Danger,Tint("#E35460",data.Dark?"30":"19"));
        if(!confirmed)return false;
        Archive(include?later.Concat(new[]{e}).ToArray():new[]{e},DateTime.Now);Changed();return true;
    }
    void Edit(Entry old,DateTime day,string category,int start=-1,int durationHint=30,Entry template=null){
        if(dialog!=null){dialog.Activate();return;}
        bool fresh=old==null;
        var e=old??(template!=null?template.PlanFor(day):new Entry{Day=Book.Key(day),Original=Book.Key(day),Start=start,Estimate=durationHint,Cat=category??data.Categories[0].Id});
        if(data.Cat(e.Cat)==null)e.Cat=data.Categories[0].Id;
        var w=Form(fresh?"新建任务":"编辑任务");
        var title=Input(e.Title,120);title.FontSize=17;title.Height=47;title.Tag="想完成什么？";
        var cats=Combo(data.Categories.Select(c=>c.Name).ToArray(),data.Categories.IndexOf(data.Cat(e.Cat)));
        var status=Combo(States,e.Status);
        MarkOptions(cats,data.Categories.Select(c=>c.Color).ToArray());
        MarkOptions(status,new[]{"#9BB0C7","#448FE6","#32B68B","#B5BAC3"});
        var inProgress=(ComboBoxItem)status.Items[1];
        inProgress.IsEnabled=data.CanActivate(e);
        status.DropDownOpened+=delegate{inProgress.IsEnabled=data.CanActivate(e);};
        bool timing=e.Running!=0;
        if(timing){
            ((ComboBoxItem)status.Items[0]).IsEnabled=false;
            ((ComboBoxItem)status.Items[3]).IsEnabled=false;
        }
        var date=new DatePicker{SelectedDate=day};
        var time=Input(e.Start<0?"":HM(e.Start),5);time.ToolTip="例如 09:30，留空为全天";
        time.Tag="全天";
        var minutes=Input(e.Estimate.ToString(),4);
        long original=e.Seconds.ContainsKey(e.Day)?e.Seconds[e.Day]:0;
        var actual=Input((original/60).ToString(),4);actual.IsEnabled=e.Running==0;
        var priority=Combo(new[]{"普通","重要"},e.Priority);
        int[] reminders={-1,0,5,10,15,30,60};
        var remind=Combo(new[]{"关闭提醒","准时提醒","提前 5 分钟","提前 10 分钟","提前 15 分钟","提前 30 分钟","提前 1 小时"},Array.IndexOf(reminders,e.Remind));
        var repeat=Combo(new[]{"不重复","每天","工作日（周一至周五）","每周","每月"});
        var last=new DatePicker{SelectedDate=day.AddDays(28)};
        var lastField=Field("重复至",last);lastField.Visibility=Visibility.Collapsed;
        repeat.SelectionChanged+=delegate{lastField.Visibility=repeat.SelectedIndex==0?Visibility.Collapsed:Visibility.Visible;};
        var note=Input(e.Note,3000);note.TextWrapping=TextWrapping.Wrap;note.AcceptsReturn=true;note.Height=58;note.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        note.Tag="添加备注…";note.VerticalContentAlignment=VerticalAlignment.Top;note.Padding=new Thickness(12,9,12,6);
        var err=WrapText("",12,Danger);
        var later=fresh?new Entry[0]:LaterPlans(e);
        var series=new CheckBox{Content="同时修改后续 "+later.Length+" 条未调整的待办",Style=(Style)FindResource("TaskCheck"),
            ToolTip="仅同步本次修改的计划字段，保留已开始、已完成、单独调整过的任务和实际用时。",Margin=Top(8)};
        var asTemplate=new CheckBox{Content="保存为常用模板",Style=(Style)FindResource("TaskCheck"),Margin=Top(8)};
        Action save=()=>{
            int duration,logged,at=-1;TimeSpan t;
            if(title.Text.Trim()==""){err.Text="请先填写任务名称";return;}
            if(!date.SelectedDate.HasValue||date.SelectedDate.Value.Year<1902||date.SelectedDate.Value.Year>2099){err.Text="请选择 1902 至 2099 年之间的日期";return;}
            if(time.Text.Trim()!=""){
                if(!TimeSpan.TryParseExact(time.Text.Trim(),new[]{@"h\:mm",@"hh\:mm"},null,out t)||t.TotalHours>=24){err.Text="时间请填写 00:00 至 23:59，例如 09:30";return;}
                at=(int)t.TotalMinutes;
            }
            if(at<0&&remind.SelectedIndex!=0){err.Text="开启提醒时请填写开始时间";return;}
            if(!int.TryParse(minutes.Text,out duration)||duration<0||duration>1440||!int.TryParse(actual.Text,out logged)||logged<0||logged>1440){err.Text="计划和实际时长请填写 0 至 1440 的整数分钟";return;}
            var d=date.SelectedDate.Value.Date;
            if(repeat.SelectedIndex!=0 && (last.SelectedDate==null||last.SelectedDate<=d||last.SelectedDate>d.AddDays(730))){err.Text="重复截止日需在任务日期之后的两年内";return;}
            var now=DateTime.Now;
            if(data.CompleteDue(now)){ClearUndo();Changed();}
            if(status.SelectedIndex==1&&!data.CanActivate(e)){
                err.Text=WaitingTip(data.ActiveTask());return;
            }
            if(data.NeedsSettlement(e,duration,now)){
                if(!Notice("保留已用时间","新的预计时长不超过已用时间。现在完成任务并保留已计入的 "+SpanText(e.Elapsed(now)+e.Logged)+" 吗？",null,"保留并完成"))return;
                now=DateTime.Now;
            }
            var prior=e.Copy();
            var affected=series.IsChecked==true?later:new Entry[0];
            int oldCount=data.Items.Count;
            BeginChange(fresh?new Entry[0]:affected.Concat(new[]{e}).ToArray());
            if(e.Day!=Book.Key(d)||e.Start!=at||e.Remind!=reminders[remind.SelectedIndex])e.Notified=false;
            if(e.Day!=Book.Key(d))e.Order=0;
            e.Title=title.Text.Trim();e.Cat=data.Categories[cats.SelectedIndex].Id;e.Day=Book.Key(d);e.Start=at;e.Note=note.Text.Trim();
            data.ChangeEstimate(e,duration,now);e.Remind=reminders[remind.SelectedIndex];e.Priority=priority.SelectedIndex;
            if(logged!=original/60 && actual.IsEnabled)e.Seconds[fresh?e.Day:Book.Key(day)]=logged*60L;
            // A countdown can finish while this modal editor is still open.
            if(!timing||e.Running!=0)data.SetStatus(e,status.SelectedIndex,now);
            if(fresh){e.Original=e.Day;data.Items.Add(e);}
            data.CompleteDue(now);
            if(fresh&&repeat.SelectedIndex!=0)data.Repeat(e,repeat.SelectedIndex,last.SelectedDate.Value);
            if(fresh)TrackAdditions(oldCount);
            else {e.Customized=true;ApplySeries(prior,e,affected);}
            e.Record((fresh?"新建   ":"编辑   ")+e.Title+" · "+e.Day+" · "+PlanTime(e)+" · "+e.Estimate+" 分钟");
            if(asTemplate.IsChecked==true)data.Templates.Add(e.PlanFor(d));
            selected=d;
            if(filter!=null&&filter==category)filter=e.Cat;
            if(deskFilter!=null&&deskFilter==category)deskFilter=e.Cat;
            w.Close();Changed();
        };
        var extras=Stack(Two(Field("优先级",priority),Field("提醒",remind)),
            fresh?Two(Field("重复规则",repeat),lastField):null,asTemplate);
        bool expanded=e.Priority!=0||e.Remind>=0;
        var more=Btn(null,null,null,"Transparent",0,6);
        more.HorizontalAlignment=HorizontalAlignment.Left;
        Action toggle=()=>{
            extras.Visibility=expanded?Visibility.Visible:Visibility.Collapsed;
            more.Content=H(Icon(expanded?"\uE70E":"\uE70D",12,Blue),Space(7),
                T(expanded?"收起更多设置":fresh?"优先级、提醒与重复":"优先级与提醒",13,Blue,true));
        };
        more.Click+=delegate{expanded=!expanded;toggle();};toggle();
        var body=Stack(title,
            Two(Field("便签分类",cats),Field("任务状态",status)),
            Two(Field("计划日期",date),Field("计划开始时间",WithSuffix(time,Icon("\uE823",15,Blue)))),
            e.Status==2&&e.StartedAt!=null?T(TaskTime(e),13,Blue,true):null,
            Two(Field("预计用时",WithSuffix(minutes,T("分钟",13,Sub))),Field(fresh?"实际用时":day.ToString("M/d")+" 实际用时"+(actual.IsEnabled?"":" · 计时中"),WithSuffix(actual,T("分钟",13,Sub)))),
            Space(15),note,later.Length>0?series:null,Space(9),
            Pair(more,fresh?(UIElement)Space(1):Small("任务历史",()=>ShowHistory(e),true)),extras,err,
            Pair(fresh?(UIElement)H(Icon("\uE751",14,Sub),Space(7),T("回车快速保存",12,Sub)):DeleteLink("删除任务",()=>{if(Delete(e))w.Close();}),
                RightActions(CancelButton(w,false),Primary("保存任务",save))));
        ShowForm(w,body,title,save);
    }
    Button DeleteLink(string text,Action remove){
        var b=Btn(H(Icon("\uE74D",14,Danger),Space(6),T(text,13,Danger)),remove);
        b.HorizontalAlignment=HorizontalAlignment.Left;
        return b;
    }
    void CategoryForm(Category old){
        var w=Form(old==null?"新建分类":"编辑分类",424);
        var cat=old??new Category{Color="#398FE6",Goal=300};
        var name=Input(cat.Name??"",10);var goal=Input((cat.Goal/60.0).ToString("0.##"),6);
        string color=cat.Color;
        var colors=H();
        Action palette=null;
        palette=()=>{
            colors.Children.Clear();
            foreach(var hex in new[]{"#398FE6","#35B98B","#9868E4","#F5994D","#DB6177","#238996","#917260","#75839B"})
                Add(colors,Btn(Dot(hex,21),()=>{color=hex;palette();},null,color==hex?Pale:"Transparent",8,7));
        };palette();
        var error=WrapText("",12,Danger);
        Action save=()=>{
            double h;
            if(name.Text.Trim()==""||data.Categories.Any(c=>c!=cat&&c.Name==name.Text.Trim())){error.Text="请填写未使用的分类名称";return;}
            if(!double.TryParse(goal.Text,out h)||double.IsNaN(h)||h<0||h>168){error.Text="每周目标范围为 0 至 168 小时";return;}
            cat.Name=name.Text.Trim();cat.Color=color;cat.Goal=(int)Math.Round(h*60);
            if(old==null)data.Categories.Add(cat);w.Close();Changed();
        };
        var del=DeleteLink("删除分类",()=>{
            if(data.Categories.Count==1||data.Items.Any(e=>e.Cat==cat.Id)){error.Text="只能删除没有任务的分类，至少保留一个";return;}
            if(data.Trash.Concat(data.Templates).Any(e=>e.Cat==cat.Id)){error.Text="回收站或模板仍在使用该分类，请先处理相关项目。";return;}
            if(!Notice("删除分类","确定删除空分类「"+cat.Name+"」吗？删除后无法撤销。",confirm:"删除分类",destructive:true))return;
            if(data.Pins.Contains(cat.Id))HideWidget(cat.Id);
            ClearUndo();data.Windows.Remove(cat.Id);data.Categories.Remove(cat);filter=deskFilter=null;w.Close();Changed();
        });
        var body=Stack(Field("名称",name),Field("分类颜色",colors),Field("每周目标（小时，0 表示不设目标）",goal),
            Space(10),error,Space(4),Pair(old==null?(UIElement)Space(1):del,RightActions(CancelButton(w,false),Primary("保存分类",save))));
        ShowForm(w,body,name,save);
    }
}
}
