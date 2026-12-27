using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Shiguang {
// A date and/or clock may lead the title. A duration may follow it. A failed
// or ambiguous match never consumes part of the user's title.
static class QuickInputParser {
    const string Number=@"(?:[0-9]{1,4}|[零〇一二两三四五六七八九十]{1,3})";
    const string Period=@"凌晨|早上|上午|中午|下午|晚上";
    static readonly Regex datePattern=new Regex(
        @"^(?:(?<relative>今天|今日|明天|明日|后天|大后天)|"+
        @"(?<week>本|这|下|下下)?(?:周|星期)(?<weekday>[一二三四五六日天])|"+
        @"(?:(?<year>[0-9]{4})年)?(?<month>"+Number+@")月(?<day>"+Number+@")[日号]|"+
        @"(?:(?<year>[0-9]{4})/)?(?<month>[0-9]{1,2})/(?<day>[0-9]{1,2})|"+
        @"(?<year>[0-9]{4})-(?<month>[0-9]{1,2})-(?<day>[0-9]{1,2}))");
    static readonly Regex clockPattern=new Regex(
        @"^(?:(?<period>"+Period+@")\s*)?(?:(?<hour>[0-9]{1,2})[:：](?<minute>[0-9]{2})|"+
        @"(?<hour>"+Number+@")[点时](?:(?<minute>"+Number+@")分?|(?<half>半)|整)?)");
    static readonly Regex durationPattern=new Regex(
        @"(?:^|[\s,，]+)(?:(?<half>半)\s*个?小时|"+
        @"(?<hours>"+Number+@")(?<half>\.5|个半)?\s*个?小时(?:\s*(?:(?<halfEnd>半)|(?<minutes>"+Number+@")\s*分钟?))?|"+
        @"(?<minutes>"+Number+@")\s*分钟)$");
    static readonly Regex otherTime=new Regex(@"^(?:"+Period+"|"+Number+@"[:：点时]|[0-9]+[年月/])");
    static readonly Regex durationHint=new Regex(@"(?:^|[\s,，])[+\-0-9.]+\s*个?(?:分钟|小时)$");
    const string Digits="零一二三四五六七八九";
    static int ReadNumber(string token){
        int n;
        if(Int32.TryParse(token,NumberStyles.None,CultureInfo.InvariantCulture,out n))return n;
        token=token.Replace('两','二').Replace('〇','零');
        if(token.Length==1)return token=="十"?10:Digits.IndexOf(token[0]);
        if(token.Length==2&&token[0]=='零')return Digits.IndexOf(token[1]);
        int split=token.IndexOf('十');
        if(split<0||split>1||token.Length>split+2)return -1;
        int tens=split==0?1:Digits.IndexOf(token[0]);
        int units=split==token.Length-1?0:Digits.IndexOf(token[split+1]);
        return tens<=0||units<0?-1:tens*10+units;
    }
    static bool ReadDate(Match match,DateTime today,out DateTime day){
        var g=match.Groups;
        day=today.Date;
        if(g["relative"].Success){
            var relative=g["relative"].Value;
            day=day.AddDays(relative=="大后天"?3:relative=="后天"?2:relative.StartsWith("明")?1:0);
        }else if(g["weekday"].Success){
            var week=g["week"].Value;
            int weekday="一二三四五六日".IndexOf(g["weekday"].Value.Replace('天','日'),StringComparison.Ordinal);
            day=Book.Monday(today).AddDays(weekday+(week=="下"?7:week=="下下"?14:0));
            if(week==""&&day<today.Date)day=day.AddDays(7);
        }else{
            int year=g["year"].Success?ReadNumber(g["year"].Value):today.Year;
            int month=ReadNumber(g["month"].Value),date=ReadNumber(g["day"].Value);
            if(!g["year"].Success&&(month<today.Month||month==today.Month&&date<today.Day))year++;
            if(year<1902||year>2099||month<1||month>12||date<1||date>DateTime.DaysInMonth(year,month))return false;
            day=new DateTime(year,month,date);
        }
        return day.Year>=1902&&day.Year<=2099;
    }
    static int ReadClock(Match match){
        var g=match.Groups;
        int hour=ReadNumber(g["hour"].Value);
        int minute=g["minute"].Success?ReadNumber(g["minute"].Value):g["half"].Success?30:0;
        if(hour<0||hour>23||minute<0||minute>59)return -1;
        string period=g["period"].Value;
        if(period!=""){
            if(hour>12||hour==0&&period!="凌晨")return -1;
            if(period=="中午"&&hour!=11&&hour!=12&&hour!=1&&hour!=2)return -1;
            if((period=="上午"||period=="早上"||period=="晚上")&&hour==12)return -1;
            if(period=="凌晨"&&hour==12)hour=0;
            if((period=="下午"||period=="晚上"||period=="中午"&&hour<=2)&&hour<12)hour+=12;
        }
        return hour*60+minute;
    }
    static int ReadDuration(Match match){
        var g=match.Groups;
        int hours=g["hours"].Success?ReadNumber(g["hours"].Value):0;
        int minutes=g["minutes"].Success?ReadNumber(g["minutes"].Value):0;
        if(hours<0||minutes<0||g["hours"].Success&&minutes>=60)return -1;
        if(g["half"].Success&& (g["halfEnd"].Success||g["minutes"].Success))return -1;
        int total=hours*60+minutes+(g["half"].Success||g["halfEnd"].Success?30:0);
        return total<=1440?total:-1;
    }
    static string After(string text,Match prefix){
        return text.Substring(prefix.Length).TrimStart().TrimStart(',','，').TrimStart();
    }
    static bool Separated(string text,Match prefix){
        return text.Length>prefix.Length&&(Char.IsWhiteSpace(text[prefix.Length])||
            text[prefix.Length]=='，'||text[prefix.Length]==',');
    }
    internal static Entry Parse(string input,DateTime selected,DateTime today){
        if(String.IsNullOrWhiteSpace(input)||input.Length>120)return null;
        string text=input.Trim();
        int estimate=30,start=-1;
        var duration=durationPattern.Match(text);
        if(duration.Success){
            estimate=ReadDuration(duration);
            text=text.Substring(0,duration.Index).TrimEnd();
            if(estimate<0||durationPattern.IsMatch(text))return null;
        }
        if(durationHint.IsMatch(text))return null;
        var day=selected.Date;
        var date=datePattern.Match(text);
        if(date.Success){
            if(!ReadDate(date,today,out day))return null;
            bool split=Separated(text,date);
            text=After(text,date);
            if(!split&&!clockPattern.IsMatch(text))return null;
        }
        var time=clockPattern.Match(text);
        if(time.Success){
            start=ReadClock(time);
            if(start<0||!Separated(text,time))return null;
            text=After(text,time);
        }
        if(!duration.Success&&!date.Success&&!time.Success)return null;
        if(text.Length==0||datePattern.IsMatch(text)||otherTime.IsMatch(text))return null;
        return new Entry{Title=text,Day=Book.Key(day),Original=Book.Key(day),Start=start,Estimate=estimate};
    }
}
}
