using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    // Use the space allocated by the grid, including any scrollbar or filter notice.
    // Only replace the content when crossing a layout threshold, never on a clock tick.
    sealed class CalendarLayout:Decorator {
        readonly Func<Size,int> choose;
        readonly Func<int,UIElement> build;
        int current;
        public CalendarLayout(Func<Size,int> choose,Func<int,UIElement> build){
            this.choose=choose;this.build=build;
        }
        protected override Size MeasureOverride(Size available){
            int mode=choose(available);
            if(Child==null||current!=mode){
                current=mode;
                Child=build(mode);
            }
            return base.MeasureOverride(available);
        }
    }

    FrameworkElement MonthCell(DateTime day,ChineseDates.DateLabel info,List<Entry> tasks,bool today,bool active,bool outside){
        var number=T(day.Day.ToString(),15,today?"#FFFFFF":active?Blue:Ink,true);
        number.HorizontalAlignment=HorizontalAlignment.Center;
        var badge=Box(number,today?Accent:"Transparent",12);
        badge.Width=badge.Height=24;badge.HorizontalAlignment=HorizontalAlignment.Left;
        bool special=!String.IsNullOrEmpty(info.Special);
        var lunar=T(info.Caption,11,special?Blue:Sub,special);
        lunar.Margin=new Thickness(0,0,4,0);
        var heading=G(24,-1,0);
        Add(heading,badge);Add(heading,lunar,2);
        var body=Rows(24,-1);
        Add(body,heading);
        if(tasks.Count>0){
            // A complete task row takes 20 DIP, including its gap. Reserve space for
            // an exact count when there are more entries than the cell can show.
            const int line=20,summary=16,limit=3;
            var more=T("+"+tasks.Count,11,Blue,true);
            more.HorizontalAlignment=HorizontalAlignment.Center;more.Visibility=Visibility.Hidden;
            Add(heading,more,1);
            var preview=new CalendarLayout(size=>{
                if(size.Height<summary)return -1;
                if(tasks.Count<=limit&&size.Height>=tasks.Count*line)return tasks.Count;
                return (int)Math.Min(limit,Math.Floor((size.Height-summary)/line));
            },count=>{
                more.Visibility=count<0?Visibility.Visible:Visibility.Hidden;
                var list=Stack();
                if(count<0)return list;
                foreach(var task in tasks.Take(count)){
                    string color=data.Cat(task.Cat).Color;
                    string title=(task.Status==2?"✓ ":task.Running!=0?"▶ ":"")+FocusTitle(task);
                    var tag=Box(T(title,title.Length>6?11:12,Ink),Tint(color,"2C"),4);
                    tag.Height=line-2;tag.Margin=Top(2);tag.Padding=M(2);
                    tag.BorderBrush=B(color);tag.BorderThickness=new Thickness(3,0,0,0);
                    Add(list,tag);
                }
                if(count<tasks.Count){
                    var rest=G(-1,0);
                    rest.Height=summary;rest.Margin=M(3);
                    Add(rest,T((count==0?"共 ":"另有 ")+(tasks.Count-count)+" 项",11,Blue,true));
                    var dots=H();
                    foreach(var id in tasks.Skip(count).Select(t=>t.Cat).Distinct().Take(3))
                        Add(dots,H(Dot(data.Cat(id).Color,5),Space(3)));
                    Add(rest,dots,1);Add(list,rest);
                }
                return list;
            });
            Add(body,preview,0,1);
        }
        if(outside&&!today)body.Opacity=.55;
        var cell=Box(body,active?Pale:outside?Soft:Paper,active?7:0,0,active?Blue:Line);
        cell.Padding=M(4,2);
        if(!active)cell.BorderThickness=new Thickness(day.DayOfWeek==DayOfWeek.Monday?1:0,0,1,1);
        return cell;
    }
}
}
