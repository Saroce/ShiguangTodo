using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    void EstimateChecks(){
        var original=data;
        try{
            data=Book.New();
            var cat=data.Categories[0].Id;
            var other=data.Categories[1].Id;
            var key=Book.Key(DateTime.Today);
            Func<string,int,int,Entry> add=(name,seconds,status)=>{
                var e=new Entry{Title=name,Status=status,Day=key,Cat=cat,Estimate=0};
                e.Seconds[key]=seconds;data.Items.Add(e);return e;
            };
            var draft=add("读书",0,0);
            var first=add("  读书 ",10*60,2);
            first.Seconds[Book.Key(DateTime.Today.AddDays(-1))]=20*60;
            add("读书",31*60,2).Inbox=true;
            add("散步",59*60,2);
            add("读书",50*60,3);add("读书",60*60,1);add("读书",0,2);
            add("读书",4,2).Cat=other;
            var history=new EstimateHistory(data.Items,cat,draft.Id);
            var exact=history.Match("读书");
            Assert(exact.Count==2&&exact.AverageMinutes==30.5&&exact.Suggested==31,
                "estimates use complete elapsed time once per matching task, including unscheduled completions");
            var fallback=history.Match("新任务");
            Assert(fallback.Count==3&&fallback.AverageMinutes==40&&fallback.Suggested==40,
                "category estimates ignore canceled, in-progress, untimed and unrelated tasks");
            Assert(new EstimateHistory(data.Items,cat,first.Id).Match(" 读书 ").Count==1,
                "reopening a completed task excludes its own time from the suggestion");
            Assert(new EstimateHistory(data.Items,other,null).Match("读书").Suggested==1,
                "short estimates never select the zero-minute manual timer");
            add("Review",90000,2);
            var longTask=new EstimateHistory(data.Items,cat,null).Match("review");
            Assert(longTask.AverageMinutes==1500&&longTask.Suggested==1440,
                "case-insensitive title match preserves the actual mean while limiting the suggested minutes");

            var title=Input("读书");
            var minutes=Input("17");
            var cats=Combo(data.Categories.Select(c=>c.Name).ToArray());
            var state=Combo(States);
            data.Dark=true;ApplyTheme();
            var panel=EstimateHint(draft,title,cats,state,minutes);
            Shot(panel,"estimate-hint-dark",355,47);
            var button=ChildrenOf<Button>(panel).Single();
            Assert(ChildrenOf<TextBlock>(panel).Any(t=>t.Text.Contains("同分类同名 2 项"))&&
                ((TextBlock)button.Content).Text=="采用 31 分钟"&&minutes.Text=="17",
                "compact estimate row shows its scope and sample size without overwriting a manual estimate");
            title.Text="新任务";Assert(((TextBlock)button.Content).Text=="采用 405 分钟",
                "changing the title immediately reverts to the category average");
            cats.SelectedIndex=1;
            Assert(((TextBlock)button.Content).Text=="采用 1 分钟"&&minutes.Text=="17",
                "switching category refreshes the suggestion without applying it");
            cats.SelectedIndex=2;
            Assert(panel.Visibility==Visibility.Collapsed,"empty categories offer no estimate");
            cats.SelectedIndex=0;title.Text="读书";state.SelectedIndex=2;
            Assert(panel.Visibility==Visibility.Collapsed,"completed drafts hide the estimate control");
            state.SelectedIndex=0;button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(panel.Visibility==Visibility.Visible&&minutes.Text=="31"&&!button.IsEnabled&&draft.Estimate==0,
                "adoption only fills the editor field and cannot mutate the stored entry");
            minutes.Text="19";title.Text="其他";
            Assert(button.IsEnabled&&minutes.Text=="19","manual edits after adoption survive later title changes");
            draft.Running=DateTime.UtcNow.Ticks;draft.Status=1;
            Assert(EstimateHint(draft,title,cats,state,minutes)==null,"a live timer is protected from estimate suggestions");
        }finally{data=original;ApplyTheme();}
    }

    void EstimateDialogChecks(){
        var day=DateTime.Today;var cat=data.Categories[0].Id;
        var source=new Entry{Title="历史估时测试",Day=Book.Key(day),Cat=cat,Status=2};
        source.Seconds[source.Day]=43*60;
        var target=source.PlanFor(day);
        var oldDay=selected;var oldInbox=inboxScheduled;var oldFilter=filter;
        try{
            data.Items.Add(source);data.Items.Add(target);Changed();
            Action<Window> adopt=w=>{
                w.UpdateLayout();
                ChildrenOf<Button>(w).Single(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text=="采用 43 分钟")
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            };
            WithDialog(w=>{EditorPreview(w,"estimate-editor");adopt(w);});
            Edit(target,day,cat);
            Assert(target.Estimate==30&&db.Load().Items.Single(t=>t.Id==target.Id).Estimate==30,
                "closing the editor after adopting a suggested duration discards the draft");
            WithDialog(w=>{
                adopt(w);
                ChildrenOf<Button>(w).First(b=>b.Content is TextBlock&&((TextBlock)b.Content).Text=="保存任务")
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            });
            Edit(target,day,cat);
            Assert(db.Load().Items.Single(t=>t.Id==target.Id).Estimate==43&&source.Estimate==30,
                "saving the adopted estimate changes only the intended plan");
            UndoChange();
            Assert(db.Load().Items.Single(t=>t.Id==target.Id).Estimate==30,
                "a saved historical estimate can be undone through the regular editor history");
        }finally{
            data.Items.RemoveAll(e=>e.Id==source.Id||e.Id==target.Id);
            selected=oldDay;inboxScheduled=oldInbox;filter=oldFilter;
            ClearUndo();Changed();
        }
    }
}
}
