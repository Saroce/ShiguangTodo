using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Shiguang {
partial class App {
    static string BackupDescription(Book b){
        var ordered=b.Items.Where(e=>!e.Inbox).OrderBy(e=>e.Day,StringComparer.Ordinal).ToList();
        var range=ordered.Count==0?"没有已安排的任务":ordered.First().Day+" 至 "+ordered.Last().Day;
        var active=b.ActiveTask();
        return range+"\n"+b.Items.Count+" 项任务，已完成 "+b.Items.Count(e=>e.Status==2)+" 项，累计 "+
            SpanText(b.Items.Sum(e=>e.Logged))+"（已结算）\n"+b.Categories.Count+" 个分类，"+
            b.Templates.Count+" 个模板，回收站 "+b.Trash.Count+" 项\n收件箱 "+b.Items.Count(e=>e.Inbox)+" 项，智能清单 "+b.SmartLists.Count+" 个"+
            "\n习惯 "+b.Habits.Count+" 项，打卡 "+b.Habits.Sum(h=>h.Days.Count)+" 次"+
            (active==null?"":"\n进行中「"+active.Title+"」"+(active.Running==0?"":active.Pomodoro==null?"，将按原开始时间继续结算。":"，将按原番茄钟节奏继续结算。"));
    }
    void BackupManager(){
        var w=Form("备份与恢复",574);
        var list=Stack();
        var choices=new[]{7,30,90,365,0};
        var keep=Combo(new[]{"7 天","30 天","90 天","365 天","永久保留"},Array.IndexOf(choices,data.BackupDays));
        if(keep.SelectedIndex<0)keep.SelectedIndex=1;
        keep.Width=124;
        var note=WrapText("",13,Sub);
        Action<string> preview=file=>{
            Book restored;
            string detail;
            try{
                if(String.Equals(Path.GetFullPath(file),Path.GetFullPath(Path.Combine(root,"shiguang.db")),StringComparison.OrdinalIgnoreCase))
                    throw new IOException("这是正在使用的主数据库，请选择备份文件。");
                restored=Database.ReadBackup(file);
                detail=Path.GetFileName(file)+"\n"+BackupDescription(restored);
            }catch(Exception ex){Notice("无法预览备份","请重新选择有效的拾光数据库或备份。",ex.Message);return;}
            if(!Notice("恢复备份","将替换当前任务、计时、分类和设置，数据目录和备份保留期限保持不变。恢复前会自动备份当前数据，可在此处恢复原状。",
                detail,"确认恢复",destructive:true))return;
            string safety;
            try{safety=db.Restore(data,restored);}
            catch(Exception ex){Notice("恢复未完成","当前数据已保留。请检查备份文件和磁盘权限。",ex.Message);return;}
            w.Close();
            AfterRestore(restored);
            Notice("已恢复备份","如需回退，在备份与恢复中选择以下「恢复前」文件。",Path.GetFileName(safety),success:true);
        };
        Action refresh=()=>{
            list.Children.Clear();
            note.Text=db.BackupWarning??"每天首次保存时自动备份。升级前和恢复前的副本、旧版备份及手动备份均不自动清理。";
            note.Foreground=B(db.BackupWarning==null?Sub:Danger);
            try{
                var files=Database.Backups(root).Concat(Database.EmergencyFiles(testing?root:home))
                    .Select(f=>new FileInfo(f)).OrderByDescending(f=>f.LastWriteTime).ToList();
                if(files.Count==0)Add(list,WrapText("暂无自动备份，可从其他目录选择文件。",13,Sub));
                foreach(var info in files){
                    var path=info.FullName;
                    string kind=info.Name.StartsWith("应急备份-",StringComparison.Ordinal)?"应急":
                        info.Name.Contains(".restore.")?"恢复前":info.Name.Contains(".upgrade.")?"升级前":"每日";
                    var label=T(kind+"     "+info.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss")+"     "+(info.Length/1024.0).ToString("0.#")+" KB",14,Ink);
                    label.ToolTip=info.Name;
                    var view=Small("预览",()=>preview(path),true);
                    view.Tag=path;
                    System.Windows.Automation.AutomationProperties.SetName(view,"预览 "+label.Text);
                    Add(list,Pair(label,view));
                }
            }catch(Exception ex){Add(list,WrapText("无法列出备份。"+ex.Message,13,Danger));}
        };
        Action save=()=>{
            int days=choices[keep.SelectedIndex];
            if(days>0&&(data.BackupDays==0||days<data.BackupDays)&&
                !Notice("缩短保留期限","保存后将清理超过 "+days+" 天的本版每日备份，清理后无法撤销。",confirm:"清理并保存",destructive:true))return;
            var previous=data.BackupDays;
            data.BackupDays=days;
            db.RequestBackupCheck();
            if(!Save(false,true)){
                data.BackupDays=previous;Notice("设置未保存","请检查数据目录是否可写。",saveError);return;
            }
            refresh();
            if(db.BackupWarning==null)note.Text="已保存保留期限。"+note.Text;
        };
        var body=Stack(Pair(T("每日备份保留期限",15,Ink,true),H(keep,Space(8),Small("保存并检查",save,true))),
            Space(10),note,Rule(),Pair(T("本机备份",15,Ink,true),Small("从其他目录选择…",()=>{
                var picker=new OpenFileDialog{Filter="拾光备份|*.db;*.bak|所有文件|*.*",Title="选择要预览的备份",CheckFileExists=true};
                if(picker.ShowDialog(w)==true)preview(picker.FileName);
            },true)),Space(8));
        var scroll=Scroll(list);scroll.MaxHeight=272;Add(body,scroll);Add(body,Space(6));
        refresh();
        var manual=Primary("另存当前备份",()=>{
            var saveAs=new SaveFileDialog{Filter="SQLite 备份|*.db",FileName="拾光-"+Book.Key(DateTime.Today)+".db"};
            if(saveAs.ShowDialog(w)!=true)return;
            try{Database.Export(data,saveAs.FileName);}
            catch(Exception ex){Notice("备份未完成","请检查保存目录和文件名。",ex.Message);return;}
            Notice("备份已保存","可以从其他目录选择此文件进行预览和恢复。",saveAs.FileName,success:true);
        });
        Present(w,body,RightActions(Small("关闭",w.Close),manual),"\uE74E",Blue,Pale);
    }
}
}
