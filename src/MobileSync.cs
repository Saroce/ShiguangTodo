using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Shiguang {
partial class Database {
    // One rolling SQLite rollback point, independent of daily backup retention.
    // The authenticated session and merge baseline live outside SQLite.
    internal void ApplyMobile(Book current,Book incoming){
        ValidateBook(incoming);
        Store(current);
        Snapshot(file+".before-sync.bak",true);
        Store(incoming);
    }
}

partial class App {
    readonly MobileService mobileService=new MobileService();
    MobileAccount mobileAccount;
    bool mobileBusy,mobileConflict,mobileOpening;
    DateTime mobileNext;
    string mobileMessage;
    Window mobileWindow;
    Action updateMobileWindow;
    TextBlock mobileSummary;
    bool MobileConnected(){return mobileAccount!=null&&mobileAccount.Connected();}
    string MobileLastSync(){
        return mobileAccount==null||mobileAccount.LastSync==null?"尚未同步":"上次同步  "+mobileAccount.LastSync;
    }
    void MobileStatus(string message){
        mobileMessage=message;
        if(mobileSummary!=null){
            mobileSummary.Text=(MobileConnected()?mobileAccount.Username+"   ·   ":"")+
                (message??(MobileConnected()?MobileLastSync():"登录后与安卓手机双向同步"));
            mobileSummary.ToolTip=mobileSummary.Text;
        }
        if(tray!=null&&!testing&&!exiting)
            tray.Text=mobileConflict?"拾光 Todo · 同步冲突，请到设置 → 手机同步处理":"拾光 Todo";
        if(updateMobileWindow!=null)updateMobileWindow();
    }
    void InitMobileSync(){
        if(testing)return;
        try{
            mobileAccount=MobileAccount.Load(home);
            if(mobileAccount==null)return;
            if(!String.Equals(root,mobileAccount.Folder,StringComparison.OrdinalIgnoreCase)){
                PauseMobileSync();
                MobileStatus("数据目录已变更，请检查后手动同步。");
            }
            mobileNext=DateTime.UtcNow.AddSeconds(3);
            // A modal editor may defer the first data exchange. The phone can
            // still connect while the user edits a task on this computer.
            if(MobileConnected()&&mobileAccount.Automatic&&mobileService.Local(mobileAccount.Address))
                Dispatcher.BeginInvoke(new Action(PrepareMobileService));
        }catch(Exception){
            mobileAccount=null;
            MobileStatus("无法读取本机登录信息，请重新登录。");
        }
    }
    async void PrepareMobileService(){
        var current=mobileAccount;
        if(exiting||testing||mobileOpening||!MobileConnected()||!current.Automatic)return;
        try{await Task.Run(()=>mobileService.Ensure(current.Address));}
        catch(Exception ex){
            if(!exiting&&mobileAccount==current&&!mobileBusy)MobileStatus(ex.Message);
        }
    }
    // Restoring a backup may remove many local tasks. Never publish those
    // removals automatically; resume with a fresh merge when the user asks.
    void PauseMobileSync(){
        if(testing||mobileAccount==null)return;
        var paused=mobileAccount.Copy();
        paused.Automatic=false;paused.Probe=paused.Baseline=paused.LastSync=null;paused.Folder=root;
        mobileAccount=paused;mobileConflict=false;
        try{paused.Save(home);MobileStatus("已恢复本地数据。请检查后手动同步。");}
        catch(Exception){MobileStatus("自动同步已暂停，无法保存设置，请检查磁盘权限。");}
    }
    bool MobileEditing(){
        var input=Keyboard.FocusedElement as TextBox;
        return (dialog!=null&&dialog!=mobileWindow)||pending!=null||Mouse.Captured!=null||
            (activeMenu!=null&&activeMenu.IsOpen)||
            (mobileWindow==null&&input!=null&&input.Text.Length>0);
    }
    void MobileSyncTick(){
        if(testing||exiting||mobileOpening||!MobileConnected()||mobileBusy||mobileConflict||!mobileAccount.Automatic||
            saveError!=null||MobileEditing())return;
        var now=DateTime.UtcNow;
        if(now<mobileNext&&mobileNext<now.AddMinutes(1))return;
        SyncMobile(false);
    }
    void InstallMobile(Book incoming){
        db.ApplyMobile(data,incoming);
        var previous=data;
        data=incoming;
        ClearUndo();inboxScheduled=null;nextReminderCheck=DateTime.MinValue;observedRun=null;
        if(toast!=null)toast.Close();
        if(overtimeToast!=null)overtimeToast.Close();
        Func<string,string> liveCategory=id=>{
            if(id==null||data.Cat(id)!=null)return id;
            var old=previous.Cat(id);
            var match=old==null?null:data.Categories.FirstOrDefault(c=>c.Name==old.Name);
            return match==null?null:match.Id;
        };
        filter=liveCategory(filter);deskFilter=liveCategory(deskFilter);
        // Keep all live Place references, task drafts, page and selected date.
        foreach(var pair in widgets.ToArray()){
            if(pairKeys.Contains(pair.Key))continue;
            if(data.Pins.Contains(pair.Key)){pair.Value.Title=data.Cat(pair.Key).Name+" · 拾光";continue;}
            widgets.Remove(pair.Key);scrollers.Remove(pair.Key);
            pair.Value.Content=null;pair.Value.Close();
        }
        // On first sign-in, matching categories may adopt the server's IDs.
        // Rebind their pinned notes without relocating a valid secondary screen.
        foreach(string id in data.Pins.Where(id=>!widgets.ContainsKey(id)))AddWidget(id,true);
        Refresh();
    }
    MobileAccount AcceptedMobile(MobileAccount current,string local,string encoded,bool deferred){
        var next=current.Copy();
        next.Folder=root;
        next.Baseline=local;
        var incoming=encoded==local?null:MobileCodec.Decode(encoded,data);
        // A successful request has committed the sent snapshot. If an edit
        // happened in flight, use the sent copy as the common ancestor for a
        // retry so a local deletion cannot be resurrected.
        if(deferred)return next;
        if(incoming!=null){
            next.Baseline=MobileCodec.Encode(incoming);
            if(next.Baseline!=local)InstallMobile(incoming);
        }
        next.LastSync=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        return next;
    }
    async void SyncMobile(bool interactive){
        if(testing||exiting||mobileBusy||!MobileConnected())return;
        var current=mobileAccount;
        var owner=interactive?mobileWindow:null;
        mobileBusy=true;MobileStatus("正在同步…");
        string status=null;
        int delay=20;
        try{
            if(saveError!=null)throw new IOException("本地更改尚未保存，保存成功后再同步。");
            string local=MobileCodec.Encode(data);
            Dictionary<string,string> choices=null;
            string revision=null;
            while(true){
                var reply=await Task.Run(()=>{
                    mobileService.Ensure(current.Address);
                    return MobileEndpoint.Sync(current,local,choices,revision);
                });
                if(exiting||mobileAccount!=current)return;
                if(reply.conflicts!=null){
                    mobileConflict=true;
                    status="有 "+reply.conflicts.Length+" 项冲突，请点「立即同步」选择保留版本。";
                    if(owner==null||dialog!=owner)return;
                    if(saveError!=null||MobileCodec.Encode(data)!=local){status="本地有新更改，请重新确认冲突。";return;}
                    if(choices==null||revision!=reply.revision)choices=new Dictionary<string,string>();
                    revision=reply.revision;
                    if(!ChooseMobileConflicts(reply.conflicts,choices))return;
                    if(MobileCodec.Encode(data)!=local){status="本地有新更改，请重新确认冲突。";return;}
                    continue;
                }
                bool deferred=saveError!=null||MobileEditing()||MobileCodec.Encode(data)!=local;
                var next=AcceptedMobile(current,local,reply.Encoded,deferred);
                next.Probe=deferred?null:reply.revision;
                if(deferred){
                    status="本地正在编辑或有新更改，稍后可再次同步。";
                    delay=3;
                }else status=null;
                if(current.Baseline!=next.Baseline||current.Folder!=root||current.LastSync==null)next.Save(home);
                current=mobileAccount=next;mobileConflict=false;
                return;
            }
        }catch(MobileExpired ex){
            if(mobileAccount!=current)return;
            current.Automatic=false;current.Token=null;mobileConflict=false;
            status=ex.Message;
            try{current.Save(home);}catch(Exception){status+=" 本地登录状态未能更新。";}
        }catch(Exception ex){status=ex.Message;}
        finally{
            mobileBusy=false;mobileNext=DateTime.UtcNow.AddSeconds(delay);
            if(!exiting)MobileStatus(mobileAccount==current?status:mobileMessage);
        }
    }
}
}
