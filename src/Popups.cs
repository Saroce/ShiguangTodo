using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Input;

namespace Shiguang {
partial class App {
    TextBlock WrapText(string message,double size,string color,bool bold=false){
        var t=T(message,size,color,bold);
        t.TextWrapping=TextWrapping.Wrap;t.TextTrimming=TextTrimming.None;
        t.LineHeight=Math.Ceiling(size*1.56);
        return t;
    }
    Button CancelButton(Window w,bool focus=true){
        var b=Btn(T("取消",14,Sub),w.Close,null,Paper,17,8);
        b.BorderBrush=B(Line);b.BorderThickness=new Thickness(1);
        if(focus)w.ContentRendered+=delegate{b.Focus();};
        return b;
    }
    static StackPanel RightActions(params Button[] controls){
        var p=H();p.HorizontalAlignment=HorizontalAlignment.Right;
        foreach(var b in controls){if(p.Children.Count>0)Add(p,Space(10));Add(p,b);}
        return p;
    }
    Button RemoveButton(string text,Action remove){
        return Btn(T(text,14,"#FFFFFF",true),remove,null,"#C33E4D",17,9);
    }
    bool Notice(string title,string message,string detail=null,string confirm=null,bool success=false,bool destructive=false){
        bool yes=false;
        var w=Form(title,466);
        var body=Stack(WrapText(message,14,Ink));
        if(!String.IsNullOrWhiteSpace(detail)){
            Add(body,Space(12));Add(body,Box(WrapText(detail,13,Sub),Soft,9,12));
        }
        Add(body,Space(3));
        Action accept=()=>{yes=true;w.Close();};
        var action=destructive?RemoveButton(confirm,accept):Primary(confirm??"知道了",accept);
        var buttons=confirm!=null?RightActions(CancelButton(w),action):RightActions(action);
        if(confirm==null)action.IsDefault=true;
        string color=success?(data.Dark?"#62D8A6":"#178361"):confirm==null?(data.Dark?"#FFBE72":"#A76112"):Blue;
        if(destructive)Present(w,body,buttons,"\uE74D",Danger,Tint("#E35460",data.Dark?"30":"19"));
        else Present(w,body,buttons,success?"\uE73E":confirm!=null?"\uE8B7":"\uE7BA",color,
            confirm!=null?Pale:Tint(success?"#39C899":"#EBA03C",data.Dark?"32":"20"));
        return yes;
    }
    sealed class MenuChoice {
        public string Label,Glyph,DotColor,Hint;
        public Action Invoke;
        public bool Selected,NewGroup,Warning;
    }
    static MenuChoice Choice(string label,Action fn,string glyph=null,bool selected=false,
        bool group=false,bool warning=false,string dot=null,string hint=null){
        return new MenuChoice{Label=label,Invoke=fn,Glyph=glyph,Selected=selected,NewGroup=group,Warning=warning,DotColor=dot,Hint=hint};
    }
    ContextMenu activeMenu;
    ContextMenu BuildMenu(FrameworkElement anchor,params MenuChoice[] entries){
        ApplyTheme();
        var menu=new ContextMenu{PlacementTarget=anchor,Placement=PlacementMode.MousePoint,
            FontFamily=new FontFamily("Microsoft YaHei UI"),FontSize=14,UseLayoutRounding=true,HasDropShadow=false,
            Style=(Style)FindResource("FlyoutMenu"),MaxHeight=Math.Min(570,SystemParameters.WorkArea.Height*.87)};
        TextOptions.SetTextFormattingMode(menu,TextFormattingMode.Display);
        foreach(var option in entries){
            if(option.NewGroup)menu.Items.Add(new Separator{Style=(Style)FindResource("MenuDivider")});
            var row=G(20,10,-1,24);
            string color=option.Warning?Danger:option.Selected?Blue:Ink;
            FrameworkElement icon=option.DotColor!=null?(FrameworkElement)Dot(option.DotColor,10):Icon(option.Glyph??"\uE8A5",15,option.Selected?Blue:option.Warning?Danger:Sub);
            icon.HorizontalAlignment=HorizontalAlignment.Center;
            Add(row,icon);
            var label=T(option.Label,14,color,option.Selected);
            label.MaxWidth=285;label.HorizontalAlignment=HorizontalAlignment.Left;
            Add(row,label,2);
            if(option.Selected){
                var mark=Icon("\uE73E",14,Blue);mark.HorizontalAlignment=HorizontalAlignment.Right;Add(row,mark,3);
            }
            var item=new MenuItem{Header=row,ToolTip=option.Hint,Style=(Style)FindResource("FlyoutItem"),
                Background=B(option.Selected?Pale:"Transparent"),Tag=option.Warning?"warning":"normal"};
            System.Windows.Automation.AutomationProperties.SetName(item,option.Label+(option.Selected?"，已选":""));
            item.Click+=delegate{menu.IsOpen=false;option.Invoke();};
            menu.Items.Add(item);
        }
        return menu;
    }
    void Popup(FrameworkElement anchor,params MenuChoice[] entries){
        OpenMenu(anchor,PlacementMode.MousePoint,entries);
    }
    void Dropdown(Button anchor,params MenuChoice[] entries){
        OpenMenu(anchor,PlacementMode.Bottom,entries);
    }
    void OpenMenu(FrameworkElement anchor,PlacementMode placement,MenuChoice[] entries){
        if(activeMenu!=null)activeMenu.IsOpen=false;
        var menu=BuildMenu(anchor,entries);menu.Placement=placement;activeMenu=menu;
        menu.Closed+=delegate{if(activeMenu==menu)activeMenu=null;};
        if(anchor==null){
            menu.Opened+=delegate{
                var source=PresentationSource.FromVisual(menu) as HwndSource;
                if(source!=null)Native.SetForegroundWindow(source.Handle);
            };
        }
        menu.IsOpen=true;
    }
    MenuChoice[] TrayChoices(){
        return new[]{
            Choice("打开计划中心",()=>Open(1),"\uE8D1"),
            Choice("新建今日任务",()=>Edit(null,DateTime.Today,null),"\uE710"),
            Choice("计划提醒",OpenReminders,"\uE91C"),
            Choice("迷你专注",ShowMiniFocus,"\uE8A7"),
            Choice("显示月历和便签",Reveal,"\uE787",group:true),
            Choice("设置",()=>Open(3),"\uE713"),
            Choice("退出拾光",Quit,"\uE7E8",group:true,warning:true)
        };
    }
    void ShowTrayMenu(){
        if(dialog!=null){dialog.Activate();return;}
        Popup(null,TrayChoices());
    }
}
}
