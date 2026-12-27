using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    void SmartChecks(){
        var oldBook=data;var oldDb=db;var oldPage=page;var oldView=view;
        var saved=CurrentSearch();int index=searchPage;var offset=searchOffset;
        try{
            db=new Database(Path.Combine(root,"lists-"+Guid.NewGuid().ToString("N")));
            data=Book.New();page=1;view=3;ResetSearchFilters();
            List<string> tags;string message;
            Assert(TagRules.TryParse(" #整理，Notes ；＃阅读 #notes,整理 ",out tags,out message)&&
                tags.SequenceEqual(new[]{"整理","Notes","阅读"})&&TagRules.Valid(tags),
                "tags support space, hash and comma separators and ignore case duplicates");
            List<string> invalid;
            Assert(!TagRules.TryParse(new string('a',25),out invalid,out message)&&
                !TagRules.TryParse(String.Join(" ",Enumerable.Range(1,21)),out invalid,out message)&&
                !TagRules.Valid(null)&&!TagRules.Valid(new List<string>{"a","A"})&&!TagRules.Valid(new List<string>{"bad tag"}),
                "invalid or duplicate tags are rejected before use");
            var day=new DateTime(2026,12,31,23,59,0);
            string key=Book.Key(day),tomorrow=Book.Key(day.AddDays(1)),past=Book.Key(day.AddDays(-1));
            var a=data.Categories[0].Id;var b=data.Categories[1].Id;
            var one=new Entry{Title="资料归档",Cat=a,Tags=tags,Day=key,DueDay=key};
            var two=new Entry{Title="记录",Note="项目资料",Cat=b,Day=tomorrow,DueDay=Book.Key(day.AddDays(2)),Tags=new List<string>(tags)};
            var three=new Entry{Title="收件箱资料",Day=past,Inbox=true,Cat=a,DueDay=past,Tags=new List<string>{"阅读"}};
            var four=new Entry{Title="已完成资料",Day=past,Status=2,Cat=a,DueDay=past};
            var five=new Entry{Title="已排期待办",Day=past,Cat=b};
            data.Items.AddRange(new[]{one,two,three,four,five});
            var spec=new SmartList{Name="待读资料",Plan=3,State=1,Category=a,Due=2,Tags=new List<string>{"notes","阅读"},Query="资料"};
            data.SmartLists.Add(spec);UseSearch(spec);
            int hidden;
            Assert(SearchResults(day,out hidden).Single()==one&&hidden==1,
                "smart list intersects category, title or notes, status, plan date, deadline and all tags");
            filter=null;
            Assert(SearchResults(day).SequenceEqual(new[]{two,one})&&SearchResults(day.AddDays(1)).Single()==two,
                "relative smart lists evaluate at viewing time even across New Year");
            advanced.AnyTag=true;advanced.Due=0;advanced.Plan=0;
            Assert(SearchResults(day).SequenceEqual(new[]{three,two,one})&&spec.Due==2&&!spec.AnyTag&&spec.Plan==3,
                "any-tag search includes inbox and editing an active filter leaves its saved copy intact");
            UseSearch(new SmartList{Plan=SmartList.Custom,From=past,Until=key});
            Assert(SearchResults(day).SequenceEqual(new[]{one,four,five}),
                "custom date range includes both endpoints and never uses inbox placeholder dates");
            UseSearch(new SmartList{Plan=SmartList.InboxOnly});
            Assert(SearchResults(day).Single()==three,"inbox is a separate scope");
            UseSearch(new SmartList{Due=3});
            Assert(SearchResults(day).Single()==three,"expired deadlines include unscheduled tasks and exclude completed tasks");
            UseSearch(new SmartList{State=5});
            Assert(SearchResults(day).Single()==five,"plan overdue remains separate from expired deadline");
            var sunday=day.AddDays(3);
            Assert(new SmartList{Plan=4}.Match(sunday)(two)&&!new SmartList{Plan=4}.Match(sunday.AddDays(1))(two)&&
                new SmartList{Plan=5}.Match(day.AddDays(-7))(two)&&!new SmartList{Plan=6}.Match(day)(two)&&
                new SmartList{Plan=2}.Match(day)(two)&&new SmartList{Plan=1}.Match(day)(one),
                "relative week, month and day filters cross year boundaries and use Monday as week start");
            Assert(data.Items.Where(new SmartList{Due=1}.Match(day)).Single()==one&&
                data.Items.Where(new SmartList{Due=5}.Match(day)).Single()==five&&
                data.Items.Count(new SmartList{Due=4}.Match(day))==4&&data.Items.Count(new SmartList{Plan=9}.Match(day))==4,
                "deadline presence can include completed tasks while due today matches only open ones");
            data.SmartLists.Add(new SmartList{Name="日期区间",Plan=SmartList.Custom,From=past,Until=tomorrow});
            db.Save(data);var roundtrip=db.Load();
            Assert(roundtrip.SmartLists[0].SameFilters(spec)&&roundtrip.SmartLists[1].Until==tomorrow&&
                roundtrip.SmartLists[1].From==past&&SmartList.ValidLists(roundtrip),
                "smart criteria and date range survive persistence");
            var broken=roundtrip.SmartLists.Last();
            broken.Until="2026-02-29";bool badDate=!SmartList.ValidLists(roundtrip);
            broken.Until=tomorrow;broken.Category="missing";bool badCategory=!SmartList.ValidLists(roundtrip);
            broken.Category=null;broken.Due=50;
            Assert(badDate&&badCategory&&!SmartList.ValidLists(roundtrip),"invalid dates, categories and operators are rejected");
            data.Templates.Add(one.PlanFor(day));
            UseSearch(spec);Archive(new[]{two},day);Changed();UpdateTag("notes","汇总");
            var after=db.Load();
            Assert(after.Items[0].Tags.Contains("汇总")&&after.Trash.Single().Tags.Contains("汇总")&&
                after.Templates.Single().Tags.Contains("汇总")&&after.SmartLists[0].Tags.Contains("汇总")&&
                advanced.Tags.Contains("汇总"),"global tag edits update tasks, trash, templates, saved lists and active search");
            UndoChange();
            Assert(data.Items[1].Tags.Contains("汇总")&&data.Trash.Count==0,"undo of deletion cannot resurrect renamed tags");
            UpdateTag("阅读",null);
            Assert(!TagNames().Contains("阅读")&&data.Items.Count==5&&data.SmartLists[0].Tags.Single()=="汇总",
                "global tag removal preserves tasks and independent conditions");

            data.Dark=true;ApplyTheme();UseSearch(new SmartList{Plan=SmartList.InboxOnly,Category=a,Tags=new List<string>{"汇总"}});
            PaintMain();var visual=(FrameworkElement)main.Content;main.Content=null;
            Shot(visual,"smart-filter",900,600);
            var clear=ChildrenOf<Button>(visual).Single(x=>x.Content is TextBlock&&((TextBlock)x.Content).Text=="清空");
            clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(filter==null&&CurrentSearch().SameFilters(new SmartList())&&SearchResults(day).Count()==5,
                "clear resets all criteria including the shared category without deleting saved lists");
            data.Dark=false;ApplyTheme();PaintMain();visual=(FrameworkElement)main.Content;main.Content=null;
            Shot(visual,"smart-inbox",900,600);
            Assert(ChildrenOf<TextBlock>(visual).Any(t=>t.Text=="收件箱  ·  未排期"),
                "mixed search results group unscheduled tasks separately");
        }finally{
            if(db!=oldDb)db.Dispose();db=oldDb;data=oldBook;page=oldPage;view=oldView;
            UseSearch(saved);searchPage=index;searchOffset=offset;ClearUndo();ApplyTheme();
        }
    }
    void SmartDialogChecks(){
        var prior=CurrentSearch();var savedPage=page;var savedView=view;
        var task=new Entry{Title="整理清单示例",Day=Book.Key(DateTime.Today),Cat=data.Categories[0].Id,
            Tags=new List<string>{"材料","核对"},DueDay=Book.Key(DateTime.Today.AddDays(1))};
        data.Items.Add(task);page=1;view=3;ResetSearchFilters();Changed();
        Action<Window,string> click=(w,label)=>{
            w.UpdateLayout();ChildrenOf<Button>(w).First(b=>ChildrenOf<TextBlock>(b).Any(t=>t.Text==label))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        const string name="测试智能清单";
        WithDialog(w=>{
            w.UpdateLayout();
            ChildrenOf<TextBox>(w).Single(t=>Equals(t.Tag,"用空格或逗号分隔多个标签")).Text="#材料 #核对";
            ChildrenOf<TextBox>(w).Single(t=>Equals(t.Tag,"保存智能清单时填写")).Text=name;
            var inputs=ChildrenOf<ComboBox>(w).ToList();
            inputs.Single(box=>box.ItemsSource==SmartList.Plans).SelectedIndex=3;
            inputs.Single(box=>box.ItemsSource==SmartList.Deadlines).SelectedIndex=2;
            EditorPreview(w,"smart-editor");click(w,"保存并应用");
        });
        SmartEditor(null);
        var saved=data.SmartLists.Single(s=>s.Name==name);
        Assert(SearchResults(DateTime.Now).Contains(task)&&db.Load().SmartLists.Any(s=>s.Name==name&&s.Plan==3&&s.Due==2),
            "smart editor applies and stores a named relative list");
        ResetSearchFilters();
        WithDialog(w=>{EditorPreview(w,"smart-library");click(w,name);});SmartLibrary();
        Assert(CurrentSearch().SameFilters(saved),"clicking a saved list restores all conditions");
        WithDialog(w=>{
            w.UpdateLayout();ChildrenOf<TextBox>(w).Single().Text="核对";
            EditorPreview(w,"smart-tags");
            WithDialog(rename=>{
                rename.UpdateLayout();ChildrenOf<TextBox>(rename).First().Text="测试标签已改名";click(rename,"确认更名");
            });
            click(w,"重命名");
        });TagManager();
        Assert(task.Tags.Contains("测试标签已改名")&&saved.Tags.Contains("测试标签已改名"),"renaming from the tag manager updates an active list");
        WithDialog(w=>{
            WithDialog(confirm=>click(confirm,"删除"));click(w,"删除清单");
        });SmartEditor(saved);
        Assert(!data.SmartLists.Contains(saved)&&data.Items.Contains(task),"deleting a saved list keeps its tasks");
        data.Items.Remove(task);UseSearch(prior);page=savedPage;view=savedView;Changed();
    }
}
}
