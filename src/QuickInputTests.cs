using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    void DayInputSmoke(){
        var oldDay=selected;var oldCategory=filter;int oldView=view;
        var originalCount=data.Items.Count;
        string sample="明天下午三点 阅读资料 45 分钟";
        Action<string> click=tip=>{
            main.UpdateLayout();
            ChildrenOf<Button>(main).Single(b=>Equals(b.ToolTip,tip)&&b.IsVisible)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        try{
            main.WindowState=WindowState.Normal;main.Width=900;main.Height=600;
            selected=DateTime.Today;filter=data.Categories[1].Id;view=0;Open(1);
            dayInput.Text=sample;Refresh();main.UpdateLayout();
            Assert(dayInput.Text==sample&&dayInput.ActualWidth>300,"day draft survives a repaint at minimum width");
            click("后一天");
            Assert(selected==DateTime.Today.AddDays(1)&&dayInput.Text=="","plan day navigation opens a separate draft");
            click("前一天");
            WithDialog(w=>Assert(ChildrenOf<TextBox>(w).First().Text=="阅读资料",
                "day editor opens with the recognized title"));
            click("打开完整任务编辑器");
            Assert(dayInput.Text==sample&&data.Items.Count==originalCount,"cancel keeps the day draft");
            WithDialog(w=>ChildrenOf<Button>(w).Single(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text=="保存任务")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
            click("打开完整任务编辑器");
            var entry=db.Load().Items.Last();
            Assert(data.Items.Count==originalCount+1&&entry.Cat==filter&&entry.Title=="阅读资料"&&entry.Start==900&&
                entry.Estimate==45&&entry.Day==Book.Key(selected),"saving a day draft preserves the schedule and category");
            click("前一天");
            Assert(dayInput.Text=="","saving in the editor clears the original day's draft");
            UndoChange();Open(0);dayInput.Text="整理资料 20 分钟";click("保存任务  Enter");
            main.UpdateLayout();entry=db.Load().Items.Last();
            Assert(entry.Cat==filter&&entry.Title=="整理资料"&&entry.Estimate==20&&dayInput.Text==""&&focusTask==null,
                "today quick add focuses the saved task and clears the input");
            UndoChange();
            Assert(data.Items.Count==originalCount,"both day input paths allow ordinary undo");
            Open(3);main.UpdateLayout();
            ChildrenOf<Button>(main).Single(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text=="数据与备份")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            main.UpdateLayout();var offset=settingsScroll.VerticalOffset;
            Refresh();main.UpdateLayout();
            Assert(offset>0&&Math.Abs(settingsScroll.VerticalOffset-offset)<2,"settings shortcut scrolls to backups and survives a refresh");
        }finally{selected=oldDay;filter=oldCategory;view=oldView;Refresh();}
    }
    void QuickInputChecks(){
        var today=new DateTime(2026,12,26);
        var picked=today.AddDays(-9);
        Func<string,Entry> parse=text=>QuickInputParser.Parse(text,picked,today);
        var item=parse("明天下午三点 阅读 30 分钟");
        Assert(item!=null&&item.Title=="阅读"&&item.Day=="2026-12-27"&&item.Original==item.Day&&
            item.Start==900&&item.Estimate==30,"quick input combines relative date, Chinese time and duration");
        item=parse("下周一 09:30 准备周会 1 小时 15 分钟");
        Assert(item!=null&&item.Day=="2026-12-28"&&item.Start==570&&item.Estimate==75&&item.Title=="准备周会",
            "weekday scheduling handles a separate clock and mixed hour/minute duration");
        Assert(parse("今天中午十二点 午餐").Start==720&&parse("后天晚上八点半 观影 1.5小时").Estimate==90&&
            parse("后天晚上八点半 观影 1.5小时").Start==1230&&parse("下周日 预约").Day=="2027-01-03",
            "period markers, half hours and Sunday rollover work together");
        Assert(parse("1月5日 阅读").Day=="2027-01-05"&&parse("十二月三十一号 结算").Day=="2026-12-31"&&
            parse("2028-02-29 00:01 提交").Start==1&&parse("2026/3/5 备忘").Day=="2026-03-05",
            "explicit dates keep their year and missing years use the next calendar occurrence");
        Assert(parse("09：05 核对表格 半小时").Day==Book.Key(picked)&&parse("09：05 核对表格 半小时").Start==545&&
            parse("写作 两个小时").Estimate==120&&parse("休息 0分钟").Estimate==0&&parse("阅读 45分钟").Start==-1,
            "clock-only and duration-only inputs preserve the selected day and allow manual timing");
        foreach(string raw in new[]{"明天会更好","3.5 版本","整理 2026 年报告","三点一线","明天","今天 11:30",
            "12月32日 开会 10分钟","2027-02-29 研究","明天 25:99 测试 5分钟","明天 10:30 11:30 例会",
            "明天 后天 准备","明天上午 讨论","09:30-10:30 交流","08:00 看书 1441分钟","练习 30分钟 20分钟",
            "下午三点 阅读 25小时","报告 2026年12月26日","明天 09:30 30分钟","明天 阅读 -15分钟",
            "后天 打扫 1.25小时","10:00 会议 99999分钟"}){
            if(parse(raw)!=null)throw new Exception("Unsafe quick input match: "+raw);
        }
        Assert(true,"invalid, ambiguous and title-only text is left intact");

        const string key="quick-input-check";
        string cat=data.Categories[1].Id;
        var input=Input("",120);var preview=QuickInputPreview(input,picked,cat,key);
        Assert(preview.Read()==null&&preview.View.Visibility==Visibility.Collapsed,
            "empty quick input has no preview or task");
        string original="明天下午三点 阅读笔记 45 分钟";
        input.Text=original;
        Shot(preview.View,"quick-input-preview",300,34);
        var task=preview.Read();
        Assert(task.Title=="阅读笔记"&&task.Cat==cat&&task.Day==Book.Key(DateTime.Today.AddDays(1))&&
            task.Estimate==45&&task.Start==900&&input.Text==original&&preview.View.Visibility==Visibility.Visible,
            "preview preserves the raw draft and full editor receives the same plan");
        var toggle=ChildrenOf<Button>(preview.View).Single();
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var rawTask=preview.Read();
        Assert(rawTask.Title==original&&rawTask.Day==Book.Key(picked)&&rawTask.Start==-1&&rawTask.Estimate==30,
            "choosing literal input removes every inferred field");
        var next=Input(original,120);var restored=QuickInputPreview(next,picked,cat,key);
        Shot(restored.View,"quick-input-literal",300,34);
        Assert(restored.Read().Title==original,"literal choice survives a widget repaint");
        ChildrenOf<Button>(restored.View).Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(restored.Read().Title==task.Title,"recognition can be restored without retyping");
        next.Clear();next.Text="10:75 无效时刻";
        Assert(restored.View.Visibility==Visibility.Collapsed&&restored.Read().Title==next.Text&&!quickLiteral.Contains(key),
            "clearing the input resets the draft mode and malformed time is saved verbatim");
    }
}
}
