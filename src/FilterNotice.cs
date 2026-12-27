using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Shiguang {
partial class App {
    void ClearCategoryFilter(){
        filter=null;
        Refresh();
    }
    FrameworkElement FilterNotice(string category,string scope,int total,int hidden,int folded=0,bool compact=false){
        var cat=data.Cat(category);
        string title="仅看「"+cat.Name+"」";
        string count=(total-hidden-folded)+" / "+total;
        string detail=scope+"显示 "+count+" 项  ·  已隐藏 "+hidden+" 项";
        if(folded>0)detail+="  ·  折叠 "+folded+" 项";
        string shortCount=count+" · 隐藏 "+hidden+(folded>0?" · 折叠 "+folded:"");
        var clear=Btn(T(compact?"全部分类":"显示全部分类",compact?12:13,Blue,true),()=>{
            if(compact){deskFilter=null;Refresh();}
            else ClearCategoryFilter();
        },"只取消分类筛选，保留其他条件",compact?Paper:"Transparent",compact?6:9,compact?2:5);
        // In the main view the category is already named in the selector above.
        var row=G(0,-1,0,0);
        Add(row,H(Dot(cat.Color,8),Space(8)));
        Add(row,compact?T(title,12,Blue,true):T(detail,13,Sub),1);
        if(compact)Add(row,T(" "+shortCount,12,Ink),2);
        Add(row,clear,3);clear.Margin=M(compact?5:3);
        var bar=Box(row,compact?Pale:Soft,8);
        bar.Padding=new Thickness(compact?6:12,compact?3:1,0,compact?3:1);
        bar.Margin=new Thickness(0,compact?4:0,0,compact?0:8);
        bar.ToolTip=title+"  "+detail;
        return bar;
    }
    FrameworkElement DayFilterNotice(string category,bool compact=false){
        var day=data.ByDay()[Book.Key(selected)];
        int folded=data.Fold?day.Count(e=>e.Cat==category&&e.Status>=2&&(compact||focusTask!=e.Id)):0;
        return FilterNotice(category,"当天",day.Count(),day.Count(e=>e.Cat!=category),folded,compact);
    }
    FrameworkElement MonthFilterNotice(DateTime first,DateTime end){
        var days=data.ByDay();
        int total=0,hidden=0;
        for(var d=first;d<=end;d=d.AddDays(1)){
            foreach(var task in days[Book.Key(d)]){
                if(task.Status==3)continue;
                total++;
                if(task.Cat!=filter)hidden++;
            }
        }
        return FilterNotice(filter,"当月",total,hidden);
    }
}
}
