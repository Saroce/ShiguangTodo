using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
namespace Shiguang {
partial class App {
    WeakReference statisticsViewport;
    int insightPage,heatYear;
    DateTime insightDate,reviewWeek;

    FrameworkElement Stats(DateTime a,DateTime b){
        var scroll=Scroll(StatsBody(a,b,DateTime.Now));
        statisticsViewport=new WeakReference(scroll);
        return scroll;
    }
    // Leave the date pickers, category controls and other windows untouched.
    void RefreshStatistics(bool toTop=false){
        var scroll=statisticsViewport==null?null:statisticsViewport.Target as ScrollViewer;
        if(page!=2||scroll==null)return;
        DateTime a,b;Range(period,out a,out b);
        double offset=toTop?0:scroll.VerticalOffset;
        scroll.Content=StatsBody(a,b,DateTime.Now);
        scroll.ScrollToVerticalOffset(offset);
    }
    FrameworkElement StatsBody(DateTime a,DateTime b,DateTime now){
        var anchor=period==3?b.Date:selected.Date;
        if(anchor!=insightDate||heatYear==0){
            insightDate=anchor;heatYear=anchor.Year;reviewWeek=Book.Monday(anchor);
        }
        var r=new Report(data,a,b,filter,now);
        var cats=data.Categories.Where(c=>filter==null||filter==c.Id).ToList();
        var row=G(-1,-1,-1,-1);
        var names=new[]{"实际投入","计划时间","已完成","完成率"};
        var vals=new[]{SpanText(r.Total),SpanText(60L*r.Planned),r.Done+" / "+r.Count,Pct(r.Done,r.Count)};
        var icons=new[]{"\uE916","\uE787","\uE73E","\uE9D2"};
        for(int i=0;i<4;i++){
            var number=T(vals[i],27,i==0?Blue:Ink,true);
            var metric=H(Icon(icons[i],14,i==0?Blue:Sub),Space(7),T(names[i],13,Sub));
            var pad=Box(Stack(metric,Space(5),new Viewbox{Height=38,StretchDirection=StretchDirection.DownOnly,
                HorizontalAlignment=HorizontalAlignment.Left,Child=number}),i==0?Pale:Soft,12);
            pad.Padding=M(15,13);pad.Margin=new Thickness(i==0?0:5,0,i==3?0:5,0);Add(row,pad,i);
        }
        var tabs=H();
        var labels=new[]{"概览","计划对比","每周复盘","年度投入"};
        for(int i=0;i<labels.Length;i++){
            int target=i;
            Add(tabs,Small(labels[i],()=>{insightPage=target;RefreshStatistics(true);},insightPage==i));
            Add(tabs,Space(3));
        }
        var streak=StreakLabel(now.Date);
        var body=Stack(row,Space(18),Pair(tabs,streak),Space(14));
        if(insightPage==1)Add(body,ComparePlans(r,cats));
        else if(insightPage==2)Add(body,WeeklyReview(cats,now));
        else if(insightPage==3)Add(body,AnnualHeatmap(now));
        else Add(body,StatsOverview(r,cats));
        Add(body,Space(12));return body;
    }
    FrameworkElement StatsOverview(Report r,List<Category> cats){
        int days=r.Daily.Count;
        var charts=G(-1.1,14,-1);
        var left=Rows(0,-1);var right=Rows(0,-1);
        var bars=G(50,-1);bars.Margin=Top(15);
        int step=days>90?30:days>31?7:1;
        var series=r.Daily.OrderBy(p=>p.Key,StringComparer.Ordinal).ToList();
        var buckets=Enumerable.Range(0,(days+step-1)/step).Select(i=>series.GetRange(i*step,Math.Min(step,days-i*step))).ToList();
        var top=Math.Max(1,Math.Ceiling(buckets.Max(g=>g.Sum(v=>v.Value.Values.Sum()))/3600.0));
        top=top>2?Math.Ceiling(top/4)*4:top;
        var axis=G();axis.Height=182;
        var lines=G();lines.Height=164;lines.Margin=new Thickness(0,0,0,18);
        for(int i=0;i<=4;i++){
            var label=T(SpanText((long)top*(4-i)*900),11,Sub);
            label.VerticalAlignment=VerticalAlignment.Top;label.Margin=Top(Math.Max(0,i*40-7));Add(axis,label);
            var line=Box(null,Line);line.Height=1;line.VerticalAlignment=VerticalAlignment.Top;line.Margin=Top(i*40);Add(lines,line);
        }
        Add(bars,axis);Add(bars,lines,1);
        var columns=new System.Windows.Controls.Primitives.UniformGrid{Columns=buckets.Count,Rows=1};columns.Height=182;
        // Date labels may span several narrow bars in the month or custom view.
        var labels=new Canvas{Height=22,IsHitTestVisible=false,VerticalAlignment=VerticalAlignment.Bottom};
        var plot=Rows(160,22);plot.Height=182;
        Add(plot,columns);Grid.SetRowSpan(columns,2);Add(plot,labels,0,1);
        double gap=buckets.Count>15?1:3;
        for(int i=0;i<buckets.Count;i++){
            var group=buckets[i];var date=Book.Date(group.First().Key);var last=Book.Date(group.Last().Key);
            var segments=Stack();segments.VerticalAlignment=VerticalAlignment.Bottom;
            string tip=date.ToString("M月d日")+(step==1?"":" – "+last.ToString("M月d日"));
            foreach(var c in cats.AsEnumerable().Reverse()){
                long value=group.Sum(p=>p.Value.ContainsKey(c.Id)?p.Value[c.Id]:0L);
                if(value==0)continue;
                tip+="\n"+c.Name+"   "+SpanText(value);
                var seg=Box(null,c.Color);seg.Height=160*value/(top*3600);seg.MaxWidth=40;seg.Margin=M(gap);
                double radius=Math.Min(buckets.Count>15?2:4,seg.Height/2);
                if(segments.Children.Count==0)seg.CornerRadius=new CornerRadius(radius,radius,0,0);
                Add(segments,seg);
            }
            string caption=days==7?"周"+Week[((int)date.DayOfWeek+6)%7]:days==1?"当日":date.ToString(step==1?"d日":"M/d");
            var tick=T(caption,11,Sub);Canvas.SetTop(tick,4);Add(labels,tick);
            var col=Rows(160,22);Add(col,segments);
            var btn=Btn(col,()=>{selected=date;page=1;view=step==1?0:step==7?1:2;Refresh();},tip,"Transparent",0,0);
            btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;Add(columns,btn);
        }
        labels.SizeChanged+=delegate{
            double width=labels.ActualWidth;
            int stride=Math.Max(1,(int)Math.Ceiling(buckets.Count*(step==1?34:44)/Math.Max(1,width)));
            for(int i=0;i<buckets.Count;i++){
                var tick=(TextBlock)labels.Children[i];
                tick.Visibility=i%stride==0?Visibility.Visible:Visibility.Hidden;
                double x=(i+.5)*width/buckets.Count-tick.DesiredSize.Width/2;
                Canvas.SetLeft(tick,Math.Max(0,Math.Min(x,width-tick.DesiredSize.Width)));
            }
        };
        Add(bars,plot,1);
        Add(left,T(step==1?"每日投入":"每 "+step+" 天投入",17,Ink,true));
        Add(left,bars,0,1);Add(charts,Box(left,Paper,12,15,Line));
        Add(right,T("分类占比",17,Ink,true));
        var dist=G(-1,14,-1.15);dist.Margin=Top(10);
        var ring=G();ring.Width=ring.Height=168;
        Add(ring,new System.Windows.Shapes.Ellipse{Stroke=B(Line),StrokeThickness=30});
        var largest=cats.OrderByDescending(c=>r.ByCat(c.Id)).FirstOrDefault();
        string topName=largest==null||r.Total==0?"总投入":largest.Name;
        string topValue=r.Total==0?"—":Math.Round(100.0*r.ByCat(largest.Id)/r.Total)+"%";
        var leader=T(topName,14,Sub);leader.MaxWidth=96;leader.ToolTip=topName;
        var center=Stack(T(topValue,26,Ink,true),leader);
        foreach(FrameworkElement t in center.Children)t.HorizontalAlignment=HorizontalAlignment.Center;
        center.VerticalAlignment=VerticalAlignment.Center;Add(ring,center);
        var legend=Stack();legend.VerticalAlignment=VerticalAlignment.Center;
        double angle=-Math.PI/2;
        foreach(var c in cats){
            var value=r.ByCat(c.Id);double share=r.Total==0?0:(double)value/r.Total;
            if(share>0){
                double stop=angle+share*2*Math.PI;
                Func<double,Point> pt=x=>new Point(84+69*Math.Cos(x),84+69*Math.Sin(x));
                var fig=new PathFigure{StartPoint=pt(angle+.006)};
                fig.Segments.Add(new ArcSegment(pt(stop-.006),new Size(69,69),0,share>.5,SweepDirection.Clockwise,true));
                var arc=new System.Windows.Shapes.Path{Stroke=B(c.Color),StrokeThickness=30,Data=new PathGeometry(new[]{fig}),ToolTip=c.Name+" · "+SpanText(value)};
                if(share<.002)arc.Visibility=Visibility.Hidden;
                Add(ring,arc);angle=stop;
            }
            var line=G(17,-1);
            Add(line,Dot(c.Color,9));
            Add(line,Pair(T(c.Name,13,Ink,true),T(Math.Round(100*share)+"%",13,Sub)),1);
            var length=T(SpanText(value),12,Sub);length.Margin=new Thickness(17,2,0,0);
            var item=Btn(Stack(line,length),()=>{filter=filter==c.Id?null:c.Id;Refresh();},c.Name+" · "+SpanText(value),"Transparent",3,6);
            item.HorizontalContentAlignment=HorizontalAlignment.Stretch;Add(legend,item);
        }
        Add(dist,new Viewbox{Child=ring,MaxHeight=182});var legends=Scroll(legend);legends.MaxHeight=195;legends.VerticalAlignment=VerticalAlignment.Center;
        Add(dist,legends,2);Add(right,dist,0,1);Add(charts,Box(right,Paper,12,15,Line),2);
        var goals=Stack(Pair(T("目标进度",17,Ink,true),T("按周目标与所选天数折算",12,Sub)),Space(10));
        foreach(var c in cats){
            double goal=c.Goal*60.0*days/7;long value=r.ByCat(c.Id);
            var line=G(150,-1,0);line.Margin=M(2,8);
            var name=T(c.Name,13);name.MaxWidth=120;name.ToolTip=c.Name;
            Add(line,H(Dot(c.Color),Space(8),name));Add(line,Bar(goal==0?0:value/goal,c.Color,8),1);
            var text=T(SpanText(value)+" / "+(goal==0?"未设置":SpanText((long)goal)),13,Sub);
            text.MinWidth=178;text.Margin=new Thickness(16,0,0,0);text.TextAlignment=TextAlignment.Right;Add(line,text,2);Add(goals,line);
        }
        UIElement overview=charts;
        if(r.Total==0){
            var hint=Stack(T("这段时间还没有用时记录",18,Ink,true),Space(8),
                T("在任务旁点击开始计时，或在编辑任务时补录实际用时。",14,Sub));
            overview=Box(Pair(hint,Small("查看当日计划  ›",()=>{page=1;view=0;Refresh();},true)),Paper,12,23,Line);
        }
        return Stack(overview,Space(14),Box(goals,Paper,12,16,Line),Space(12));
    }
    static string Cell(string s){
        if(s==null)s="";
        if(s.TrimStart().Length>0&&"=+-@".Contains(s.TrimStart()[0]))s="'"+s;
        return "\""+s.Replace("\"","\"\"")+"\"";
    }
    void Export(){
        DateTime a,b;Range(period,out a,out b);
        var dlg=new SaveFileDialog{FileName="拾光_"+Book.Key(a)+"_"+Book.Key(b)+".csv",Filter="CSV 表格|*.csv"};
        if(dlg.ShowDialog(main)!=true)return;
        try{File.WriteAllLines(dlg.FileName,ExportRows(a,b,DateTime.Now),new UTF8Encoding(true));}
        catch(Exception e){Notice("导出失败","请检查文件是否正在使用，或换个目录重试。",e.Message);}
    }
    IEnumerable<string> ExportRows(DateTime a,DateTime b,DateTime now){
        yield return "记录类型,日期,任务,分类,状态,计划分钟,实际秒数,完成时间,初始计划日,备注,任务ID,计入计划统计";
        var start=Book.Key(a);var end=Book.Key(b);
        Func<string,bool> within=key=>String.CompareOrdinal(key,start)>=0&&String.CompareOrdinal(key,end)<=0;
        foreach(var task in data.Items.Where(t=>filter==null||filter==t.Cat)){
            var e=task.Snapshot(now);
            bool plan=!e.Inbox&&within(e.Day);
            if(!plan&&!e.Seconds.Keys.Any(within))continue;
            string common=Cell(e.Title)+","+Cell(data.Cat(e.Cat).Name)+","+States[e.Status]+",";
            if(plan)yield return "计划,"+e.Day+","+common+e.Estimate+",,"+Cell(task.DoneAt)+","+Cell(e.Original)+","+Cell(e.Note)+","+Cell(e.Id)+","+(e.Status==3?"否":"是");
            foreach(var pair in e.Seconds.Where(p=>within(p.Key)))
                yield return "用时,"+pair.Key+","+common+","+pair.Value+",,,,"+Cell(e.Id)+",否";
        }
    }
    FrameworkElement SettingRow(string glyph,string label,FrameworkElement control,Action click=null){
        var name=H(Icon(glyph,16,Blue),Space(10),T(label,14,Ink));
        var row=Pair(name,control);
        string fill=Soft;
        if(click==null){
            var group=Box(row,fill,9);group.Padding=M(13,7);group.MinHeight=50;return group;
        }
        var button=Btn(row,click,label,fill,13,7);
        button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.MinHeight=50;
        System.Windows.Automation.AutomationProperties.SetName(button,label+"，"+control.Tag);
        return button;
    }
    FrameworkElement SettingSwitch(string glyph,string label,bool on,Action click){
        var thumb=Dot("#FFFFFF",16);
        thumb.HorizontalAlignment=on?HorizontalAlignment.Right:HorizontalAlignment.Left;
        var track=Box(thumb,on?Accent:(data.Dark?"#52667D":"#9EADC0"),12,3);
        track.Width=40;track.Height=22;
        var state=H(T(on?"开":"关",12,on?Blue:Sub),Space(6),track);
        state.Tag=on?"已开启":"已关闭";
        return SettingRow(glyph,label,state,click);
    }
    ScrollViewer settingsScroll;
    FrameworkElement Settings(){
        var actions=H(Primary("显示月历和便签",Reveal),Space(8),Small("贴回桌面",DockPair,true),Space(8),Small("重置位置",()=>{
            foreach(var k in widgets.Keys.ToArray()){
                var w=widgets[k];var p=data.Windows[k];var d=DefaultPlace(k);
                p.Mode=0;p.Locked=false;w.Topmost=false;p.X=d.X;p.Y=d.Y;p.W=d.W;p.H=d.H;
                if(w.IsVisible)Native.Raise(w,p);
            }
            Reveal();
        }));
        var style=Stack(Pair(T("桌面与外观",18,Ink,true),actions),Space(8),
            WrapText("拖动标题可移到副屏。贴回桌面时，月历与便签回到主屏，计划中心自动收起。",13,Sub),Space(15));
        var slider=new Slider{Minimum=.55,Maximum=1,Value=data.Glass,Width=104,TickFrequency=.05,IsSnapToTickEnabled=true,
            IsMoveToPointEnabled=true,Foreground=B(Blue),Background=B(data.Dark?"#486078":"#D1DFEF"),Template=(ControlTemplate)FindResource("OpacitySlider")};
        System.Windows.Automation.AutomationProperties.SetName(slider,"组件背景不透明度");
        var percent=T(data.Glass.ToString("0%"),13,Blue,true);percent.Width=43;percent.TextAlignment=TextAlignment.Right;
        slider.ValueChanged+=delegate{data.Glass=slider.Value;percent.Text=data.Glass.ToString("0%");foreach(var v in widgets)if(v.Value.IsVisible)PaintWidget(v.Key,v.Value);saveTimer.Stop();saveTimer.Start();};
        var opacity=SettingRow("\uE790","不透明度",H(slider,percent));
        var dark=SettingSwitch("\uE708","深色外观",data.Dark,()=>{data.Dark=!data.Dark;Changed();});
        var fold=SettingSwitch("\uE73E","折叠完成和取消的任务",data.Fold,()=>{data.Fold=!data.Fold;Changed();});
        const string run=@"Software\Microsoft\Windows\CurrentVersion\Run";
        bool enabled=false,available=true;
        try{enabled=Registry.GetValue(@"HKEY_CURRENT_USER\"+run,"ShiguangTodo",null)!=null;}
        catch(System.Security.SecurityException){available=false;}
        catch(UnauthorizedAccessException){available=false;}
        var login=!available?SettingRow("\uE7E8","登录后自动启动",T("权限受限",12,Sub)):SettingSwitch("\uE7E8","登录后自动启动",enabled,()=>{
            try{using(var reg=Registry.CurrentUser.CreateSubKey(run)){
                if(enabled)reg.DeleteValue("ShiguangTodo",false);else reg.SetValue("ShiguangTodo","\""+typeof(App).Assembly.Location+"\"");
            }Refresh();}catch(Exception ex){Notice("无法更改启动设置","请检查当前账户的权限。",ex.Message);}
        });
        Add(style,Two(opacity,dark));Add(style,Space(10));Add(style,Two(fold,login));
        var finish=SettingSwitch("\uE91C","计时结束弹窗",data.NotifyFinish,()=>{data.NotifyFinish=!data.NotifyFinish;Changed();});
        var audio=SettingSwitch("\uE767","计时结束提示音",data.SoundFinish,()=>{data.SoundFinish=!data.SoundFinish;Changed();});
        var carry=SettingSwitch("\uE823","首次打开时提醒昨日待办",data.CarryPrompt,()=>{data.CarryPrompt=!data.CarryPrompt;Changed();});
        var timers=Stack(T("专注与提醒",18,Ink,true),Space(15),PomodoroSetting(),Space(15),
            TimerModeSetting(),Space(15),Two(finish,audio),Space(10),carry);
        var keys=Stack(T("快捷键",18,Ink,true),Space(14),HotkeySetting(),Space(10),
            Two(SettingRow("\uE710","新建任务或习惯",T("Ctrl + N",13,Sub,true)),
                SettingRow("\uE7A7","撤销上一步",T("Ctrl + Z",13,Sub,true))));
        var cats=Stack(Pair(T("便签分类与每周目标",18,Ink,true),Small("＋ 新建分类",()=>CategoryForm(null),true)),Space(9));
        var tiles=new List<FrameworkElement>();
        foreach(var c in data.Categories){
            var title=T(c.Name,14,Ink,true);title.ToolTip=c.Name;
            var desc=G(20,-1);
            Add(desc,Dot(c.Color,10));Add(desc,Stack(title,T(c.Goal>0?"每周 "+SpanText(c.Goal*60L):"未设目标",12,Sub)),1);
            bool pinned=data.Pins.Contains(c.Id);
            var tile=Box(Pair(desc,H(Small(pinned?"收起便签":"贴到桌面",()=>{if(data.Pins.Contains(c.Id)){HideWidget(c.Id);Refresh();}else Pin(c.Id);},pinned),Space(5),Small("编辑",()=>CategoryForm(c),true))),Paper,9,0,Line);
            tile.Padding=new Thickness(13,9,10,9);tile.Margin=M(0,4);tiles.Add(tile);
        }
        for(int i=0;i<tiles.Count;i+=2)Add(cats,Two(tiles[i],i+1<tiles.Count?tiles[i+1]:Space(1)));
        var path=T(root,13,Sub);path.TextWrapping=TextWrapping.Wrap;
        var backup=Primary("备份数据库",()=>{
            var save=new SaveFileDialog{Filter="SQLite 备份|*.db",FileName="拾光-"+Book.Key(DateTime.Today)+".db"};
            if(save.ShowDialog(main)==true)try{Database.Export(data,save.FileName);}catch(Exception e){Notice("备份失败","请选择其他文件名或保存位置。",e.Message);}
        });
        var storage=Stack(Pair(T("本地数据与备份",18,Ink,true),H(backup,Space(9),Small("备份与恢复",BackupManager,true))),Space(14),
            MobileSyncRow(),Space(12),
            Box(Pair(path,Small("打开目录",()=>{try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(root){UseShellExecute=true});}catch(Exception ex){Notice("无法打开目录","请检查数据目录是否可用。",ex.Message);}})),Soft,8,9),Space(12),
            Pair(WrapText("迁移任务、计时、设置和每日备份。保留原文件，校验通过后切换。",13,Sub),Small("更改目录并迁移",ChangeFolder)));
        var panel=Stack();var links=H();links.Margin=M(0,12);
        var areas=new[]{style,timers,keys,cats,storage};
        string[] names={"桌面与外观","专注与提醒","快捷键","分类与目标","数据与备份"};
        var scroll=Scroll(panel);
        for(int i=0;i<areas.Length;i++){
            var card=Box(areas[i],Paper,14,18,Line);
            Add(panel,card);Add(panel,Space(15));
            Add(links,Small(names[i],()=>scroll.ScrollToVerticalOffset(card.TranslatePoint(new Point(),panel).Y)));
            if(i<areas.Length-1)Add(links,T(" · ",12,Sub));
        }
        var exit=Small("退出拾光",Quit);exit.HorizontalAlignment=HorizontalAlignment.Right;
        Add(panel,exit);
        var view=Rows(0,-1);Add(view,links);Add(view,scroll,0,1);
        if(settingsScroll!=null)scroll.ScrollToVerticalOffset(settingsScroll.VerticalOffset);
        settingsScroll=scroll;return view;
    }
}
}
