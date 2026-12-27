using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Shiguang {
partial class App {
    readonly HashSet<string> quickLiteral=new HashSet<string>();
    Entry PlainQuickInput(string text,DateTime day,string cat,bool inbox=false){
        if(String.IsNullOrWhiteSpace(text))return null;
        var key=Book.Key(day);
        return new Entry{Title=text.Trim(),Cat=cat??data.Categories[0].Id,
            Day=key,Original=inbox?null:key,Inbox=inbox};
    }
    void SaveQuickInput(Entry task){
        if(task==null||String.IsNullOrWhiteSpace(task.Title))return;
        BeginChange();
        task.Record(task.Inbox?"快速添加到收件箱":"快速添加");
        data.Items.Add(task);pending.Ids.Add(task.Id);Changed();
    }
    sealed class QuickPreview {
        internal FrameworkElement View;
        internal Func<Entry> Read;
        internal Action Refresh;
    }
    TextBox dayInput;
    FrameworkElement DayQuickInput(DateTime day,string cat,string draft){
        string raw;
        var input=Input(quickDrafts.TryGetValue(draft,out raw)?raw:"",120);
        dayInput=input;
        input.Tag="快速添加任务，按回车保存";
        input.ToolTip="例如 明天下午三点 阅读 30 分钟。点击左侧加号打开完整编辑器。";
        input.Background=B(Rail);input.BorderBrush=B(Rail);
        input.Padding=new Thickness(43,8,46,8);input.Height=42;
        AutomationProperties.SetName(input,"快速添加任务");
        var preview=QuickInputPreview(input,day,cat,draft);
        input.TextChanged+=delegate{
            if(input.Text.Length==0)quickDrafts.Remove(draft);else quickDrafts[draft]=input.Text;
        };
        Action submit=()=>{
            var task=preview.Read();
            if(task==null)return;
            input.Clear();selected=Book.Date(task.Day);focusTask=task.Id;
            SaveQuickInput(task);
            if(main.IsActive&&dayInput!=null&&dayInput!=input)dayInput.Focus();
        };
        input.KeyDown+=(s,e)=>{
            if(e.Key==Key.Escape){input.Clear();e.Handled=true;}
            if(e.Key==Key.Return){e.Handled=true;submit();}
        };
        var plus=I("\uE710",()=>{
            var task=preview.Read();
            Edit(null,task==null?day:Book.Date(task.Day),cat,template:task,rawDraft:input.Text.Trim(),onSaved:input.Clear);
        },"打开完整任务编辑器",Blue);
        var add=I("\uE751",submit,"保存任务  Enter",Blue);
        Action toggle=()=>add.Visibility=String.IsNullOrWhiteSpace(input.Text)?Visibility.Collapsed:Visibility.Visible;
        input.TextChanged+=delegate{toggle();};toggle();
        var row=G();Add(row,input);Add(row,plus);Add(row,add);
        plus.HorizontalAlignment=HorizontalAlignment.Left;add.HorizontalAlignment=HorizontalAlignment.Right;
        plus.Margin=add.Margin=M(6,4);
        var panel=Stack(preview.View,row);panel.Margin=Top(10);return panel;
    }
    // Keep the edit box untouched, including when a draft is restored by a repaint.
    // The exact preview is also the source for the full editor.
    QuickPreview QuickInputPreview(TextBox input,DateTime date,string cat,string draft,CheckBox inbox=null){
        bool literal=draft!=null&&quickLiteral.Contains(draft);
        Entry suggestion=null;
        var caption=T("",12,Blue,true);
        var toggle=Btn(null,null,null,Paper,6,2);
        var panel=Box(Pair(caption,toggle),Pale,7,4);
        panel.Margin=Top(4);
        Action render=()=>{
            bool enabled=suggestion!=null&&(inbox==null||inbox.IsChecked!=true);
            panel.Visibility=enabled?Visibility.Visible:Visibility.Collapsed;
            if(!enabled)return;
            var day=literal?(inbox==null?date:DateTime.Today):Book.Date(suggestion.Day);
            string target=day.ToString(day.Year==DateTime.Today.Year?"M/d":"yyyy/M/d");
            if(!literal){
                target+=suggestion.Start<0?" 全天":" "+HM(suggestion.Start);
                target+=" · "+(suggestion.Estimate==0?"手动":suggestion.Estimate+" 分钟");
            }
            caption.Text=literal?"按原文保存 · "+target:target+" · "+suggestion.Title;
            caption.ToolTip=(literal?input.Text:suggestion.Title)+"\n"+Book.Key(day)+(literal?" 全天":" "+PlanTime(suggestion));
            string action=literal?"恢复识别":"用原文";
            toggle.Content=T(action,12,Blue,true);
            AutomationProperties.SetName(toggle,action);
        };
        Action update=()=>{
            if(input.Text.Length==0){
                literal=false;
                if(draft!=null)quickLiteral.Remove(draft);
            }
            suggestion=QuickInputParser.Parse(input.Text,inbox==null?date:DateTime.Today,DateTime.Today);
            if(suggestion!=null)suggestion.Cat=cat??data.Categories[0].Id;
            render();
        };
        toggle.Click+=delegate{
            literal=!literal;
            if(draft!=null){
                if(literal)quickLiteral.Add(draft);else quickLiteral.Remove(draft);
            }
            render();input.Focus();
        };
        input.TextChanged+=delegate{update();};
        if(inbox!=null){
            inbox.Checked+=delegate{render();};
            inbox.Unchecked+=delegate{render();};
        }
        update();
        return new QuickPreview{View=panel,Refresh=update,Read=()=>{
            if(inbox!=null&&inbox.IsChecked==true)return PlainQuickInput(input.Text,DateTime.Today,cat,true);
            if(!literal&&suggestion!=null)return suggestion;
            return PlainQuickInput(input.Text,inbox==null?date:DateTime.Today,cat);
        }};
    }
}
}
