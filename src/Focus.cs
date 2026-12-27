using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    const int FocusLimit=3;
    static string FocusTitle(Entry e){
        return e.FocusDay!=null&&e.FocusDay==Book.Key(DateTime.Today)?"★ "+e.Title:e.Title;
    }
    Entry[] FocusedOn(DateTime day){
        var key=Book.Key(day);
        return data.Items.Where(e=>e.FocusDay==key&&e.Status!=3)
            .OrderBy(e=>e.Status==2).ThenBy(e=>e.Day,StringComparer.Ordinal).ThenBy(e=>e.Start).ToArray();
    }
    bool SetFocus(Entry e,bool add,DateTime today){
        if(!data.Items.Contains(e)||e.Status==3)return false;
        string key=Book.Key(today);
        if(add==(e.FocusDay==key))return false;
        if(add&&(e.Status==2||FocusedOn(today).Length>=FocusLimit))return false;
        BeginChange(e);
        e.FocusDay=add?key:null;
        e.Record(add?"加入今日重点":"移出今日重点");
        Changed();
        return true;
    }
    void ToggleFocus(Entry e){
        var today=DateTime.Today;
        if(!SetFocus(e,e.FocusDay!=Book.Key(today),today)&&e.Status<2&&data.Items.Contains(e))
            ManageFocus();
    }
    Button FocusButton(bool compact){
        var tasks=FocusedOn(DateTime.Today);
        string count=tasks.Length+" / "+FocusLimit;
        string tip="今日重点 · 已完成 "+tasks.Count(x=>x.Status==2)+" 项\n"+
            (tasks.Length==0?"可从任意日期选取任务":String.Join("\n",tasks.Select(x=>(x.Status==2?"✓  ":"•  ")+x.Title)));
        var b=Btn(H(Icon(tasks.Length==0?"\uE734":"\uE735",compact?12:14,Blue),Space(5),
            T((compact?"重点 ":"今日重点  ")+count,compact?12:13,Blue,true)),
            ManageFocus,tip,compact&&tasks.Length>0?Pale:"Transparent",compact?6:10,compact?2:7);
        if(compact)b.Margin=new Thickness(6,0,0,0);
        System.Windows.Automation.AutomationProperties.SetName(b,"今日重点 "+count);
        return b;
    }
    Action refreshFocus;
    void ManageFocus(){
        if(dialog!=null){dialog.Activate();return;}
        var w=Form("今日重点",558);
        Entry selectedTask=null;
        var list=Stack();var matches=Stack();
        var query=Input("",120);query.Tag="搜索所有日期的未完成任务";
        var hint=T("",13,Blue,true);
        var body=Stack(WrapText("从任意日期挑选最多 3 项。原计划和统计保持不变，点标题可定位任务。",13,Sub),
            Space(10),hint,list,Space(12),query,Space(6),matches);
        int block=0;
        const int batch=8;
        Action paint=null;
        paint=()=>{
            var today=DateTime.Today;
            var key=Book.Key(today);
            var picked=FocusedOn(today);
            bool full=picked.Length>=FocusLimit;
            hint.Text=today.ToString("M月d日")+"   ·   已选 "+picked.Length+" / "+FocusLimit+
                (full?"   ·   移出一项后可重新选择":"");
            list.Children.Clear();matches.Children.Clear();
            Func<Entry,bool,FrameworkElement> row=(task,added)=>{
                string info=data.Cat(task.Cat).Name+"  ·  "+(task.Inbox?"收件箱":(task.Day==key?"今天":task.Day)+"  ·  "+PlanTime(task));
                string label=(task.Status==2?"✓  ":task.Running!=0?"▶  ":"")+task.Title;
                var link=Btn(Stack(T(label,14,Ink,true),T(info,12,Sub)),()=>{selectedTask=task;w.Close();},
                    task.Title+"\n"+info+" · 点击定位","Transparent",6,4);
                link.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                var toggle=Small(added?"移出":"加入",()=>{
                    SetFocus(task,!added,DateTime.Today);paint();
                },!added);
                toggle.IsEnabled=added||!full;
                var item=Box(Pair(link,toggle),added?Pale:Soft,8,4);
                item.Margin=Top(5);return item;
            };
            foreach(var task in picked)Add(list,row(task,true));
            string term=query.Text.Trim();
            string selectedKey=Book.Key(selected);
            var all=data.Items.Where(t=>t.Status<2&&t.FocusDay!=key&&
                (term.Length==0||t.Title.IndexOf(term,StringComparison.CurrentCultureIgnoreCase)>=0||
                t.Note.IndexOf(term,StringComparison.CurrentCultureIgnoreCase)>=0))
                .OrderBy(t=>t.Inbox?2:t.Day==key?0:t.Day==selectedKey?1:3)
                .ThenBy(t=>Math.Abs((Book.Date(t.Day)-today).Days))
                .ThenByDescending(t=>t.Priority).ThenBy(t=>t.Start).ToList();
            if(all.Count==0){Add(matches,T(term.Length==0?"没有其他待办":"没有匹配的待办",13,Sub));return;}
            int pages=(all.Count+batch-1)/batch;
            block=Math.Min(block,pages-1);
            if(pages>1){
                var prev=Small("上一页",()=>{block--;paint();});prev.IsEnabled=block>0;
                var next=Small("下一页",()=>{block++;paint();});next.IsEnabled=block<pages-1;
                Add(matches,Pair(T("共 "+all.Count+" 项",13,Sub),H(prev,T((block+1)+" / "+pages,12,Sub),next)));
            }
            foreach(var task in all.Skip(block*batch).Take(batch))Add(matches,row(task,false));
        };
        query.TextChanged+=delegate{block=0;paint();};paint();
        refreshFocus=paint;
        try{Present(w,body,RightActions(Primary("完成选择",w.Close)),"\uE735",Blue,Pale);}
        finally{refreshFocus=null;}
        if(selectedTask!=null)Locate(selectedTask);
    }
}
}
