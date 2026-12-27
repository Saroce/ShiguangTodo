using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    // The existing category, keyword and state controls remain the source of
    // those values. Only the list view reads advanced conditions.
    SmartList advanced=new SmartList();
    SmartList CurrentSearch(){
        var current=advanced.Copy();
        current.Query=phrase.Trim();current.State=searchState;current.Category=filter;
        return current;
    }
    void UseSearch(SmartList conditions){
        if(searchDelay!=null)searchDelay.Stop();
        advanced=conditions.Copy();
        filter=conditions.Category;phrase=conditions.Query;searchState=conditions.State;
        searchCategory=filter;searchPage=0;searchOffset=0;
    }
    void ResetSearchFilters(){UseSearch(new SmartList());}
    FrameworkElement SmartToolbar(int count){
        var spec=CurrentSearch();
        var saved=data.SmartLists.FirstOrDefault(s=>s.SameFilters(spec));
        var chips=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
        Action<string,string,Action<SmartList>> chip=(label,description,remove)=>{
            var name=T(label,12,Blue,true);name.MaxWidth=158;
            var button=Btn(H(name,Space(8),Icon("\uE711",11,Blue)),()=>{
                // Keep text entered during the search debounce interval.
                var current=CurrentSearch();remove(current);UseSearch(current);Refresh();
            },description+"\n点击移除此条件",Pale,9,5);
            System.Windows.Automation.AutomationProperties.SetName(button,"移除筛选条件 "+description);
            button.Margin=new Thickness(0,2,7,2);Add(chips,button);
        };
        if(spec.Plan!=0){
            string plan=spec.Plan==SmartList.Custom?spec.From+" 至 "+spec.Until:SmartList.Plans[spec.Plan];
            chip(plan,"计划日期  "+plan,s=>{s.Plan=0;s.From=s.Until=null;});
        }
        if(spec.Due!=0){
            string deadline=SmartList.Deadlines[spec.Due];
            chip(deadline,"截止日期  "+deadline,s=>s.Due=0);
        }
        if(spec.Tags.Count>0){
            string label="#"+spec.Tags[0]+(spec.Tags.Count>1?" 等 "+spec.Tags.Count+" 个标签":"");
            chip(label,"标签  #"+String.Join(spec.AnyTag?" 或 #":" + #",spec.Tags),s=>s.Tags.Clear());
        }
        var actions=H(Small("筛选条件",()=>SmartEditor(null),chips.Children.Count>0),Space(5),
            Small("智能清单",SmartLibrary,saved!=null),Space(5),Small("管理标签",TagManager));
        // The category banner already shows the result count when a category is active.
        if(saved!=null){
            var text=T(saved.Name,13,Blue,true);text.MaxWidth=140;text.Margin=new Thickness(0,5,12,5);
            text.ToolTip=saved.Name+"\n"+spec.Describe(data,true);chips.Children.Insert(0,text);
        }
        if(filter==null){
            var total=T("共 "+count+" 项",13,Sub);total.Margin=new Thickness(0,5,12,5);chips.Children.Insert(0,total);
        }
        return Pair(chips,actions);
    }
    void SmartLibrary(){
        var w=Form("智能清单",548);
        var rows=Stack(WrapText("清单保存筛选条件，任务或日期变化时会自动重新匹配。",13,Sub),Space(12));
        var current=CurrentSearch();
        SmartList edit=null,chosen=null;
        bool create=false;
        if(data.SmartLists.Count==0)Add(rows,T("还没有保存的清单。可从当前筛选条件开始。",14,Ink));
        foreach(var item in data.SmartLists){
            bool active=current.SameFilters(item);
            string details=item.Describe(data,true);
            if(details.Length==0)details="全部任务";
            var info=Stack(T((active?"✓  ":"")+item.Name,15,active?Blue:Ink,true),Space(3),T(details,12,Sub));
            var link=Btn(info,()=>{chosen=item;w.Close();},item.Name+"\n"+details,"Transparent",8,6);
            link.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            var apply=Small("应用",()=>{chosen=item;w.Close();},true);
            var modify=Small("编辑",()=>{edit=item;w.Close();});
            Add(rows,Box(Pair(link,H(apply,modify)),Soft,9,5));Add(rows,Space(7));
        }
        Present(w,rows,RightActions(Small("关闭",w.Close),Primary("用当前条件新建",()=>{create=true;w.Close();})),"\uE8FD",Blue,Pale);
        if(chosen!=null){UseSearch(chosen);Refresh();}
        else if(create||edit!=null)SmartEditor(edit);
    }
    void SmartEditor(SmartList existing){
        var spec=existing??CurrentSearch();
        var w=Form(existing==null?"筛选条件":"编辑智能清单",584);
        var query=Input(spec.Query,300);query.Tag="搜索标题或备注";
        var state=Combo(SmartList.States,spec.State);
        var categories=Combo(new[]{"全部分类"}.Concat(data.Categories.Select(c=>c.Name)).ToArray(),
            spec.Category==null?0:1+data.Categories.FindIndex(c=>c.Id==spec.Category));
        var plan=Combo(SmartList.Plans,spec.Plan);
        var due=Combo(SmartList.Deadlines,spec.Due);
        Func<string,DatePicker> picker=key=>new DatePicker{SelectedDate=key==null?DateTime.Today:Book.Date(key),
            DisplayDateStart=new DateTime(1902,1,1),DisplayDateEnd=new DateTime(2099,12,31)};
        var start=picker(spec.From);var end=picker(spec.Until);
        var range=Two(Field("开始日期",start),Field("结束日期",end));
        Action showDates=()=>range.Visibility=plan.SelectedIndex==SmartList.Custom?Visibility.Visible:Visibility.Collapsed;
        plan.SelectionChanged+=delegate{showDates();};showDates();
        var tags=Input(String.Join(" ",spec.Tags),500);tags.Tag="用空格或逗号分隔多个标签";
        var mode=Combo(new[]{"同时匹配全部标签","至少匹配一个标签"},spec.AnyTag?1:0);
        var picks=new WrapPanel{Margin=Top(5)};
        var error=WrapText("",13,Danger);
        var buttons=new Dictionary<string,Button>(TagRules.Comparer);
        foreach(var tag in TagNames().Take(12)){
            var label=T("#"+tag,12,Blue);label.MaxWidth=125;
            var toggle=Btn(label,()=>{
                List<string> values;string why;
                if(!TagRules.TryParse(tags.Text,out values,out why)){error.Text=why;return;}
                if(values.RemoveAll(x=>TagRules.Comparer.Equals(x,tag))==0){
                    if(values.Count==20){error.Text="最多选择 20 个标签。";return;}
                    values.Add(tag);
                }
                tags.Text=String.Join(" ",values);error.Text="";
            },"添加或移除 #"+tag,Soft,8,4);
            buttons[tag]=toggle;
            toggle.Margin=new Thickness(0,3,5,1);Add(picks,toggle);
        }
        Action markTags=()=>{
            List<string> selectedTags;string reason;
            TagRules.TryParse(tags.Text,out selectedTags,out reason);
            foreach(var choice in buttons){
                bool on=selectedTags.Contains(choice.Key,TagRules.Comparer);
                choice.Value.Background=B(on?Pale:Soft);
                var label=(TextBlock)choice.Value.Content;
                label.Foreground=B(on?Blue:Sub);
                label.Text=(on?"✓  #":"#")+choice.Key;
            }
        };
        tags.TextChanged+=delegate{markTags();};markTags();
        var name=Input(existing==null?"":existing.Name,40);name.Tag="保存智能清单时填写";
        var body=Stack(query,Two(Field("任务状态",state),Field("分类",categories)),
            Two(Field("计划日期",plan),Field("截止日期",due)),range,Space(6),
            WrapText("改期只改变计划日期。今天截止、临期和已过截止日只匹配未完成的任务。",12,Sub),
            Two(Field("标签",tags),Field("匹配方式",mode)),picks,Field("智能清单名称",name),error);
        Action<bool> apply=save=>{
            error.Text="";
            if(plan.SelectedIndex<0||due.SelectedIndex<0||state.SelectedIndex<0||categories.SelectedIndex<0){
                error.Text="请检查日期、状态和分类选项。";return;
            }
            if(plan.SelectedIndex==SmartList.Custom&&(!start.SelectedDate.HasValue||!end.SelectedDate.HasValue||
                start.SelectedDate>end.SelectedDate)){error.Text="请选择有效的起止日期，结束日期不能早于开始日期。";return;}
            List<string> values;string reason;
            if(!TagRules.TryParse(tags.Text,out values,out reason)){error.Text=reason;return;}
            var result=new SmartList{Name=name.Text.Trim(),Query=query.Text.Trim(),Tags=values,
                Category=categories.SelectedIndex<=0?null:data.Categories[categories.SelectedIndex-1].Id,
                Plan=plan.SelectedIndex,Due=due.SelectedIndex,State=state.SelectedIndex,AnyTag=mode.SelectedIndex==1};
            if(result.Plan==SmartList.Custom){
                result.From=Book.Key(start.SelectedDate.Value);result.Until=Book.Key(end.SelectedDate.Value);
            }
            if(save){
                if(result.Name.Length==0||result.Name.Any(Char.IsControl)){error.Text="请填写有效的清单名称。";name.Focus();return;}
                if(data.SmartLists.Any(s=>s!=existing&&StringComparer.OrdinalIgnoreCase.Equals(s.Name,result.Name))){
                    error.Text="已有同名清单，请更换名称。";return;
                }
                if(existing==null)data.SmartLists.Add(result);
                else data.SmartLists[data.SmartLists.IndexOf(existing)]=result;
            }
            UseSearch(result);w.Close();
            if(save)Changed();else Refresh();
        };
        var saveButton=Primary("保存并应用",()=>apply(true));
        UIElement actions=existing==null?(UIElement)RightActions(CancelButton(w,false),Small("仅应用",()=>apply(false),true),saveButton):
            Pair(DeleteLink("删除清单",()=>{
                if(!Notice("删除智能清单","仅删除保存的筛选条件。原任务和当前搜索结果都会保留。",existing.Name,"删除",destructive:true))return;
                data.SmartLists.Remove(existing);w.Close();Changed();
            }),RightActions(CancelButton(w,false),saveButton));
        Present(w,body,actions,"\uE71C",Blue,Pale);
    }
}
}
