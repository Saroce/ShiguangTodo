using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Windows.Globalization;
using WinCalendar=Windows.Globalization.Calendar;

namespace Shiguang {
static class ChineseDates {
    public struct DateLabel {
        public string Day,Month,Special;
        public bool FromWindows;
        public string Caption{get{return String.IsNullOrEmpty(Special)?Day:Special.Split('、')[0];}}
        public string Details{get{return (String.IsNullOrEmpty(Day)?"":"农历"+(Day==Month?Month+"初一":Month+Day))+
            (String.IsNullOrEmpty(Special)?"":"  ·  "+Special);}}
    }
    static WinCalendar windows;
    static bool unsupported;
    static readonly ChineseLunisolarCalendar fallback=new ChineseLunisolarCalendar();
    static readonly Dictionary<DateTime,DateLabel> cache=new Dictionary<DateTime,DateLabel>();
    static readonly Dictionary<int,string> festivals=new Dictionary<int,string>{
        {101,"春节"},{115,"元宵节"},{202,"龙抬头"},{505,"端午节"},{707,"七夕"},{715,"中元节"},
        {815,"中秋节"},{909,"重阳节"},{1208,"腊八"}
    };
    static readonly Dictionary<int,string> holidays=new Dictionary<int,string>{
        {101,"元旦"},{214,"情人节"},{308,"妇女节"},{312,"植树节"},{501,"劳动节"},{504,"青年节"},
        {601,"儿童节"},{701,"建党节"},{801,"建军节"},{910,"教师节"},{1001,"国庆节"},{1225,"圣诞节"}
    };
    static bool ReadWindows(DateTime d,out int m,out int day,out bool leap){
        m=day=0;leap=false;
        if(unsupported)return false;
        try{
            if(windows==null)windows=new WinCalendar(new[]{"zh-CN"},CalendarIdentifiers.ChineseLunar,
                ClockIdentifiers.TwentyFourHour,"Asia/Shanghai");
            windows.SetDateTime(new DateTimeOffset(d.Year,d.Month,d.Day,12,0,0,TimeSpan.FromHours(8)));
            // Month is ordinal including intercalary months. The numeric string gives
            // the traditional month number with a trailing * for a leap month.
            string raw=windows.MonthAsNumericString();
            leap=raw.EndsWith("*",StringComparison.Ordinal);
            day=windows.Day;
            return int.TryParse(raw.TrimEnd('*'),NumberStyles.None,CultureInfo.InvariantCulture,out m)
                &&m>=1&&m<=12&&day>=1&&day<=30;
        }catch(Exception){
            if(windows==null)unsupported=true;
            return false;
        }
    }
    public static DateLabel Get(DateTime d){
        d=d.Date;
        DateLabel label;if(cache.TryGetValue(d,out label))return label;
        var names=new List<string>();
        int day,m;bool leap;
        label.FromWindows=ReadWindows(d,out m,out day,out leap);
        if(!label.FromWindows&&d>=fallback.MinSupportedDateTime&&d<=fallback.MaxSupportedDateTime){
            int y=fallback.GetYear(d),ordinal=fallback.GetMonth(d),extra=fallback.GetLeapMonth(y);
            leap=extra==ordinal;m=ordinal-(extra!=0&&ordinal>=extra?1:0);day=fallback.GetDayOfMonth(d);
        }
        string name;
        if(m>=1&&m<=12&&day>=1&&day<=30){
            label.Month=(leap?"闰":"")+"正二三四五六七八九十冬腊"[m-1]+"月";
            label.Day=day==1?label.Month:day==20?"二十":day==30?"三十":
                "初十廿"[(day-1)/10].ToString()+"一二三四五六七八九十"[(day-1)%10];
            if(!leap&&festivals.TryGetValue(m*100+day,out name))names.Add(name);
            if(m==12&&day>=29&&d<DateTime.MaxValue.Date&&Get(d.AddDays(1)).Day=="正月")names.Add("除夕");
        }
        if(holidays.TryGetValue(d.Month*100+d.Day,out name))names.Add(name);
        if(d.DayOfWeek==System.DayOfWeek.Sunday){
            if(d.Month==5&&d.Day>=8&&d.Day<=14)names.Add("母亲节");
            if(d.Month==6&&d.Day>=15&&d.Day<=21)names.Add("父亲节");
        }
        name=SolarTerms.ForDate(d);if(name!=null)names.Add(name);
        label.Special=string.Join("、",names);
        if(cache.Count>=3000)cache.Clear();
        cache[d]=label;return label;
    }
}

// Compute the 24 crossings of the apparent solar longitude in China Standard
// Time. The shortened VSOP87 series follows the method in Astronomical Algorithms,
// ch. 25. Year results are shared between both calendar views.
static class SolarTerms {
    static readonly string[] names="小寒 大寒 立春 雨水 惊蛰 春分 清明 谷雨 立夏 小满 芒种 夏至 小暑 大暑 立秋 处暑 白露 秋分 寒露 霜降 立冬 小雪 大雪 冬至".Split(' ');
    static readonly Dictionary<int,Dictionary<int,string>> years=new Dictionary<int,Dictionary<int,string>>();
    static readonly double[][] L={
        new double[]{175347046,0,0,3341656,4.6692568,6283.07585,34894,4.6261,12566.1517,3497,2.7441,5753.3849,3418,2.8289,3.5231,3136,3.6277,77713.7715,
            2676,4.4181,7860.4194,2343,6.1352,3930.2097,1324,.7425,11506.7698,1273,2.0371,529.691,1199,1.1096,1577.3435,990,5.233,5884.927,
            902,2.045,26.298,857,3.508,398.149,780,1.179,5223.694,753,2.533,5507.553,505,4.583,18849.228,492,4.205,775.523,
            357,2.92,.067,317,5.849,11790.629,284,1.899,796.298,271,.315,10977.079,243,.345,5486.778,206,4.806,2544.314,205,1.869,5573.143,
            202,2.458,6069.777,156,.833,213.299,132,3.411,2942.463,126,1.083,20.775,115,.645,.98,103,.636,4694.003,102,.976,15720.839,
            102,4.267,7.114,99,6.21,2146.17,98,.68,155.42,86,5.98,161000.69,85,1.30,6275.96,85,3.67,71430.7,80,1.81,17260.15,
            79,3.04,12036.46,75,1.76,5088.63,74,3.5,3154.69,74,4.68,801.82,70,.83,9437.76,62,3.98,8827.39,61,1.82,7084.90,
            57,2.78,6286.60,56,4.39,14143.5,56,3.47,6279.55,52,.19,12139.55,52,1.33,1748.02,51,.28,5856.48,49,.49,1194.45,
            41,5.37,8429.24,41,2.4,19651.05,39,6.17,10447.39,37,6.04,10213.29,37,2.57,1059.38,36,1.71,2352.87,36,1.78,6812.77,
            33,.59,17789.85,30,.44,83996.85,30,2.74,1349.87,25,3.16,4690.48},
        new double[]{628331966747,0,0,206059,2.678235,6283.07585,4303,2.6351,12566.1517,425,1.59,3.523,119,5.796,26.298,109,2.966,1577.344,
            93,2.59,18849.23,72,1.14,529.69,68,1.87,398.15,67,4.41,5507.55,59,2.89,5223.69,56,2.17,155.42,45,.4,796.30,
            36,.47,775.52,29,2.65,7.11,21,5.34,.98,19,1.85,5486.78,19,4.97,213.3,17,2.99,6275.96,16,.03,2544.31,16,1.43,2146.17,
            15,1.21,10977.08,12,2.83,1748.02,12,3.26,5088.63,12,5.27,1194.45,12,2.08,4694,11,.77,553.57,10,1.3,6286.60,10,4.24,1349.87,
            9,2.70,242.73,9,5.64,951.72,8,5.3,2352.87,6,2.65,9437.76,6,4.67,4690.48},
        new double[]{52919,0,0,8720,1.0721,6283.0758,309,.867,12566.152,27,.05,3.52,16,5.19,26.30,16,3.68,155.42,10,.76,18849.23,9,2.06,77713.77,
            7,.83,775.52,5,4.66,1577.34,4,1.03,7.11,4,3.44,5573.14,3,5.14,796.30,3,6.05,5507.55,3,1.19,242.73,3,6.12,529.69,
            3,.31,398.15,3,2.28,553.57,2,4.38,5223.69,2,3.75,.98},
        new double[]{289,5.844,6283.076,35,0,0,17,5.49,12566.15,3,5.20,155.42,1,4.72,3.52,1,5.30,18849.23,1,5.97,242.73},
        new double[]{114,3.142,0,8,4.13,6283.08,1,3.84,12566.15},new double[]{1,3.14,0}
    };
    const double rad=Math.PI/180;
    static double Longitude(double tt){
        double u=tt/365250,t=u*10,lon=0;
        for(int i=L.Length-1;i>=0;i--){
            double sum=0;var terms=L[i];
            for(int j=0;j<terms.Length;j+=3)sum+=terms[j]*Math.Cos(terms[j+1]+terms[j+2]*u);
            lon=lon*u+sum;
        }
        double node=(125.04452-1934.136261*t)*rad;
        double sun=(280.4665+36000.7698*t)*rad,moon=(218.3165+481267.8813*t)*rad;
        double nut=-17.2*Math.Sin(node)-1.32*Math.Sin(2*sun)-.23*Math.Sin(2*moon)+.21*Math.Sin(2*node);
        double r=1-.01671*Math.Cos((357.5291+35999.0503*t)*rad);
        return lon/(1e8*rad)+180+(nut-.09033-20.4898/r)/3600;
    }
    public static string ForDate(DateTime d){
        if(d.Year<1901||d.Year>2100)return null;
        Dictionary<int,string> year;
        if(!years.TryGetValue(d.Year,out year)){
            year=new Dictionary<int,string>();
            var start=new DateTime(d.Year,1,1);var epoch=new DateTime(2000,1,1,12,0,0);
            double delta=d.Year<2000?64+.67*(d.Year-2000):d.Year<2025?64+.22*(d.Year-2000):69+.45*(d.Year-2025);
            for(int i=0;i<24;i++){
                double tt=(start-epoch).TotalDays+5+i*365.2422/24;
                for(int pass=0;pass<6;pass++){
                    double err=Longitude(tt)-(285+i*15);
                    tt-=(err-360*Math.Round(err/360))/.985647;
                }
                var day=epoch.AddDays(tt).AddSeconds(8*3600-delta);
                year[day.DayOfYear]=names[i];
            }
            years[d.Year]=year;
        }
        string name;return year.TryGetValue(d.DayOfYear,out name)?name:null;
    }
}
}
