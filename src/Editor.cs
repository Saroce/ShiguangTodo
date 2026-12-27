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
    void ShowForm(Window w,StackPanel body,TextBox focus,Action save,UIElement headerAction=null){
        var actions=(UIElement)body.Children[body.Children.Count-1];body.Children.Remove(actions);
        w.ContentRendered+=delegate{focus.Focus();focus.SelectAll();};
        w.PreviewKeyDown+=(s,a)=>{
            if(a.Key!=Key.Return||(Keyboard.Modifiers!=ModifierKeys.Control&&Keyboard.FocusedElement!=focus))return;
            // A typed DatePicker date is committed when its text box loses focus.
            a.Handled=true;if(Keyboard.FocusedElement!=focus)focus.Focus();save();
        };
        Present(w,body,actions,w.Title.Contains("分类")?"\uE8EC":"\uE8FD",Blue,Pale,headerAction);
    }
    void Present(Window w,StackPanel body,UIElement actions,string glyph,string fg,string tint,UIElement headerAction=null){
        var close=I("\uE711",w.Close,"关闭  Esc");
        var commands=headerAction==null?(UIElement)close:H(headerAction,
            new Border{Background=B(Line),Width=1,Height=18,Margin=M(9)},close);
        var header=Pair(H(Box(Icon(glyph,18,fg),tint,10,10),Space(11),T(w.Title,20,Ink,true)),
           commands);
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
    FrameworkElement WithLeadingIcon(Button action,TextBlock icon){
        var row=G();Add(row,action);Add(row,icon);
        icon.IsHitTestVisible=false;icon.HorizontalAlignment=HorizontalAlignment.Left;
        icon.Margin=new Thickness(5,0,0,0);action.Padding=new Thickness(27,6,5,6);
        return row;
    }
    void MarkOptions(ComboBox box,string[] palette){
        var labels=(string[])box.ItemsSource;
        int index=box.SelectedIndex;
        // Templates give the collapsed selection its own visual before the popup has been measured.
        var template=(DataTemplate)FindResource("MarkedOption");
        box.ItemsSource=labels.Select((label,i)=>{
            var item=new ComboBoxItem{Content=new {Label=label,Color=B(palette[i])},
                ContentTemplate=template,HorizontalContentAlignment=HorizontalAlignment.Left};
            TextSearch.SetText(item,label);return item;
        }).ToList();
        box.SelectedIndex=index;
    }
    bool Delete(Entry e){
        var later=data.Items.Where(t=>e.Series!=null&&t.Series==e.Series&&String.CompareOrdinal(t.Day,e.Day)>0).ToList();
        bool include=false;
        var cat=data.Cat(e.Cat);
        var name=WrapText(e.Title,15,Ink,true);
        var meta=WrapText((e.Inbox?"收件箱":Book.Date(e.Day).ToString("yyyy年M月d日"))+"   ·   "+cat.Name+"   ·   已用 "+SpanText(e.Logged+e.Elapsed(DateTime.Now)),12,Sub);
        var task=G(19,-1);var marker=Dot(cat.Color,9);marker.HorizontalAlignment=HorizontalAlignment.Left;
        Add(task,marker);Add(task,Stack(name,Space(4),meta),1);
        var summary=WrapText(RemovalSummary(new[]{e},DateTime.Now),13,Sub);
        var body=Stack(Space(2),Box(task,Soft,10,13),Space(13),WrapText("任务与用时将移入回收站，30 天内可以恢复。正在计时的任务会在此刻结算。",14,Sub),Space(8),summary);
        var w=Form("删除任务",456);
        if(data.ChildrenOfTask(e.Id).Any())Add(body,WrapText("子任务会保留，恢复父任务后会重新关联。",13,Blue));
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
    void Edit(Entry old,DateTime day,string category,int start=-1,int durationHint=30,Entry template=null,string parentId=null,bool inbox=false,string rawDraft=null,Action onSaved=null){
        if(dialog!=null){dialog.Activate();return;}
        bool fresh=old==null;
        var e=old??(template!=null?template.PlanFor(day):new Entry{Day=Book.Key(day),Original=Book.Key(day),Start=start,Estimate=durationHint,Cat=category??data.Categories[0].Id});
        if(fresh){e.ParentId=parentId;e.Inbox=inbox;}
        else inbox=e.Inbox;
        if(data.Cat(e.Cat)==null)e.Cat=data.Categories[0].Id;
        var w=Form(fresh?(parentId==null?"新建任务":"新建子任务"):"编辑任务");
        var title=Input(e.Title,120);title.FontSize=17;title.Height=48;title.Tag="想完成什么？";
        System.Windows.Automation.AutomationProperties.SetName(title,"任务名称");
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
        var date=new DatePicker{SelectedDate=inbox?DateTime.Today:day};
        var due=new DatePicker{SelectedDate=e.DueDay==null?(DateTime?)null:Book.Date(e.DueDay),
            ToolTip="可选，改期时会保留截止日期",Tag="截止日期"};
        var clearDue=I("\uE711",()=>{due.SelectedDate=null;due.Text="";},"清除截止日期");
        Action showClear=()=>clearDue.Visibility=due.SelectedDate.HasValue?Visibility.Visible:Visibility.Collapsed;
        due.SelectedDateChanged+=delegate{showClear();};showClear();
        var tags=Input(String.Join(" ",e.Tags),600);tags.Tag="用空格或逗号分隔";
        tags.ToolTip="可输入多个标签，例如 #阅读 #周末。按空格、逗号、分号或 # 分隔。";
        var time=Input(e.Start<0?"":HM(e.Start),5);time.ToolTip="例如 09:30，留空为全天";
        time.Tag="全天";
        var minutes=Input(e.Estimate.ToString(),4);
        minutes.ToolTip="输入 0 至 1440 分钟。填 0 时手动完成。";
        var logDay=inbox?DateTime.Today:day;
        string logKey=Book.Key(logDay);
        long original=e.Seconds.ContainsKey(logKey)?e.Seconds[logKey]:0;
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
        var err=WrapText("",13,Danger);
        err.Margin=new Thickness(0,0,0,8);err.Visibility=Visibility.Collapsed;
        var later=fresh?new Entry[0]:LaterPlans(e);
        var series=new CheckBox{Content="同时修改后续 "+later.Length+" 条未调整的待办",Style=(Style)FindResource("TaskCheck"),
            ToolTip="仅同步本次修改的计划字段，保留已开始、已完成、单独调整过的任务和实际用时。",Margin=Top(8)};
        var asTemplate=new CheckBox{Content="保存为常用模板",Style=(Style)FindResource("TaskCheck"),Margin=Top(8)};
        var switchPlan=Btn(null,null);
        var planIcon=Icon("\uE715",14,Blue);
        var schedule=Two(Field("计划日期",date),Field("开始时间",WithSuffix(time,Icon("\uE823",14,Sub))));
        var unscheduled=Box(H(Icon("\uE715",15,Blue),Space(8),T("收件箱",13,Blue,true),Space(12),
            T("暂不排期，可单独设置截止日期。",13,Sub)),Soft,8,10);
        unscheduled.Margin=Top(12);
        var details=Stack(Two(Field("任务状态",status),
                Field(fresh?"实际用时":logDay.ToString("M/d")+" 实际用时"+(actual.IsEnabled?"":" · 计时中"),WithSuffix(actual,T("分钟",13,Sub)))),
            Two(Field("截止日期（可选）",Pair(due,clearDue)),Field("标签",tags)),
            Space(13),note,later.Length>0?series:null);
        var alertField=Field("提醒",remind);
        var recurrence=fresh&&e.ParentId==null?Two(Field("重复规则",repeat),lastField):null;
        // Existing tasks keep their editable details visible. A new task needs only the plan.
        var extras=Stack(fresh?details:null,Two(Field("优先级",priority),alertField),recurrence,asTemplate);
        bool expanded=e.Priority!=0||e.Remind>=0||fresh&&(e.DueDay!=null||e.Tags.Count>0||e.Note.Length>0);
        var more=Btn(null,null,null,"Transparent",0,6);
        more.HorizontalAlignment=HorizontalAlignment.Left;
        Action showOptions=()=>{
            extras.Visibility=expanded?Visibility.Visible:Visibility.Collapsed;
            string hint=inbox?"优先级与模板":recurrence==null?"优先级与提醒":"优先级、提醒与重复";
            more.Content=H(Icon(expanded?"\uE70E":"\uE70D",12,Blue),Space(7),
                T(expanded?"收起选项":"更多选项",13,Blue,true),Space(11),
                expanded?null:T(hint,12,Sub),!expanded&&fresh?T("  ·  截止日期与标签",12,Sub):null);
            more.ToolTip=expanded?"收起后仍保留填写的内容":(fresh?"状态、实际用时、截止日期、标签、备注、":"")+hint;
        };
        more.Click+=delegate{
            expanded=!expanded;showOptions();
            // Reveal the first new row on short screens without jumping to the end of the form.
            if(expanded){w.UpdateLayout();extras.BringIntoView(new Rect(0,0,extras.ActualWidth,80));}
        };
        Action planState=()=>{
            switchPlan.Content=T(inbox?"安排日期":"放入收件箱",13,Blue,true);
            switchPlan.ToolTip=inbox?"设置计划日期、时间和提醒":"保留截止日期，暂不安排开始时间、重复和提醒";
            planIcon.Text=inbox?"\uE787":"\uE715";
            schedule.Visibility=alertField.Visibility=inbox?Visibility.Collapsed:Visibility.Visible;
            if(recurrence!=null)recurrence.Visibility=schedule.Visibility;
            unscheduled.Visibility=inbox?Visibility.Visible:Visibility.Collapsed;
            series.Visibility=schedule.Visibility;
            err.Visibility=Visibility.Collapsed;
            showOptions();
        };
        switchPlan.Click+=delegate{
            // Unscheduled capture should not discard an explicitly typed date or time.
            if(!String.IsNullOrEmpty(rawDraft)&&template!=null&&rawDraft!=template.Title){
                if(!inbox&&title.Text==template.Title)title.Text=rawDraft;
                else if(inbox&&title.Text==rawDraft)title.Text=template.Title;
            }
            inbox=!inbox;planState();
        };planState();
        // An error in a collapsed section should be reachable without guessing where to look.
        Action<FrameworkElement,string> invalid=(input,message)=>{
            if(extras.IsAncestorOf(input)&&!expanded){expanded=true;showOptions();}
            err.Text=message;err.Visibility=Visibility.Visible;
            w.UpdateLayout();input.Focus();input.BringIntoView(new Rect(0,-25,input.ActualWidth,input.ActualHeight+28));
            var textBox=input as TextBox;if(textBox!=null)textBox.SelectAll();
        };
        bool manage=false,saved=false;
        Action save=()=>{
            int duration,logged,at=-1;TimeSpan t;
            err.Visibility=Visibility.Collapsed;
            if(title.Text.Trim()==""){invalid(title,"请先填写任务名称");return;}
            if(!inbox&&(!date.SelectedDate.HasValue||date.SelectedDate.Value.Year<1902||date.SelectedDate.Value.Year>2099)){invalid(date,"计划日期请选在 1902 至 2099 年之间");return;}
            if(!inbox&&time.Text.Trim()!=""){
                if(!TimeSpan.TryParseExact(time.Text.Trim(),new[]{@"h\:mm",@"hh\:mm"},null,out t)||t.TotalHours>=24){invalid(time,"开始时间请填写 00:00 至 23:59，例如 09:30");return;}
                at=(int)t.TotalMinutes;
            }
            if(!inbox&&at<0&&remind.SelectedIndex!=0){invalid(time,"开启提醒时请填写开始时间");return;}
            if(!int.TryParse(minutes.Text,out duration)||duration<0||duration>1440){invalid(minutes,"预计用时请填写 0 至 1440 的整数分钟");return;}
            if(!int.TryParse(actual.Text,out logged)||logged<0||logged>1440){invalid(actual,"实际用时请填写 0 至 1440 的整数分钟");return;}
            if(due.SelectedDate.HasValue&&(due.SelectedDate.Value.Year<1902||due.SelectedDate.Value.Year>2099)){invalid(due,"截止日期请选在 1902 至 2099 年之间");return;}
            System.Collections.Generic.List<string> parsedTags;string reason;
            if(!TagRules.TryParse(tags.Text,out parsedTags,out reason)){invalid(tags,reason);return;}
            var d=inbox?(fresh?DateTime.Today:day):date.SelectedDate.Value.Date;
            int alert=inbox?-1:reminders[remind.SelectedIndex];
            int rule=inbox||e.ParentId!=null?0:repeat.SelectedIndex;
            if(rule!=0 && (last.SelectedDate==null||last.SelectedDate<=d||last.SelectedDate>d.AddDays(730))){invalid(last,"重复截止日需在任务日期之后的两年内");return;}
            if(!fresh&&inbox&&!e.Inbox&&(e.Series!=null||e.Start>=0)&&!Notice("移入收件箱",
                "将清除这项任务的开始时间和计划提醒。"+(e.Series!=null?"这一次会脱离重复系列，其他日期保持不变。":"")+"截止日期与实际用时保留。",confirm:"移入收件箱"))return;
            var now=DateTime.Now;
            if(data.CompleteDue(now)){ClearUndo();Changed();}
            if(status.SelectedIndex==1&&!data.CanActivate(e)){
                invalid(status,WaitingTip(data.ActiveTask()));return;
            }
            if(data.NeedsSettlement(e,duration,now)){
                if(!Notice("保留已用时间","新的预计时长不超过已用时间。现在完成任务并保留已计入的 "+SpanText(e.Elapsed(now)+e.Logged)+" 吗？",null,"保留并完成"))return;
                now=DateTime.Now;
            }
            var prior=e.Copy();
            var affected=!inbox&&series.IsChecked==true?later:new Entry[0];
            int oldCount=data.Items.Count;
            BeginChange(fresh?new Entry[0]:affected.Concat(new[]{e}).ToArray());
            if(e.Day!=Book.Key(d)||e.Start!=at||e.Remind!=alert||inbox!=e.Inbox)e.ResetReminder();
            if(e.Day!=Book.Key(d)||inbox!=e.Inbox)e.Order=0;
            e.Inbox=inbox;e.Tags=parsedTags;e.DueDay=due.SelectedDate.HasValue?Book.Key(due.SelectedDate.Value):null;
            if(inbox)e.Series=null;
            e.Title=title.Text.Trim();e.Cat=data.Categories[cats.SelectedIndex].Id;e.Day=Book.Key(d);e.Start=at;e.Note=note.Text.Trim();
            data.ChangeEstimate(e,duration,now);e.Remind=alert;e.Priority=priority.SelectedIndex;
            if(logged!=original/60 && actual.IsEnabled)e.Seconds[fresh?e.Day:logKey]=logged*60L;
            // A countdown can finish while this modal editor is still open.
            if(!timing||e.Running!=0)data.SetStatus(e,status.SelectedIndex,now);
            if(fresh){e.Original=inbox?null:e.Day;data.Items.Add(e);}
            else if(prior.Inbox&&!inbox&&e.Original==null)e.Original=e.Day;
            data.CompleteDue(now);
            if(fresh&&rule!=0)data.Repeat(e,rule,last.SelectedDate.Value);
            if(fresh)TrackAdditions(oldCount);
            else {e.Customized=true;ApplySeries(prior,e,affected);}
            e.Record((fresh?"新建   ":"编辑   ")+e.Title+" · "+ScheduleLabel(e)+" · "+PlanTime(e)+" · "+e.Estimate+" 分钟"+
                (e.DueDay!=null?" · 截止 "+e.DueDay:prior.DueDay!=null?" · 已清除截止日期":"")+
                (e.Tags.Count>0?" · #"+String.Join(" #",e.Tags):prior.Tags.Count>0?" · 已清除标签":""));
            if(asTemplate.IsChecked==true)data.Templates.Add(e.PlanFor(inbox?DateTime.Today:d));
            if(!inbox){selected=d;if(page==InboxPage)inboxScheduled=d;}
            else{inboxBlock=0;inboxScheduled=null;}
            if(filter!=null&&filter==category)filter=e.Cat;
            if(!inbox&&!prior.Inbox&&deskFilter!=null&&deskFilter==category)deskFilter=e.Cat;
            saved=true;
            if(onSaved!=null)onSaved();
            w.Close();Changed();
        };
        var steps=Small("步骤与子任务",()=>{manage=true;save();if(!saved)manage=false;});
        steps.ToolTip="保存任务并管理步骤与子任务";
        var shortcutHint=T("回车保存",12,Sub);
        title.GotKeyboardFocus+=delegate{shortcutHint.Text="回车保存";};
        title.LostKeyboardFocus+=delegate{shortcutHint.Text="Ctrl+Enter 保存";};
        var shortcuts=H(Icon("\uE751",14,Sub),Space(7),shortcutHint);
        shortcuts.ToolTip="在任务名称中按回车保存，在其他位置按 Ctrl+Enter 保存，按 Esc 取消";
        var submit=Primary("保存任务",save);submit.ToolTip=shortcuts.ToolTip;
        var actions=Pair(fresh?(UIElement)shortcuts:DeleteLink("删除任务",()=>{if(Delete(e))w.Close();}),
            RightActions(CancelButton(w,false),submit));
        var body=Stack(Space(6),title,Space(3),schedule,unscheduled,
            e.Status==2&&e.StartedAt!=null?T(TaskTime(e),13,Blue,true):null,
            Space(3),Two(Field("分类",cats),Field("预计用时",WithSuffix(minutes,T("分钟",13,Sub)))),
            EstimateHint(e,title,cats,status,minutes),fresh?null:details,Space(6),Rule(),
            Pair(more,H(WithLeadingIcon(steps,Icon("\uE9D5",14,Sub)),fresh?null:Small("任务历史",()=>ShowHistory(e)))),
            extras,Stack(err,actions));
        ShowForm(w,body,title,save,WithLeadingIcon(switchPlan,planIcon));
        if(saved&&manage)ManageSubtasks(e);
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
            if(data.SmartLists.Any(x=>x.Category==cat.Id)){error.Text="请先在「计划 → 列表 → 智能清单」修改引用此分类的清单。";return;}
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
