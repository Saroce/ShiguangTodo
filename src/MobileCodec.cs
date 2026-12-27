using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Shiguang {
partial class Database {
    // A successful mobile import must also be readable on the next SQLite load.
    internal static void ValidateMobile(Book b){ValidateBook(b);}
}

static class MobileCodec {
    internal const int MaxBytes=8*1024*1024;
    static readonly string[] shared={"Items","Trash","Templates","Categories","SmartLists","Habits",
        "TimerMode","UsePomodoro","Rhythm"};
    static readonly Dictionary<Type,Dictionary<string,FieldInfo>> fields=new[]{
        typeof(Book),typeof(Category),typeof(Entry),typeof(CheckStep),typeof(SmartList),typeof(Habit),
        typeof(PomodoroRun),typeof(PomodoroRhythm),typeof(SkippedBreak)
    }.ToDictionary(t=>t,t=>t.GetFields(BindingFlags.Public|BindingFlags.Instance)
        .Where(f=>t!=typeof(Book)||shared.Contains(f.Name)).ToDictionary(f=>f.Name));
    static readonly HashSet<string> optional=new HashSet<string>{
        "Original","Series","StartedAt","DoneAt","FocusDay","DueDay","ParentId","DeletedAt",
        "DeleteGroup","Pomodoro","Category","From","Until"};
    static readonly Regex idPattern=new Regex(@"\A[a-zA-Z0-9_-]{1,128}\z",RegexOptions.CultureInvariant);
    static readonly Regex tickPattern=new Regex(@"\A(?:0|[1-9][0-9]{0,18})\z",RegexOptions.CultureInvariant);
    static readonly Encoding utf8=new UTF8Encoding(false,true);
    static JavaScriptSerializer Serializer(){return new JavaScriptSerializer{MaxJsonLength=MaxBytes,RecursionLimit=16};}
    static bool IsTicks(string name){return name=="Running"||name=="SnoozeUtc"||name=="LastReminderUtc";}

    // Omit the computed Logged property. Keep UTC ticks exact across JSON.parse/stringify.
    static Dictionary<string,object> WriteEntry(Entry entry){
        var row=new Dictionary<string,object>(fields[typeof(Entry)].Count);
        foreach(var f in fields[typeof(Entry)].Values){
            var value=f.GetValue(entry);
            row.Add(f.Name,IsTicks(f.Name)?((long)value).ToString(CultureInfo.InvariantCulture):value);
        }
        return row;
    }
    static void CheckSize(string json){
        if(String.IsNullOrWhiteSpace(json)||json.Length>MaxBytes||utf8.GetByteCount(json)>MaxBytes)
            throw new InvalidDataException("同步数据为空或超过 8 MiB。");
    }
    internal static string Encode(Book b){
        Validate(b);
        var snapshot=new Dictionary<string,object>();
        foreach(var name in shared){
            object value=fields[typeof(Book)][name].GetValue(b);
            var entries=value as List<Entry>;
            snapshot.Add(name,entries==null?value:entries.Select(WriteEntry));
        }
        string json;
        try{json=Serializer().Serialize(snapshot);}
        catch(InvalidOperationException ex){throw new InvalidDataException("无法编码同步数据，请检查是否超过 8 MiB。",ex);}
        CheckSize(json);
        return json;
    }
    internal static string Revision(string encoded){
        using(var hash=SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(utf8.GetBytes(encoded))).Replace("-","").ToLowerInvariant();
    }

    // JavaScriptSerializer otherwise coerces strings to numbers, fills missing fields
    // with constructor defaults (including random IDs) and ignores unrecognised fields.
    static InvalidDataException Invalid(){return new InvalidDataException("同步数据缺少必要字段，或格式与当前版本不兼容。");}
    static void CheckShape(Type type,object raw){
        if(raw==null)throw Invalid();
        if(type==typeof(string)){
            if(!(raw is string)||((string)raw).IndexOf('\0')>=0)throw Invalid();
            return;
        }
        if(type==typeof(int)||type==typeof(long)||type==typeof(bool)){
            if(raw.GetType()!=type&&!(type==typeof(long)&&raw is int))throw Invalid();
            return;
        }
        if(type.IsGenericType&&type.GetGenericTypeDefinition()==typeof(List<>)){
            var list=raw as object[];
            if(list==null)throw Invalid();
            var element=type.GetGenericArguments()[0];
            foreach(var item in list)CheckShape(element,item);
            return;
        }
        var row=raw as Dictionary<string,object>;
        if(row==null)throw Invalid();
        if(type==typeof(Dictionary<string,long>)){
            foreach(var seconds in row.Values)CheckShape(typeof(long),seconds);
            return;
        }
        var members=fields[type];
        if(row.Keys.Any(k=>!members.ContainsKey(k)))throw Invalid();
        foreach(var f in members.Values){
            object value;
            if(!row.TryGetValue(f.Name,out value)||value==null){
                if(optional.Contains(f.Name))continue;
                throw Invalid();
            }
            if(IsTicks(f.Name)){
                long ticks;
                if(!(value is string)||!tickPattern.IsMatch((string)value)||
                    !long.TryParse((string)value,NumberStyles.None,CultureInfo.InvariantCulture,out ticks))throw Invalid();
                row[f.Name]=ticks;
            }else CheckShape(f.FieldType,value);
        }
    }
    static bool ValidId(string id){
        return idPattern.IsMatch(id)&&id!="__proto__"&&id!="constructor"&&id!="prototype";
    }
    static bool WithinCalendar(string date){
        return date==null||(String.CompareOrdinal(date,"1800-01-01")>=0&&String.CompareOrdinal(date,"2301-01-01")<0);
    }
    static string Label(string title,string id){
        return String.IsNullOrWhiteSpace(title)?id.Substring(0,Math.Min(id.Length,32)):
            title.Substring(0,Math.Min(title.Length,32));
    }
    static void Validate(Book b){
        Database.ValidateMobile(b);
        var names=new HashSet<string>();
        foreach(var c in b.Categories)
            if(!ValidId(c.Id)||c.Id=="mini-focus"||c.Goal>168*60||c.Name.Length>10||!names.Add(c.Name))
                throw new InvalidDataException("请检查分类「"+Label(c.Name,c.Id)+"」的标识、名称或每周目标。");
        foreach(var h in b.Habits)
            if(!ValidId(h.Id))throw new InvalidDataException("习惯「"+Label(h.Title,h.Id)+"」的标识无效。");
        var active=b.Items.Where(t=>t.Status==1).Skip(1).Concat(b.Trash.Concat(b.Templates).Where(t=>t.Status==1)).FirstOrDefault();
        if(active!=null)throw new InvalidDataException("「"+Label(active.Title,active.Id)+"」状态异常，只允许一个进行中的任务。");
        var excess=b.Items.Where(t=>t.Status!=3&&t.FocusDay!=null).GroupBy(t=>t.FocusDay).FirstOrDefault(g=>g.Count()>3);
        if(excess!=null)throw new InvalidDataException(excess.Key+" 的重点超过三项，请先调整。");
        foreach(var t in b.Items.Concat(b.Trash).Concat(b.Templates)){
            if(!ValidId(t.Id)||(t.Series!=null&&!ValidId(t.Series))||(t.DeleteGroup!=null&&!ValidId(t.DeleteGroup))||
                String.IsNullOrWhiteSpace(t.Title)||t.Title.Length>120||t.Note.Length>3000||t.Order<0||
                !WithinCalendar(t.Day)||!WithinCalendar(t.Original)||!WithinCalendar(t.DueDay)||!WithinCalendar(t.FocusDay)||
                !WithinCalendar(t.StartedAt)||!WithinCalendar(t.DoneAt)||!WithinCalendar(t.DeletedAt)||
                t.Seconds.Keys.Any(day=>!WithinCalendar(day)))
                throw new InvalidDataException("请检查 "+t.Day+"「"+Label(t.Title,t.Id)+"」的名称、备注、标识、日期或排序。");
        }
    }
    internal static Book Decode(string json,Book current){
        Book incoming;
        try{
            CheckSize(json);
            var serializer=Serializer();
            var raw=serializer.DeserializeObject(json);
            CheckShape(typeof(Book),raw);
            incoming=serializer.ConvertToType<Book>(raw);
            Validate(incoming);
        }catch(InvalidDataException){throw;}
        catch(IOException){throw;}
        catch(Exception ex){throw new InvalidDataException("无法读取同步数据，请检查文件格式和版本。",ex);}

        // Keep desktop-only settings and live window references. Detach the collections
        // so that a rejected preview or failed save can never unpin a desktop note.
        var result=current.SettingsSnapshot();
        foreach(var f in fields[typeof(Book)].Values)f.SetValue(result,f.GetValue(incoming));
        var categories=new HashSet<string>(result.Categories.Select(c=>c.Id));
        var original=new HashSet<string>(current.Categories.Select(c=>c.Id));
        var added=result.Categories.Where(c=>!original.Contains(c.Id)).ToDictionary(c=>c.Name,c=>c.Id);
        var remapped=new Dictionary<string,string>();
        result.Windows=new Dictionary<string,Place>(current.Windows);
        // First sync may adopt the other installation's ID for a same-name category.
        // Only unmatched, unique names qualify. An actual removal drops its pin.
        foreach(var group in current.Categories.GroupBy(c=>c.Name)){
            foreach(var c in group){
                if(categories.Contains(c.Id))continue;
                string next;Place place;
                if(group.Count()==1&&added.TryGetValue(c.Name,out next)){
                    remapped[c.Id]=next;
                    if(current.Windows.TryGetValue(c.Id,out place))result.Windows[next]=place;
                }
                result.Windows.Remove(c.Id);
            }
        }
        result.Pins=current.Pins.Select(k=>remapped.ContainsKey(k)?remapped[k]:k).Where(categories.Contains).ToList();
        return result;
    }
}
}
