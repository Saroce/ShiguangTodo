using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shapes;
using System.Windows.Media.Effects;
using System.Collections.Generic;
using System.Globalization;
namespace Shiguang {
partial class App:Application {
    Book data;
    string Ink {get{return data.Dark?"#EDF4FF":"#162D45";}}
    string Sub {get{return data.Dark?"#B3C2D5":"#556C82";}}
    string Line {get{return data.Dark?"#344A60":"#E1E9F1";}}
    string Paper {get{return data.Dark?"#172434":"#FFFFFF";}}
    string Rail {get{return data.Dark?"#1B2B3F":"#F3F8FD";}}
    string Blue {get{return data.Dark?"#83C6FF":"#2069AA";}}
    string Pale {get{return data.Dark?"#233F5B":"#E0EEFC";}}
    const string Accent="#256BAA";
    static Dictionary<string,SolidColorBrush> colors=new Dictionary<string,SolidColorBrush>();
    static SolidColorBrush B(string hex){
        if(!colors.ContainsKey(hex)){
            var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));brush.Freeze();colors[hex]=brush;
        }
        return colors[hex];
    }
    static string Tint(string color,string alpha="20"){return "#"+alpha+color.Substring(1);}
    static Thickness M(double x,double y=0){return new Thickness(x,y,x,y);}
    static Thickness Top(double y){return new Thickness(0,y,0,0);}
    static T Add<T>(Panel p,T child,int col=0,int row=0) where T:UIElement{
        Grid.SetColumn(child,col);Grid.SetRow(child,row);p.Children.Add(child);return child;
    }
    static Grid G(params double[] columns){
        var g=new Grid();
        foreach(var n in columns)g.ColumnDefinitions.Add(new ColumnDefinition{Width=n==0?GridLength.Auto:n<0?new GridLength(-n,GridUnitType.Star):new GridLength(n)});
        return g;
    }
    static Grid Rows(params double[] rows){
        var g=new Grid();
        foreach(var n in rows)g.RowDefinitions.Add(new RowDefinition{Height=n==0?GridLength.Auto:n<0?new GridLength(-n,GridUnitType.Star):new GridLength(n)});
        return g;
    }
    static StackPanel Stack(params UIElement[] list){var p=new StackPanel();foreach(var u in list)if(u!=null)p.Children.Add(u);return p;}
    static StackPanel H(params UIElement[] list){var p=Stack(list);p.Orientation=Orientation.Horizontal;p.VerticalAlignment=VerticalAlignment.Center;return p;}
    static Grid Pair(UIElement a,UIElement b){var g=G(-1,0);Add(g,a);Add(g,b,1);return g;}
    static Border Box(UIElement child,string color="Transparent",double radius=0,double pad=0,string line=null){
        return new Border{Child=child,Background=B(color),CornerRadius=new CornerRadius(radius),Padding=new Thickness(pad),
            BorderBrush=line==null?null:B(line),BorderThickness=new Thickness(line==null?0:1)};
    }
    static Border Space(double size){return new Border{Width=size,Height=size};}
    TextBlock T(string text,double size=14,string color=null,bool bold=false){
        return new TextBlock{Text=text,Foreground=B(color??Ink),FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
    }
    TextBlock Icon(string glyph,double size=16,string color=null){
        var t=T(glyph,size,color);t.FontFamily=new FontFamily("Segoe MDL2 Assets");return t;
    }
    static Button Btn(UIElement content,Action click,string tip=null,string bg="Transparent",double px=8,double py=6){
        var b=new Button{Content=content,ToolTip=tip,Background=B(bg),Padding=M(px,py),HorizontalContentAlignment=HorizontalAlignment.Center,Focusable=true};
        if(click!=null)b.Click+=delegate{click();};return b;
    }
    Button I(string code,Action click,string tip,string color=null){return Btn(Icon(code,15,color??Sub),click,tip);}
    Button Primary(string text,Action click){return Btn(T(text,14,"#FFFFFF",true),click,null,Accent,16,9);}
    Button Small(string text,Action click,bool on=false){return Btn(T(text,13,on?Blue:Sub,on),click,null,on?Pale:"Transparent",10,5);}
    static Ellipse Dot(string color,double size=9){return new Ellipse{Fill=B(color),Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center};}
    FrameworkElement EmptyView(string glyph,string title,string detail,string action,Action click){
        var icon=Box(Icon(glyph,26,Blue),Pale,17,15);
        var panel=Stack(icon,Space(16),T(title,18,Ink,true),Space(6),WrapText(detail,14,Sub),
            Space(17),Small(action,click,true));
        foreach(FrameworkElement child in panel.Children)child.HorizontalAlignment=HorizontalAlignment.Center;
        panel.VerticalAlignment=VerticalAlignment.Center;panel.Margin=M(12,10);
        return panel;
    }
    Border Rule(){return new Border{Height=1,Background=B(Line),Margin=M(0,8)};}
    ScrollViewer Scroll(UIElement child){return new ScrollViewer{Content=child,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,PanningMode=PanningMode.VerticalOnly};}
    Grid Bar(double value,string color,double height=7){
        var g=G();g.Height=height;g.VerticalAlignment=VerticalAlignment.Center;
        var v=Math.Max(0,Math.Min(1,value));
        Add(g,Box(null,Line,height));
        var grid=G(-Math.Max(v,.0001),-Math.Max(.0001,1-v));
        if(v>0)Add(grid,Box(null,color,height));Add(g,grid);return g;
    }
    static string Clock(long seconds){
        return (seconds>=3600?(seconds/3600).ToString("00")+":":"")+(seconds/60%60).ToString("00")+":"+(seconds%60).ToString("00");
    }
    static string HM(int minute){return (minute/60).ToString("00")+":"+(minute%60).ToString("00");}
    static string PlanTime(Entry e){
        if(e.Inbox)return "未排期";
        if(e.Start<0)return "全天";
        if(e.Estimate<=0)return HM(e.Start);
        int end=e.Start+e.Estimate;
        return HM(e.Start)+" – "+(end>1440?"次日 "+HM(end-1440):HM(end));
    }
    static bool ActualRange(Entry e,out DateTime start,out DateTime end){
        start=end=DateTime.MinValue;
        return e.Status==2&&DateTime.TryParseExact(e.StartedAt,"s",CultureInfo.InvariantCulture,DateTimeStyles.None,out start)
            &&DateTime.TryParseExact(e.DoneAt,"s",CultureInfo.InvariantCulture,DateTimeStyles.None,out end);
    }
    static DateTime TimerStart(Entry e){
        return new DateTime(e.Running,DateTimeKind.Utc).ToLocalTime();
    }
    static DateTime? TimerDeadline(Entry e){
        long ticks=e.DeadlineUtc();
        return ticks==long.MaxValue?(DateTime?)null:new DateTime(ticks,DateTimeKind.Utc).ToLocalTime();
    }
    static string EndTime(DateTime start,DateTime end,string format="HH:mm"){
        var day=end.Date==start.Date?"":end.Date==start.Date.AddDays(1)?"次日 ":end.ToString("M/d ");
        return day+end.ToString(format);
    }
    static string TaskTime(Entry e){
        DateTime start,end;
        if(!ActualRange(e,out start,out end))return PlanTime(e);
        var format=start.ToString("yyyyMMddHHmm")==end.ToString("yyyyMMddHHmm")?"HH:mm:ss":"HH:mm";
        return "实际 "+start.ToString(format)+" – "+EndTime(start,end,format);
    }
    static string TimeTip(Entry e){
        DateTime start,end;
        string plan="计划时间  "+PlanTime(e)+" · 预计 "+e.Estimate+" 分钟";
        if(e.Running!=0){
            var deadline=TimerDeadline(e);
            return "实际开始  "+TimerStart(e).ToString("yyyy-MM-dd HH:mm:ss")+"\n"+
                (deadline.HasValue?"预计结束  "+deadline.Value.ToString("yyyy-MM-dd HH:mm:ss")+" · "+TimerModes[e.TimerMode]:"请手动完成")+
                (e.Pomodoro==null?"":"\n番茄钟 · 起止时间含休息，实际用时只计专注")+"\n"+plan;
        }
        return !ActualRange(e,out start,out end)?plan:
            "实际开始  "+start.ToString("yyyy-MM-dd HH:mm:ss")+"\n实际结束  "+end.ToString("yyyy-MM-dd HH:mm:ss")+
            "\n累计用时  "+SpanText(e.Logged)+"\n"+plan;
    }
    static string SpanText(long s){
        if(s<60)return s+"秒";
        return (s>=3600?(s/3600)+"小时":"")+(s/60%60>0?(s/60%60)+"分":"");
    }
    static string Pct(int n,int total){return total==0?"—":Math.Round(100.0*n/total)+"%";}
    Border Logo(){
        var g=G();g.Width=g.Height=34;
        Add(g,new Path{Data=Geometry.Parse("M 10,13 L 15,18 24,8"),Stroke=Brushes.White,StrokeThickness=3});
        Add(g,new Path{Data=Geometry.Parse("M0,24 Q7,19 16,24 Q25,28 34,22 L34,25 Q24,32 15,27 Q7,23 0,27Z"),Fill=B("#B6E5FF")});
        return Box(g,Accent,9);
    }
    // Small vector landscape, kept inside the navigation rail.
    FrameworkElement Coast(){
        var c=new Canvas{Width=200,Height=165,ClipToBounds=true};
        string[] paths={"M0 42 L22 34 30 37 57 25 82 38 98 36 144 60 184 63 200 60 V102 H0Z",
        "M0 47 L18 60 42 52 75 73 112 62 135 71 157 64 200 74 V106 H0Z",
        "M0 61 L24 68 42 82 56 79 91 90 127 87 162 75 200 81 V107 H0Z"};
        for(int i=0;i<3;i++)Add(c,new Path{Data=Geometry.Parse(paths[i]),Fill=new LinearGradientBrush(B(new[]{"#3859A6DD","#5459A6DD","#8759A6DD"}[i]).Color,Colors.Transparent,90)});
        Add(c,new Path{Data=Geometry.Parse("M 0,103 H200 V165 H0 Z"),Fill=new LinearGradientBrush(B("#315BADDE").Color,Colors.Transparent,90)});
        Add(c,new Path{Data=Geometry.Parse("M132,119 L146,87 146,119Z M148,97 L154,119 148,119Z"),Fill=Brushes.White,Stroke=B("#9CC9EB"),StrokeThickness=.6});
        Add(c,new Path{Data=Geometry.Parse("M129,121 H157 L153,125 H134Z M112,129 H170 L143,130Z"),Fill=B("#427AA2")});
        return new Viewbox{Child=c,Stretch=Stretch.Uniform};
    }
    static void StyleWindow(Window w){
        w.FontFamily=new FontFamily("Microsoft YaHei UI");w.FontSize=14;
        w.Language=System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN");
        w.UseLayoutRounding=true;TextOptions.SetTextFormattingMode(w,TextFormattingMode.Display);
    }
    bool? darkResources;
    string Danger {get{return data.Dark?"#FF979A":"#BE3845";}}
    string Soft {get{return data.Dark?"#1D3046":"#F5F9FE";}}
    void ApplyTheme(){
        if(darkResources==data.Dark)return;
        Resources["FormInk"]=B(Ink);Resources["FormMuted"]=B(Sub);
        Resources["FormLine"]=B(data.Dark?"#425A72":"#D3E0ED");Resources["FormBlue"]=B(Blue);
        Resources["FormFill"]=B(data.Dark?"#1D3046":"#F7FAFE");Resources["FormPaper"]=B(Paper);
        Resources["ThemeLine"]=B(Line);Resources["ThemePale"]=B(Pale);Resources["ThemeBlue"]=B(Blue);
        Resources["ThemeScroll"]=B(data.Dark?"#536D87":"#B9CADA");
        Resources["ThemeHover"]=B(data.Dark?"#304861":"#EBF4FD");
        if(!darkResources.HasValue){
            Resources[typeof(TextBox)]=FindResource("TaskInput");
            Resources[typeof(ComboBox)]=FindResource("TaskCombo");
            Resources[typeof(DatePicker)]=FindResource("TaskDate");
        }
        darkResources=data.Dark;
        if(main!=null)Native.TitleTheme(main,data.Dark);
    }
    static readonly string[] Week={"一","二","三","四","五","六","日"};
    static readonly string[] States={"未开始","进行中","已完成","已取消"};
}
}
