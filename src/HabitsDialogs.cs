using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    void EditHabit(Habit item=null){
        if(dialog!=null){dialog.Activate();return;}
        bool fresh=item==null;
        var h=item??new Habit();
        var w=Form(fresh?"新建习惯":"编辑习惯",500);
        var name=Input(h.Title,50);name.Tag="例如，每天阅读";name.FontSize=16;
        var since=new DatePicker{SelectedDate=Book.Date(h.Since),DisplayDateStart=new DateTime(1902,1,1),DisplayDateEnd=DateTime.Today};
        var rule=Combo(new[]{"每天","指定星期","每周天数"},h.WeeklyGoal>0?2:h.Weekdays==127?0:1);
        var goal=Combo(Enumerable.Range(1,7).Select(n=>"每周 "+n+" 天").ToArray(),h.WeeklyGoal>0?h.WeeklyGoal-1:2);
        var goalField=Field("每周任选几天",goal);
        int mask=h.Weekdays==127?31:h.Weekdays;
        var weekdays=G(-1,-1,-1,-1,-1,-1,-1);
        var dayField=Field("每周打卡日",weekdays);
        Action paint=()=>{
            dayField.Visibility=rule.SelectedIndex==1?Visibility.Visible:Visibility.Collapsed;
            goalField.Visibility=rule.SelectedIndex==2?Visibility.Visible:Visibility.Collapsed;
            for(int i=0;i<7;i++){
                var b=(Button)weekdays.Children[i];bool chosen=(mask&(1<<i))!=0;
                b.Background=B(chosen?Accent:Soft);b.Content=T("周"+Week[i],13,chosen?"#FFFFFF":Sub,chosen);
                System.Windows.Automation.AutomationProperties.SetName(b,"周"+Week[i]+(chosen?"，已选":"，未选"));
            }
        };
        for(int i=0;i<7;i++){
            int bit=1<<i;
            var b=Btn(null,()=>{mask^=bit;paint();},null,"Transparent",2,8);
            b.Margin=M(2);Add(weekdays,b,i);
        }
        rule.SelectionChanged+=delegate{paint();};paint();
        var error=WrapText("",13,Danger);
        Action save=()=>{
            if(String.IsNullOrWhiteSpace(name.Text)){error.Text="请填写习惯名称。";name.Focus();return;}
            if(!since.SelectedDate.HasValue||since.SelectedDate.Value.Year<1902||since.SelectedDate.Value.Date>DateTime.Today){
                error.Text="开始日期应为今天或此前的日期。";return;
            }
            string start=Book.Key(since.SelectedDate.Value);
            if(h.Days.Any(d=>String.CompareOrdinal(d,start)<0)){error.Text="开始日期不能晚于已有的打卡记录。";return;}
            if(rule.SelectedIndex==1&&mask==0){error.Text="请至少选择一天。";return;}
            h.Title=name.Text.Trim();h.Since=start;
            h.Weekdays=rule.SelectedIndex==1?mask:127;
            h.WeeklyGoal=rule.SelectedIndex==2?goal.SelectedIndex+1:0;
            if(fresh){data.Habits.Insert(0,h);habitWeek=null;habitScroll=null;}
            w.Close();Save();Refresh();
        };
        var actions=RightActions(CancelButton(w,false),Primary("保存习惯",save));
        var body=Stack(Field("习惯名称",name),Two(Field("开始日期",since),Field("打卡频率",rule)),dayField,goalField,Space(12),
            WrapText(fresh?"每天最多打卡一次。选择较早的开始日期，可在历史月历里补打卡。":"修改开始日期或频率后，将按新规则重新计算达标率和连续记录。已有打卡记录会保留。",13,Sub),
            Space(6),error);
        if(!fresh){
            var remove=Btn(T("删除习惯",14,Danger),()=>{
                if(!Notice("删除习惯","确定删除「"+h.Title+"」和全部 "+h.Days.Count+" 次打卡记录？",
                           "删除后无法撤销。普通任务和计时不会受到影响。","确认删除",destructive:true))return;
                data.Habits.Remove(h);w.Close();Save();Refresh();
            },null,"Transparent",0);
            remove.HorizontalAlignment=HorizontalAlignment.Left;
            Add(body,Pair(remove,actions));
        }else Add(body,actions);
        ShowForm(w,body,name,save);
    }

    void HabitHistory(Habit h){
        var w=Form("打卡历史",522);
        var body=Stack();
        var start=Book.Date(h.Since);
        var first=new DateTime(start.Year,start.Month,1);
        var day=habitWeek??DateTime.Today;
        if(day<start)day=start;
        var month=new DateTime(day.Year,day.Month,1);
        Action paint=null;
        paint=()=>{
            var today=DateTime.Today;
            var current=new DateTime(today.Year,today.Month,1);
            var p=new HabitProgress(h,today);
            body.Children.Clear();
            var title=T(h.Title,16,Ink,true);title.ToolTip=h.Title;
            Add(body,Pair(title,T("累计打卡 "+p.Marks.Count+" 次",13,Blue,true)));
            Add(body,Space(4));Add(body,T(HabitRule(h)+"   ·   "+HabitSummary(p),13,Sub));Add(body,Space(11));
            var prev=I("\uE76B",()=>{month=month.AddMonths(-1);paint();},"上个月");prev.IsEnabled=month>first;
            var next=I("\uE76C",()=>{month=month.AddMonths(1);paint();},"下个月");next.IsEnabled=month<current;
            int count=p.Marks.Count(d=>d.Year==month.Year&&d.Month==month.Month);
            var nav=H(prev,T(month.ToString("yyyy年M月"),16,Ink,true),next,Small("本月",()=>{month=current;paint();},month==current));
            Add(body,Pair(nav,T("已打卡 "+count+" 天",13,Sub)));
            var week=G(-1,-1,-1,-1,-1,-1,-1);week.Margin=M(0,7);
            for(int i=0;i<7;i++){
                var label=T("周"+Week[i],13,Sub);label.HorizontalAlignment=HorizontalAlignment.Center;
                Add(week,label,i);
            }
            Add(body,week);
            var begin=Book.Monday(month);
            for(int r=0;r<6;r++){
                var line=G(-1,-1,-1,-1,-1,-1,-1);line.Height=38;
                for(int i=0;i<7;i++){
                    var d=begin.AddDays(r*7+i);
                    if(d.Month==month.Month)Add(line,HabitDay(p,d,true),i);
                }
                Add(body,line);
            }
            Add(body,Space(9));Add(body,Box(WrapText(HabitDetails(p),12,Sub),Soft,8,10));
        };
        paint();refreshHabitHistory=paint;
        var footer=Pair(T("点浅蓝色日期补打卡，点深蓝色日期取消。",12,Sub),Primary("关闭",w.Close));
        try{Present(w,body,footer,HabitGlyph,Blue,Pale);}
        finally{refreshHabitHistory=null;}
    }
}
}
