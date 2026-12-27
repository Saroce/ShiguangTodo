using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;

namespace Shiguang {
partial class App {
    const int QuickHotkeyId=0x5347, WmHotkey=0x0312;
    const uint ModAlt=1, ModControl=2, ModNoRepeat=0x4000;
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool UnregisterHotKey(IntPtr window,int id);

    // Keep the displayed state in sync with the actual Windows registration.
    sealed class QuickHotkey {
        readonly Func<bool,int> apply;
        public bool Registered {get;private set;}
        public string Error {get;private set;}
        public QuickHotkey(Func<bool,int> apply){this.apply=apply;}
        public bool Set(bool enabled){
            int code=enabled==Registered?0:apply(enabled);
            if(code==0){Registered=enabled;Error=null;}
            else if(enabled&&code==1409)
                Error="Ctrl + Alt + N 已被其他程序占用。请先解除冲突，再重新开启。";
            else Error="无法"+(enabled?"开启":"关闭")+"全局快捷键（Windows 错误 "+code+"），请稍后重试。";
            return Registered;
        }
    }
    QuickHotkey quickHotkey;
    bool quickAddQueued;
    void InitHotkey(HwndSource source){
        if(testing)return;
        // The plan window retains its handle even while hidden in the tray.
        var window=source.Handle;
        quickHotkey=new QuickHotkey(on=>{
            bool ok=on?RegisterHotKey(window,QuickHotkeyId,ModControl|ModAlt|ModNoRepeat,'N'):
                UnregisterHotKey(window,QuickHotkeyId);
            if(ok)return 0;
            int code=Marshal.GetLastWin32Error();
            return code==0?-1:code;
        });
        source.AddHook(QuickAddHook);
        main.Closing+=(s,e)=>{if(!e.Cancel)quickHotkey.Set(false);};
        SyncHotkey();
    }
    void SyncHotkey(){
        if(!testing&&quickHotkey!=null)data.GlobalQuickAdd=quickHotkey.Set(data.GlobalQuickAdd);
    }
    IntPtr QuickAddHook(IntPtr window,int message,IntPtr id,IntPtr keys,ref bool handled){
        if(message!=WmHotkey||id!=new IntPtr(QuickHotkeyId)||!quickHotkey.Registered)return IntPtr.Zero;
        handled=true;
        if(!quickAddQueued&&!exiting){
            quickAddQueued=true;
            Dispatcher.BeginInvoke(new Action(()=>{
                quickAddQueued=false;
                if(!exiting&&quickHotkey.Registered)ShowQuickAdd();
            }));
        }
        return IntPtr.Zero;
    }
    FrameworkElement HotkeySetting(){
        var toggle=SettingSwitch("\uE765","全局快速添加   Ctrl + Alt + N",data.GlobalQuickAdd,()=>{
            if(testing||quickHotkey==null)return;
            data.GlobalQuickAdd=!data.GlobalQuickAdd;
            SyncHotkey();Changed();
        });
        toggle.ToolTip="拾光运行时，在其他应用中也可以快速记录任务或放入收件箱";
        if(quickHotkey==null||quickHotkey.Error==null)return toggle;
        return Stack(toggle,Space(6),WrapText(quickHotkey.Error,13,Danger));
    }
    Action refreshCapture;
    void ShowQuickAdd(){
        if(dialog!=null){dialog.Activate();return;}
        if(ComponentDispatcher.IsThreadModal||showingSaveError)return;
        if(activeMenu!=null)activeMenu.IsOpen=false;
        var w=Form("快速添加",510);
        var title=Input("",120);title.Tag="想完成什么？";title.FontSize=17;title.Height=46;
        AutomationProperties.SetName(title,"任务标题");
        var category=Combo(data.Categories.Select(c=>c.Name).ToArray());
        AutomationProperties.SetName(category,"任务分类");
        var inbox=new CheckBox{Content="放入收件箱",Style=(Style)FindResource("TaskCheck"),
            ToolTip="只记标题，稍后再排期"};
        var preview=QuickInputPreview(title,DateTime.Today,null,null,inbox);
        Entry task=null;
        var submit=Primary("添加",()=>{
            if(String.IsNullOrWhiteSpace(title.Text)||category.SelectedIndex<0)return;
            task=preview.Read();task.Cat=data.Categories[category.SelectedIndex].Id;w.Close();
        });
        submit.IsEnabled=false;
        // Let WPF handle IME composition and open dropdowns before Enter submits.
        submit.IsDefault=true;
        title.TextChanged+=delegate{submit.IsEnabled=!String.IsNullOrWhiteSpace(title.Text);};
        w.ContentRendered+=delegate{title.Focus();};
        // Keep text in the selection box even before the drop-down is first opened.
        var choice=G(0,-1);
        Add(choice,T("分类  ",13,Sub));Add(choice,category,1);
        var actions=Pair(choice,RightActions(CancelButton(w,false),submit));
        category.Margin=new Thickness(0,0,18,0);
        var hint=T("",12,Sub);
        Action explain=()=>hint.Text=inbox.IsChecked==true?"按原文保存，暂不排期":"默认今天，例如 明天下午三点 阅读 30 分钟";
        inbox.Checked+=delegate{explain();};inbox.Unchecked+=delegate{explain();};explain();
        refreshCapture=preview.Refresh;
        try{
            Present(w,Stack(Space(6),title,preview.View,Space(8),Pair(hint,inbox),Space(7),T("Enter 添加   ·   Esc 取消",12,Sub)),
                actions,"\uE710",Blue,Pale);
        }finally{refreshCapture=null;}
        if(task!=null)SaveQuickInput(task);
    }
}
}
