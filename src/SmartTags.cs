using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    IEnumerable<string> TagNames(){
        // Saved lists may use tags for which there are no tasks yet.
        return data.Items.Concat(data.Trash).Concat(data.Templates).SelectMany(t=>t.Tags)
            .Concat(data.SmartLists.SelectMany(s=>s.Tags)).Concat(advanced.Tags)
            .GroupBy(t=>t,TagRules.Comparer).OrderByDescending(g=>g.Count())
            .ThenBy(g=>g.Key,StringComparer.CurrentCultureIgnoreCase).Select(g=>g.Key);
    }
    static void ReplaceTag(List<string> tags,string old,string replacement){
        int index=tags.FindIndex(t=>TagRules.Comparer.Equals(t,old));
        if(index<0)return;
        if(replacement==null||(!TagRules.Comparer.Equals(replacement,old)&&tags.Contains(replacement,TagRules.Comparer)))
            tags.RemoveAt(index);
        else tags[index]=replacement;
    }
    void UpdateTag(string old,string replacement){
        // Keep older snapshots consistent without erasing unrelated undo history.
        foreach(var task in data.Items.Concat(data.Trash).Concat(data.Templates))ReplaceTag(task.Tags,old,replacement);
        foreach(var frame in undo)foreach(var task in frame.Before.Concat(frame.Recycled))ReplaceTag(task.Tags,old,replacement);
        foreach(var list in data.SmartLists)ReplaceTag(list.Tags,old,replacement);
        ReplaceTag(advanced.Tags,old,replacement);
        searchPage=0;searchOffset=0;Changed();
    }
    bool RenameTag(string tag){
        var w=Form("重命名标签",460);
        var input=Input(tag,24);
        var error=WrapText("",13,Danger);
        string result=null;
        Action save=()=>{
            List<string> names;string reason;
            if(!TagRules.TryParse(input.Text,out names,out reason)||names.Count!=1){
                error.Text=reason??"请填写一个标签名称。";return;
            }
            var candidate=names[0];
            if(!TagRules.Comparer.Equals(candidate,tag)&&TagNames().Contains(candidate,TagRules.Comparer)){
                error.Text="已经有同名标签，请换个名称。";return;
            }
            result=candidate;w.Close();
        };
        ShowForm(w,Stack(WrapText("同步修改所有任务、回收站、模板和清单中的标签。全局更名不支持撤销。",13,Sub),
            Field("标签名称",input),error,RightActions(CancelButton(w,false),Primary("确认更名",save))),input,save);
        if(result==null||result==tag)return false;
        UpdateTag(tag,result);return true;
    }
    void TagManager(){
        var w=Form("管理标签",526);
        var input=Input("",24);input.Tag="查找标签";
        var rows=Stack();
        var body=Stack(WrapText("编辑任务时可以添加标签。这里的更改也会同步到回收站、模板和智能清单。",13,Sub),Space(10),input,Space(8),rows);
        int index=0;
        const int batch=10;
        Action render=null;
        render=()=>{
            rows.Children.Clear();
            string term=input.Text.Trim().TrimStart('#','＃');
            var names=TagNames().Where(tag=>tag.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0).ToList();
            if(names.Count==0){Add(rows,T("暂无匹配的标签",14,Sub));return;}
            int pages=(names.Count+batch-1)/batch;
            index=Math.Min(index,pages-1);
            if(pages>1){
                var prev=Small("上一页",()=>{index--;render();});prev.IsEnabled=index>0;
                var next=Small("下一页",()=>{index++;render();});next.IsEnabled=index+1<pages;
                Add(rows,Pair(T("共 "+names.Count+" 个标签",13,Sub),H(prev,T((index+1)+" / "+pages,13,Sub),next)));
            }
            foreach(var tag in names.Skip(index*batch).Take(batch)){
                var label=T("#"+tag,14,Ink,true);label.ToolTip=tag;
                var rename=Small("重命名",()=>{if(RenameTag(tag)){input.Clear();render();}},true);
                var remove=Small("移除",()=>{
                    int count=data.Items.Count(t=>t.Tags.Contains(tag,TagRules.Comparer));
                    int saved=data.SmartLists.Count(s=>s.Tags.Contains(tag,TagRules.Comparer));
                    if(!Notice("移除标签","从 "+count+" 条任务、回收站、模板和 "+saved+
                        " 个智能清单中移除此标签。任务会保留，筛选结果可能改变。此操作不支持撤销。",
                        "#"+tag,"移除",destructive:true))return;
                    UpdateTag(tag,null);render();
                });
                Add(rows,Box(Pair(label,H(rename,remove)),Soft,8,8));Add(rows,Space(5));
            }
        };
        input.TextChanged+=delegate{index=0;render();};render();
        Present(w,body,RightActions(Primary("关闭",w.Close)),"\uE8EC",Blue,Pale);
    }
}
}
