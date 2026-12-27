using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Shiguang {
static class TagRules {
    static readonly Regex delimiters=new Regex(@"[\s#＃,，;；]+");
    internal static readonly StringComparer Comparer=StringComparer.OrdinalIgnoreCase;
    internal static bool TryParse(string text,out List<string> tags,out string error){
        tags=delimiters.Split(text??"").Where(t=>t.Length>0).Distinct(Comparer).ToList();
        error=tags.Count>20?"每项最多 20 个标签。":
            tags.Any(t=>t.Length>24)?"每个标签最多 24 个字符。":
            tags.Any(t=>t.Any(Char.IsControl))?"标签中不能使用控制字符。":null;
        return error==null;
    }
    internal static bool Valid(List<string> tags){
        return tags!=null&&tags.Count<=20&&tags.All(t=>!String.IsNullOrEmpty(t)&&t.Length<=24&&
            !delimiters.IsMatch(t)&&!t.Any(Char.IsControl))&&tags.Distinct(Comparer).Count()==tags.Count;
    }
}

// A saved list contains conditions, never cached task IDs or yesterday's relative dates.
public class SmartList {
    public string Name="",Query="",Category,From,Until;
    public int State,Plan,Due;
    public bool AnyTag;
    public List<string> Tags=new List<string>();
    internal const int Custom=7,InboxOnly=8;
    internal static readonly string[] States={"全部状态","未开始","进行中","已完成","已取消","计划已过期"};
    internal static readonly string[] Plans={"全部日期","今天","明天","未来 7 天（含今天）","本周","下周","本月","自定义日期","收件箱","已排期"};
    internal static readonly string[] Deadlines={"不限截止日期","今天截止","临期（含今天 3 天内）","已过截止日","已设截止日期","无截止日期"};
    internal SmartList Copy(){
        var copy=(SmartList)MemberwiseClone();copy.Tags=new List<string>(Tags);return copy;
    }
    internal static bool ValidLists(Book book){
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return book.SmartLists!=null&&book.SmartLists.All(s=>s!=null&&s.Valid(book)&&names.Add(s.Name));
    }
    bool Valid(Book book){
        if(String.IsNullOrWhiteSpace(Name)||Name.Length>40||Name!=Name.Trim()||Name.Any(Char.IsControl)||
            Query==null||Query.Length>300||!TagRules.Valid(Tags)||(Category!=null&&book.Cat(Category)==null)||
            State<0||State>=States.Length||Plan<0||Plan>=Plans.Length||Due<0||Due>=Deadlines.Length)return false;
        if(Plan!=Custom)return From==null&&Until==null;
        DateTime a,b;
        return DateTime.TryParseExact(From,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out a)&&
            DateTime.TryParseExact(Until,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out b)&&
            a.Year>=1902&&b.Year<=2099&&a<=b;
    }
    internal bool SameFilters(SmartList other){
        return Query==other.Query&&Category==other.Category&&State==other.State&&Plan==other.Plan&&
            Due==other.Due&&From==other.From&&Until==other.Until&&
            (Tags.Count<2||AnyTag==other.AnyTag)&&Tags.Count==other.Tags.Count&&Tags.All(t=>other.Tags.Contains(t,TagRules.Comparer));
    }
    internal string Describe(Book book,bool includeBasic){
        var parts=new List<string>();
        if(includeBasic){
            if(Category!=null)parts.Add(book.Cat(Category).Name);
            if(Query.Length>0)parts.Add("“"+Query+"”");
            if(State!=0)parts.Add(States[State]);
        }
        if(Plan!=0)parts.Add(Plan==Custom?From+" 至 "+Until:Plans[Plan]);
        if(Due!=0)parts.Add(Deadlines[Due]);
        if(Tags.Count>0)parts.Add("#"+String.Join(AnyTag?" 或 #":" + #",Tags));
        return String.Join("  ·  ",parts);
    }

    // Category filtering is done separately so the list can explain how many matches it hides.
    internal Func<Entry,bool> Match(DateTime now){
        var today=now.Date;var first=From;var last=Until;
        switch(Plan){
            case 1:first=last=Book.Key(today);break;
            case 2:first=last=Book.Key(today.AddDays(1));break;
            case 3:first=Book.Key(today);last=Book.Key(today.AddDays(6));break;
            case 4:case 5:
                var monday=Book.Monday(today).AddDays(Plan==4?0:7);
                first=Book.Key(monday);last=Book.Key(monday.AddDays(6));break;
            case 6:
                var month=new DateTime(today.Year,today.Month,1);
                first=Book.Key(month);last=Book.Key(month.AddMonths(1).AddDays(-1));break;
        }
        string key=Book.Key(today),soon=Book.Key(today.AddDays(2));
        return task=>{
            if(Plan!=0&&task.Inbox!=(Plan==InboxOnly))return false;
            if(first!=null&&(String.CompareOrdinal(task.Day,first)<0||String.CompareOrdinal(task.Day,last)>0))return false;
            if(State==5){if(task.Inbox||!task.IsOverdue(now))return false;}
            else if(State!=0&&task.Status!=State-1)return false;
            if(Due!=0){
                if(Due<=3&&task.Status>=2)return false;
                if(Due==5?task.DueDay!=null:task.DueDay==null)return false;
                if(Due==1&&task.DueDay!=key)return false;
                if(Due==2&&(String.CompareOrdinal(task.DueDay,key)<0||String.CompareOrdinal(task.DueDay,soon)>0))return false;
                if(Due==3&&String.CompareOrdinal(task.DueDay,key)>=0)return false;
            }
            if(Query.Length>0&&task.Title.IndexOf(Query,StringComparison.CurrentCultureIgnoreCase)<0&&
                task.Note.IndexOf(Query,StringComparison.CurrentCultureIgnoreCase)<0)return false;
            if(Tags.Count==0)return true;
            return AnyTag?Tags.Any(t=>task.Tags.Contains(t,TagRules.Comparer)):Tags.All(t=>task.Tags.Contains(t,TagRules.Comparer));
        };
    }
}
}
