using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
namespace Shiguang {
partial class App {
    string saveError,backupError;
    bool newerEmergency;
    void CheckEmergencyCopies(){
        try{
            var modified=File.GetLastWriteTimeUtc(Path.Combine(root,"shiguang.db"));
            newerEmergency=Database.EmergencyFiles(home).Any(f=>File.GetLastWriteTimeUtc(f)>modified);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    bool showingSaveError;
    bool Save(bool preferences=false,bool silent=false){
        bool previouslyFailed=saveError!=null;
        try{
            if(preferences&&!previouslyFailed)db.SavePreferences(data);
            else db.Save(data);
            saveError=null;
        }catch(Exception ex){
            saveError=ex.Message;
            if(!silent&&!showingSaveError&&!previouslyFailed&&!testing)ShowSaveError(false);
            return saveError==null;
        }
        string last=backupError;
        backupError=db.BackupWarning;
        if(!testing&&!silent&&backupError!=null&&last!=backupError&&!showingSaveError)
            Notice("数据已保存，自动备份失败","请检查备份目录和可用空间，或到设置中手动备份。",backupError);
        if(previouslyFailed&&!exiting)Refresh();
        return true;
    }
    bool ShowSaveError(bool quitting){
        if(showingSaveError)return false;
        showingSaveError=true;
        try{
            while(saveError!=null){
                var w=Form("更改尚未保存",526);
                int answer=0;
                var body=Stack(WrapText("任务仍在内存中。请检查磁盘空间和写入权限后重试，或另存完整数据库。",14,Ink),
                    Space(10),Box(WrapText(saveError,13,Danger),Soft,8,10));
                var actions=RightActions(Small(quitting?"取消退出":"稍后重试",w.Close),
                    Small(quitting?"另存并退出":"另存副本",()=>{answer=1;w.Close();},true),
                    Primary("重试",()=>{answer=2;w.Close();}));
                Present(w,body,actions,"\uE7BA",Danger,Pale);
                if(answer==0)return false;
                if(answer==2){if(Save(false,true))return true;continue;}
                var picker=new SaveFileDialog{Filter="拾光数据库|*.db",FileName="拾光-应急-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".db"};
                if(picker.ShowDialog()!=true)return false;
                try{
                    Database.Export(data,picker.FileName);
                    Notice("副本已保存","主数据库仍未写入。请在「设置 → 备份管理」中选择这个副本进行恢复。",picker.FileName,success:true);
                    return quitting;
                }catch(Exception ex){Notice("无法另存","请换用其他目录和文件名。",ex.Message);}
            }
            return true;
        }finally{showingSaveError=false;if(saveError!=null&&!exiting)Refresh();}
    }
    void AfterRestore(Book restored){
        saveTimer.Stop();ClearUndo();saveError=backupError=null;
        if(toast!=null)toast.Close();
        var old=widgets.Values.ToArray();
        widgets.Clear();scrollers.Clear();quickDrafts.Clear();
        foreach(var w in old){w.Content=null;w.Close();}
        data=restored;filter=deskFilter=null;weekScroll=null;selected=lastDay=DateTime.Today;
        searchPage=searchState=0;phrase="";reminderIds=new string[0];focusTask=null;
        PurgeExpired(DateTime.Now);data.CompleteDue(DateTime.Now);ApplyTheme();PreparePair();
        foreach(var key in pairKeys)AddWidget(key);
        foreach(var key in data.Pins.ToArray())if(data.Cat(key)!=null)AddWidget(key);
        Save();Refresh();
    }
    string[] reminderIds=new string[0];
    void OpenReminders(){
        if(dialog!=null){dialog.Activate();return;}
        var items=data.Items.Where(x=>reminderIds.Contains(x.Id)).ToList();
        if(items.Count==0){Open(0);return;}
        if(items.Count==1){Locate(items[0]);return;}
        var w=Form("计划提醒",466);var rows=Stack();
        Entry chosen=null;
        foreach(var e in items){
            var button=Btn(Stack(T(e.Title,15,Ink,true),T(e.Day+" · "+PlanTime(e),13,Sub)),()=>{chosen=e;w.Close();},e.Title,Pale,10,7);
            button.HorizontalContentAlignment=HorizontalAlignment.Left;
            Add(rows,button);Add(rows,Space(5));
        }
        Present(w,rows,RightActions(Small("关闭",w.Close)),"\uE91C",Blue,Pale);
        if(chosen!=null)Locate(chosen);
    }
    Window toast;
    void FinishNotice(Entry e){
        if(testing||exiting)return;
        if(data.SoundFinish)System.Media.SystemSounds.Asterisk.Play();
        if(!data.NotifyFinish)return;
        if(toast!=null)toast.Close();
        var area=SystemParameters.WorkArea;
        var w=new Window{Width=328,Height=96,ShowInTaskbar=false,ShowActivated=false,Topmost=true,
            WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=System.Windows.Media.Brushes.Transparent,
            Left=area.Right-344,Top=area.Bottom-112,ResizeMode=ResizeMode.NoResize};
        StyleWindow(w);toast=w;
        var title=Stack(T("计时完成   ·   "+SpanText(e.Logged),13,Blue,true),Space(5),T(e.Title,16,Ink,true));
        var item=Btn(title,()=>{w.Close();Locate(e);},e.Title);
        item.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        w.Content=Box(Pair(item,I("\uE711",w.Close,"关闭")),Paper,14,11,Line);
        var expiry=new DispatcherTimer{Interval=TimeSpan.FromSeconds(8)};
        expiry.Tick+=delegate{w.Close();};
        w.Closed+=delegate{expiry.Stop();toast=null;};
        w.Show();expiry.Start();
    }
}
}
