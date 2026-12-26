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
        var vals=new[]{SpanText(r.Total),SpanText(60L*r.Planned),r.Done+"/"+r.Count,Pct(r.Done,r.Count)};
        for(int i=0;i<4;i++){
            var number=T(vals[i],29,Ink,true);
            var pad=Box(Stack(T(names[i],14,Sub),Space(4),new Viewbox{Height=42,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Left,Child=number}));
            pad.Padding=M(16,8);pad.BorderBrush=B(Line);pad.BorderThickness=new Thickness(i==0?0:1,0,0,0);Add(row,pad,i);
        }
        var tabs=H();
        var labels=new[]{"概览","计划对比","每周复盘","年度投入"};
        for(int i=0;i<labels.Length;i++){
            int target=i;
            Add(tabs,Small(labels[i],()=>{insightPage=target;RefreshStatistics(true);},insightPage==i));
            Add(tabs,Space(3));
        }
        var streak=StreakLabel(now.Date);
        var body=Stack(row,Space(10),Pair(tabs,streak),Space(12));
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
        var bars=G(36,-1);bars.Margin=Top(15);
        int step=days>90?30:days>31?7:1;
        var series=r.Daily.OrderBy(p=>p.Key,StringComparer.Ordinal).ToList();
        var buckets=Enumerable.Range(0,(days+step-1)/step).Select(i=>series.GetRange(i*step,Math.Min(step,days-i*step))).ToList();
        var top=Math.Max(1,Math.Ceiling(buckets.Max(g=>g.Sum(v=>v.Value.Values.Sum()))/3600.0));
        top=top>4?Math.Ceiling(top/4)*4:top;
        var axis=G();axis.Height=182;
        var lines=G();lines.Height=164;lines.Margin=new Thickness(0,0,0,18);
        for(int i=0;i<=4;i++){
            var label=T((top*(4-i)/4).ToString("0.##")+"h",11,Sub);label.VerticalAlignment=VerticalAlignment.Top;label.Margin=Top(Math.Max(0,i*40-7));Add(axis,label);
            var line=Box(null,Line);line.Height=1;line.VerticalAlignment=VerticalAlignment.Top;line.Margin=Top(i*40);Add(lines,line);
        }
        Add(bars,axis);Add(bars,lines,1);
        var columns=new System.Windows.Controls.Primitives.UniformGrid{Columns=buckets.Count,Rows=1};columns.Height=182;
        for(int i=0;i<buckets.Count;i++){
            var group=buckets[i];var date=Book.Date(group.First().Key);var last=Book.Date(group.Last().Key);
            var segments=Stack();segments.VerticalAlignment=VerticalAlignment.Bottom;
            string tip=date.ToString("M月d日")+(step==1?"":" – "+last.ToString("M月d日"));
            foreach(var c in cats.AsEnumerable().Reverse()){
                long value=group.Sum(p=>p.Value.ContainsKey(c.Id)?p.Value[c.Id]:0L);
                if(value==0)continue;
                tip+="\n"+c.Name+"   "+SpanText(value);
                var seg=Box(null,c.Color);seg.Height=160*value/(top*3600);seg.MaxWidth=48;seg.Margin=M(1);Add(segments,seg);
            }
            string caption=days==7?"周"+Week[((int)date.DayOfWeek+6)%7]:days==1?"当日":date.ToString(step==1?"d日":"M/d");
            if(buckets.Count>9&&i%((buckets.Count+6)/7)!=0)caption="";
            var txt=T(caption,11,Sub);txt.HorizontalAlignment=HorizontalAlignment.Center;
            var col=Rows(160,22);Add(col,segments);Add(col,txt,0,1);
            var btn=Btn(col,()=>{selected=date;page=1;view=step==1?0:step==7?1:2;Refresh();},tip,"Transparent",1,0);
            btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;Add(columns,btn);
        }
        Add(bars,columns,1);
        Add(left,T(step==1?"每日投入":"每 "+step+" 天投入",17,Ink,true));
        Add(left,bars,0,1);Add(charts,Box(left,Paper,12,15,Line));
        Add(right,T("分类占比",17,Ink,true));
        var dist=G(-1.05,9,-1);dist.Margin=Top(10);
        var ring=G();ring.Width=ring.Height=168;
        Add(ring,new System.Windows.Shapes.Ellipse{Stroke=B(Line),StrokeThickness=30});
        var center=Stack(T(Hours(r.Total),22,Ink,true),T("总投入",13,Sub));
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
            var line=G(17,-1,0);
            Add(line,Dot(c.Color,10));Add(line,T(" "+c.Name,13),1);Add(line,T(Hours(value)+"   "+Math.Round(100*share)+"%",12,Sub),2);
            var item=Btn(line,()=>{filter=filter==c.Id?null:c.Id;Refresh();},c.Name+" · "+SpanText(value),"Transparent",1,6);
            item.HorizontalContentAlignment=HorizontalAlignment.Stretch;Add(legend,item);
        }
        Add(dist,new Viewbox{Child=ring,MaxHeight=182});var legends=Scroll(legend);legends.MaxHeight=195;legends.VerticalAlignment=VerticalAlignment.Center;
        Add(dist,legends,2);Add(right,dist,0,1);Add(charts,Box(right,Paper,12,15,Line),2);
        var goals=Stack(Pair(T("目标进度",17,Ink,true),T("按周目标与所选天数折算",12,Sub)),Space(10));
        foreach(var c in cats){
            double goal=c.Goal*60.0*days/7;long value=r.ByCat(c.Id);
            var line=G(110,-1,140);line.Margin=M(2,7);
            Add(line,H(Dot(c.Color),Space(8),T(c.Name,13)));Add(line,Bar(goal==0?0:value/goal,c.Color,10),1);
            var text=T(Hours(value)+" / "+(goal==0?"未设置":Hours((long)goal)),13,Sub);text.HorizontalAlignment=HorizontalAlignment.Right;Add(line,text,2);Add(goals,line);
        }
        var body=Stack(charts,Space(14),Box(goals,Paper,12,16,Line),Space(12));
        if(r.Total==0)Add(body,T("还没有用时记录。点击便签中的播放按钮开始计时，或在编辑任务时补录分钟数。",13,Sub));
        return body;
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
            bool plan=within(e.Day);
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
        string fill=data.Dark?"#203348":"#F4F8FD";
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
    FrameworkElement Settings(){
        var actions=H(Primary("显示月历和便签",Reveal),Space(8),Small("贴回桌面",DockPair,true),Space(8),Small("重置位置",()=>{
            foreach(var k in widgets.Keys.ToArray()){
                var w=widgets[k];var p=data.Windows[k];var d=DefaultPlace(k);
                p.Mode=0;p.Locked=false;w.Topmost=false;p.X=d.X;p.Y=d.Y;p.W=d.W;p.H=d.H;
                if(w.IsVisible)Native.Raise(w,p);
            }
            Reveal();
        },true));
        var style=Stack(Pair(T("桌面组件",18,Ink,true),actions),Space(6),
            T("拖动标题可移到副屏。贴回桌面时，月历与便签会回到主屏，计划中心会自动收起。",13,Sub),Space(16));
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
        Add(style,Space(10));Add(style,Two(finish,audio));Add(style,Space(10));Add(style,carry);
        var cats=Stack(Pair(T("便签分类与每周目标",18,Ink,true),Small("＋ 新建分类",()=>CategoryForm(null),true)),Space(9));
        var tiles=new List<FrameworkElement>();
        foreach(var c in data.Categories){
            var title=T(c.Name,14,Ink,true);title.ToolTip=c.Name;
            var desc=G(20,-1);
            Add(desc,Dot(c.Color,10));Add(desc,Stack(title,T(c.Goal>0?"每周 "+Hours(c.Goal*60L):"未设目标",12,Sub)),1);
            bool pinned=data.Pins.Contains(c.Id);
            var tile=Box(Pair(desc,H(Small(pinned?"收起便签":"贴到桌面",()=>{if(data.Pins.Contains(c.Id)){HideWidget(c.Id);Refresh();}else Pin(c.Id);},pinned),Space(5),Small("编辑",()=>CategoryForm(c),true))),Paper,9,0,Line);
            tile.Padding=new Thickness(13,9,10,9);tile.Margin=M(0,4);tiles.Add(tile);
        }
        for(int i=0;i<tiles.Count;i+=2)Add(cats,Two(tiles[i],i+1<tiles.Count?tiles[i+1]:Space(1)));
        var path=T(root,13,Sub);path.TextWrapping=TextWrapping.Wrap;
        var storage=Stack(T("本地数据",18,Ink,true),Space(11),
            Box(Pair(path,Small("打开目录",()=>{try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(root){UseShellExecute=true});}catch(Exception ex){Notice("无法打开目录","请检查数据目录是否可用。",ex.Message);}})),Pale,8,7),Space(9),
            T("更改目录时一起迁移任务、计时、设置和每日备份。原文件保留，校验通过后切换。",13,Sub),Space(13),
            H(Primary("更改目录并迁移",ChangeFolder),Space(10),Small("备份数据库",()=>{
                var save=new SaveFileDialog{Filter="SQLite 备份|*.db",FileName="拾光-"+Book.Key(DateTime.Today)+".db"};
                if(save.ShowDialog(main)==true)try{Database.Export(data,save.FileName);}catch(Exception e){Notice("备份失败","请选择其他文件名或保存位置。",e.Message);}
            },true),Space(8),Small("备份管理",BackupManager,true),Space(8),Small("退出拾光",Quit)));
        var panel=Stack(Space(18),Box(style,Paper,12,18,Line),Space(14),Box(cats,Paper,12,18,Line),Space(14),Box(storage,Paper,12,18,Line));
        return Scroll(panel);
    }
}
}
