using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    void HotkeyChecks(){
        var book=Book.New();
        Assert(!book.GlobalQuickAdd&&quickHotkey==null,"global quick add is opt-in and tests never register a system shortcut");
        book.GlobalQuickAdd=true;
        Assert(book.SettingsSnapshot().GlobalQuickAdd,"global shortcut preference survives settings snapshot");
        int calls=0,error=1409;
        var binding=new QuickHotkey(enable=>{calls++;return error;});
        Assert(!binding.Set(false)&&calls==0&&!binding.Set(true)&&binding.Error.Contains("占用"),
            "a conflicting shortcut remains off and explains why");
        error=0;
        Assert(binding.Set(true)&&binding.Error==null&&binding.Set(true)&&calls==2,
            "retry succeeds and restore does not register a shortcut twice");
        error=5;
        Assert(binding.Set(false)&&binding.Error!=null,"failed release keeps actual hotkey state visible");
        error=0;
        Assert(!binding.Set(false)&&binding.Error==null&&!binding.Set(false)&&calls==4,
            "disabling or exiting releases an active shortcut exactly once");
    }
    // Invoked only by the smoke suite. Exercise the dialog without registering
    // a real hotkey or synthesizing keyboard input.
    void HotkeyDialogChecks(){
        int count=data.Items.Count,windows=Windows.Count;
        var previous=selected;
        selected=DateTime.Today.AddDays(4);
        WithDialog(w=>{
            w.UpdateLayout();
            var input=ChildrenOf<TextBox>(w).Single();
            var add=ChildrenOf<Button>(w).Single(b=>b.IsDefault);
            input.Text="   ";
            Assert(!add.IsEnabled&&quickHotkey==null,"global quick add rejects empty text without native registration");
            input.Text="  整理资料  ";
            var choice=ChildrenOf<ComboBox>(w).Single();
            choice.SelectedIndex=1;
            w.UpdateLayout();
            Assert(ChildrenOf<TextBlock>(choice).Any(t=>t.Text==data.Categories[1].Name&&t.ActualWidth>0),
                "quick add displays the selected category before opening the picker");
            ShowQuickAdd();
            Assert(dialog==w&&Windows.Count==windows+1&&input.Text=="  整理资料  "&&add.IsEnabled,
                "repeated shortcut retains the existing draft");
            EditorPreview(w,"global-quick-add");
            add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
        ShowQuickAdd();
        var saved=db.Load().Items.Last();
        Assert(data.Items.Count==count+1&&saved.Title=="整理资料"&&saved.Cat==data.Categories[1].Id&&
            saved.Day==Book.Key(DateTime.Today)&&saved.Day!=Book.Key(selected),
            "global quick add uses today and the selected category, preserving the current view");
        UndoChange();
        WithDialog(w=>{ChildrenOf<TextBox>(w).Single().Text="取消这条";w.Close();});
        ShowQuickAdd();
        Assert(db.Load().Items.Count==count&&Windows.Count==windows,"undo and cancel leave no extra task or window");
        const string sample="明天下午三点 阅读资料 45 分钟";
        WithDialog(w=>{
            w.UpdateLayout();
            ChildrenOf<TextBox>(w).Single().Text=sample;
            EditorPreview(w,"global-quick-schedule");
            ChildrenOf<Button>(w).Single(b=>b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
        ShowQuickAdd();
        saved=db.Load().Items.Last();
        Assert(!saved.Inbox&&saved.Title=="阅读资料"&&saved.Day==Book.Key(DateTime.Today.AddDays(1))&&
            saved.Start==900&&saved.Estimate==45&&selected==DateTime.Today.AddDays(4),
            "global quick add saves the recognized plan without moving the current view");
        UndoChange();
        WithDialog(w=>{
            w.UpdateLayout();
            ChildrenOf<TextBox>(w).Single().Text=sample;
            ChildrenOf<CheckBox>(w).Single().IsChecked=true;
            EditorPreview(w,"global-quick-inbox");
            ChildrenOf<Button>(w).Single(b=>b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
        ShowQuickAdd();
        saved=db.Load().Items.Last();
        Assert(saved.Inbox&&saved.Title==sample&&saved.Start==-1&&saved.Original==null&&saved.Remind==-1,
            "explicit inbox choice keeps the whole text and suppresses scheduling");
        UndoChange();
        selected=previous;Refresh();
    }
}
}
