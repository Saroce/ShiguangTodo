using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    // Index the selected category once. Typing in the title only needs a lookup.
    sealed class EstimateHistory {
        internal sealed class Sample {
            internal int Count;
            double seconds;
            internal void Include(long actual){Count++;seconds+=actual;}
            internal double AverageMinutes {get{return Count==0?0:seconds/Count/60;}}
            internal int Suggested {
                get{return Count==0?0:(int)Math.Max(1,Math.Min(1440,Math.Round(AverageMinutes,MidpointRounding.AwayFromZero)));}
            }
        }
        internal readonly Sample Category=new Sample();
        readonly Dictionary<string,Sample> titles=new Dictionary<string,Sample>(StringComparer.OrdinalIgnoreCase);
        internal EstimateHistory(IEnumerable<Entry> items,string category,string excludedId){
            foreach(var item in items){
                if(item.Cat!=category||item.Status!=2||item.Id==excludedId||item.Running!=0)continue;
                // Count an entire task once, even if its time spans several dates.
                long actual=item.Logged;
                if(actual<=0)continue;
                Category.Include(actual);
                var key=item.Title.Trim();
                if(key.Length==0)continue;
                Sample group;
                if(!titles.TryGetValue(key,out group))titles[key]=group=new Sample();
                group.Include(actual);
            }
        }
        internal Sample Match(string title){
            Sample match;
            return titles.TryGetValue(title.Trim(),out match)?match:Category;
        }
    }

    FrameworkElement EstimateHint(Entry entry,TextBox title,ComboBox cats,ComboBox status,TextBox minutes){
        if(entry.Running!=0)return null;
        var caption=T("",12,Sub);
        caption.Margin=new Thickness(0,0,5,0);
        var label=T("",12,Blue,true);
        var apply=Btn(label,null,"仅填写预计用时，保存任务后生效","Transparent",5,4);
        var panel=Pair(caption,apply);panel.Margin=Top(6);
        EstimateHistory history=null;
        int suggested=0;
        Action updateButton=()=>{
            int value;
            bool same=int.TryParse(minutes.Text,out value)&&value==suggested;
            apply.IsEnabled=!same;
            label.Text=(same?"已填 ":"采用 ")+suggested+" 分钟";
            AutomationProperties.SetName(apply,label.Text);
        };
        Action refresh=()=>{
            var sample=history==null?null:history.Match(title.Text);
            if(sample==null||sample.Count==0||status.SelectedIndex>=2){
                suggested=0;panel.Visibility=Visibility.Collapsed;return;
            }
            panel.Visibility=Visibility.Visible;
            suggested=sample.Suggested;
            string scope=sample==history.Category?"同分类":"同分类同名";
            string average=sample.AverageMinutes<1?Math.Round(sample.AverageMinutes*60)+" 秒":sample.AverageMinutes.ToString("0.#")+" 分钟";
            caption.Text=scope+" "+sample.Count+" 项任务平均用时 "+average;
            caption.ToolTip=caption.Text+"\n按已完成任务的实际用时估算，每项只计一次。建议取整到分钟，范围 1 至 1440 分钟。";
            updateButton();
        };
        Action load=()=>{
            int i=cats.SelectedIndex;
            history=i<0?null:new EstimateHistory(data.Items,data.Categories[i].Id,entry.Id);
            refresh();
        };
        cats.SelectionChanged+=delegate{load();};
        title.TextChanged+=delegate{refresh();};
        status.SelectionChanged+=delegate{refresh();};
        minutes.TextChanged+=delegate{if(suggested>0)updateButton();};
        apply.Click+=delegate{if(suggested>0)minutes.Text=suggested.ToString();};
        load();
        return panel;
    }
}
}
