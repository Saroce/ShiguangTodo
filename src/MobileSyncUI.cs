using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Shiguang {
partial class App {
    FrameworkElement MobileSyncRow(){
        mobileSummary=T("",13,Sub);
        MobileStatus(mobileMessage);
        return Box(Pair(Stack(T("与安卓手机共享待办",15,Ink,true),Space(4),mobileSummary),
            Small("手机同步  ›",MobileSettings,true)),Soft,9,11);
    }
    async void MobileSettings(){
        if(testing||exiting||dialog!=null||mobileOpening||(mobileBusy&&!MobileConnected()))return;
        mobileOpening=true;
        MobileConnection local=null;
        try{
            var address=mobileAccount==null?null:mobileAccount.Address;
            if(mobileService.Local(address)){
                if(!mobileConflict&&!mobileBusy)MobileStatus("正在准备本机同步服务…");
                try{
                    var expected=MobileConnected()?address:null;
                    local=await Task.Run(()=>mobileService.Ensure(expected));
                    if(!mobileConflict&&!mobileBusy)MobileStatus(null);
                }catch(Exception ex){MobileStatus(ex.Message);}
            }
            if(exiting||dialog!=null||main==null||!main.IsVisible)return;
            bool login=!MobileConnected();
            if(login&&!MobileLogin(local))return;
            mobileOpening=false;
            ShowMobileSettings(login,local);
        }finally{
            if(!mobileBusy&&(!MobileConnected()||!mobileService.Local(mobileAccount.Address)))StopUnusedMobileService();
            else mobileOpening=false;
        }
    }
    async void StopUnusedMobileService(){
        mobileOpening=true;
        try{await Task.Run(()=>mobileService.Stop());}
        finally{mobileOpening=false;}
    }
    void ShowMobileSettings(bool login,MobileConnection local){
        var account=mobileAccount;
        var w=Form("手机同步",568);
        var status=WrapText("",13,Sub);
        var auto=new CheckBox{Content=mobileService.Local(account.Address)?"随拾光启动同步服务，约每 20 秒自动同步":"运行时约每 20 秒自动同步",IsChecked=account.Automatic,
            Style=(Style)FindResource("TaskCheck")};
        auto.Click+=delegate{
            var next=mobileAccount.Copy();next.Automatic=auto.IsChecked==true;
            try{
                next.Save(home);mobileAccount=next;
                if(next.Automatic)mobileNext=DateTime.MinValue;
            }catch(Exception){auto.IsChecked=mobileAccount.Automatic;MobileStatus("设置保存失败，请检查磁盘权限。");}
        };
        var button=Primary("立即同步",()=>SyncMobile(true));
        var logout=Small("退出登录",()=>LogoutMobile(w));
        var body=Stack(T("已登录  ·  "+account.Username,16,Ink,true),Space(7),status,Space(10),auto,Rule(),
            PhoneConnectionPanel(account,local),Rule(),
            WrapText("同步包含任务、回收站、模板、分类、智能清单、习惯和计时设置。接收变更会清空撤销历史，同步前的本机副本保存在数据目录下的 shiguang.db.before-sync.bak。",12,Sub));
        mobileWindow=w;
        updateMobileWindow=()=>{
            status.Text=mobileMessage??MobileLastSync();
            status.Foreground=B(mobileConflict?Danger:Sub);
            button.IsEnabled=logout.IsEnabled=auto.IsEnabled=!mobileBusy&&MobileConnected();
            if(!MobileConnected()&&w.IsVisible)w.Close();
        };
        updateMobileWindow();
        w.ContentRendered+=delegate{
            if(login&&mobileAccount==account&&!mobileBusy)SyncMobile(true);
        };
        try{Present(w,body,Pair(logout,RightActions(Small("关闭",w.Close),button)),"\uE895",Blue,Pale);}
        finally{mobileWindow=null;updateMobileWindow=null;}
    }
    bool MobileLogin(MobileConnection local){
        var last=mobileAccount;
        var w=Form("连接安卓手机",556);
        string defaultAddress=local!=null?local.url:last!=null&&!mobileService.Local(last.Address)?last.Address:"";
        var address=Input(defaultAddress,128);address.FontSize=12;
        address.Tag="https://电脑地址:端口#证书指纹";
        var name=Input(last==null?"":last.Username,32);name.Tag="3 至 32 位字母、数字、_ 或 -";
        var password=new PasswordBox{MaxLength=128,MinHeight=38,FontSize=14,VerticalContentAlignment=VerticalAlignment.Center,
            Padding=M(10,4),Background=B(Soft),BorderBrush=B(Line),Foreground=B(Ink)};
        var invite=Input(local==null?"":local.invite??"",32);
        var register=new CheckBox{Content="首次使用，注册这台电脑的账号",Style=(Style)FindResource("TaskCheck"),
            IsChecked=invite.Text.Length>0};
        var code=Field("首次注册邀请码（本机自动填写）",invite);
        var auto=new CheckBox{Content="登录后约每 20 秒自动同步",IsChecked=true,Style=(Style)FindResource("TaskCheck")};
        var feedback=WrapText(mobileMessage??"",13,Danger);
        var submit=Primary("",null);
        Action mode=()=>{
            code.Visibility=register.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
            submit.Content=T(register.IsChecked==true?"注册并同步":"登录并同步",14,"#FFFFFF",true);
        };
        mode();register.Click+=delegate{mode();};
        // An invite read from this PC must never be forwarded to another server.
        address.TextChanged+=delegate{if(address.Text.Trim()!=defaultAddress)invite.Clear();};
        var details=new Expander{Header="高级连接设置",IsExpanded=local==null,Foreground=B(Ink),
            Content=Stack(Field("电脑连接地址",address),Space(10),register,code)};
        var body=Stack(
            WrapText(local==null?"填写已运行的同步服务地址，或检查本机环境后重新打开此页。":
                invite.Text.Length>0?"本机同步服务已就绪。创建一个账号，手机连接同一 Wi-Fi 后用它登录。":
                "已连接本机同步服务。请输入之前注册的账号和密码。",14,Ink),
            Two(Field("账号（3 至 32 位）",name),Field("密码（8 至 128 位）",password)),Space(14),
            details,Space(12),auto,Space(12),
            Box(WrapText("登录会将本机的 "+data.Items.Count+" 项任务、"+data.Habits.Count+
                " 个习惯和其他同步数据与此账号合并。请只连接自己信任的电脑。",13,Blue),Pale,8,10),Space(9),feedback);
        bool accepted=false;
        submit.Click+=async delegate{
            string url=address.Text.Trim(),username=name.Text.Trim(),secret=password.Password;
            string codeValue=register.IsChecked==true?invite.Text.Trim():null;
            body.IsEnabled=submit.IsEnabled=false;feedback.Text="正在连接…";password.Clear();
            MobileAccount next=null;
            try{
                next=await Task.Run(()=>MobileEndpoint.Login(url,username,secret,codeValue));
                if(exiting||!w.IsVisible)return;
                if(last!=null){
                    if(last.UserId==next.UserId&&last.Address.Split('#')[1]==next.Address.Split('#')[1]){
                        next.Baseline=last.Baseline;
                    }else if(!Notice("确认切换同步账号","当前电脑仍保留原账号的本地数据。继续会把这些数据合并至新账号。",
                        "原账号  "+last.Username+"\n新账号  "+next.Username,"切换并合并")){
                        feedback.Text="已取消切换。";return;
                    }
                }
                next.Automatic=auto.IsChecked==true;next.Folder=root;
                next.Save(home);
                mobileAccount=next;mobileConflict=false;accepted=true;
                MobileStatus(null);w.Close();
            }catch(Exception ex){feedback.Text=ex.Message;}
            finally{
                body.IsEnabled=submit.IsEnabled=true;
                if(next!=null&&!accepted)RevokeMobile(next);
            }
        };
        w.ContentRendered+=delegate{if(address.Text.Length==0)address.Focus();else if(name.Text.Length==0)name.Focus();else password.Focus();};
        Present(w,body,RightActions(CancelButton(w,false),submit),"\uE8C8",Blue,Pale);
        return accepted;
    }
    static async void RevokeMobile(MobileAccount account){
        try{await Task.Run(()=>MobileEndpoint.Logout(account));}
        catch(Exception){} // Offline logout still removes the local bearer token.
    }
    async void LogoutMobile(Window owner){
        if(mobileBusy||!MobileConnected()||!Notice("退出登录","自动同步将停止。已保存在本机和同步服务的数据都会保留。",
            "离线退出只清除本机登录状态。","退出登录"))return;
        var active=mobileAccount;
        var next=active.Copy();next.Token=null;next.Automatic=false;
        try{next.Save(home);}
        catch(Exception){MobileStatus("无法清除本机登录，请检查磁盘权限。");return;}
        mobileBusy=true;mobileAccount=next;mobileConflict=false;owner.Close();
        MobileStatus("正在断开同步…");
        try{
            await Task.Run(()=>{
                try{MobileEndpoint.Logout(active);}catch(Exception){}
                mobileService.Stop();
            });
        }finally{mobileBusy=false;MobileStatus(null);}
    }
    FrameworkElement PhoneConnectionPanel(MobileAccount account,MobileConnection local){
        bool same=local!=null&&local.url.Split('#')[1]==account.Address.Split('#')[1];
        string[] addresses=same?local.addresses:account.Address.StartsWith("https://127.")?new string[0]:new[]{account.Address};
        if(addresses.Length==0)return WrapText("未找到可供手机连接的地址。请连接 Wi-Fi 后从托盘退出拾光，再重新打开。",13,Sub);
        var pick=Combo(addresses.Select(a=>a.Split('#')[0]).ToArray());
        if(addresses.Length==1)pick.Visibility=Visibility.Collapsed;
        var hint=WrapText("",13,Sub);
        var text=Input("",128);text.IsReadOnly=true;text.FontSize=12;
        var image=new Image{Width=182,Height=182,Stretch=Stretch.Uniform};
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.NearestNeighbor);
        Action select=()=>{
            int i=pick.SelectedIndex;
            if(i<0)return;
            text.Text=addresses[i];image.Visibility=Visibility.Collapsed;
            string help=addresses.Length>1?"多个地址中，请选择与手机同网段的地址。":"";
            hint.Text="在手机端填写下方完整连接串。"+help;
            if(!same||local.qrs==null||local.qrs.Length<=i||String.IsNullOrEmpty(local.qrs[i]))return;
            try{
                using(var stream=new MemoryStream(Convert.FromBase64String(local.qrs[i]))){
                    var png=new BitmapImage();
                    png.BeginInit();png.CacheOption=BitmapCacheOption.OnLoad;png.StreamSource=stream;png.EndInit();
                    image.Source=png;image.Visibility=Visibility.Visible;
                    hint.Text="用手机扫码复制完整地址，粘贴到拾光 Todo 的同步页。"+help;
                }
            }catch(Exception){} // The complete connection string stays selectable.
        };
        pick.SelectionChanged+=delegate{select();};select();
        var copy=Small("复制",()=>{
            try{Clipboard.SetText(text.Text);if(!mobileConflict&&!mobileBusy)MobileStatus("已复制手机连接串。");}
            catch(Exception){text.Focus();text.SelectAll();}
        },true);
        return Stack(T("在手机上登录同一账号",15,Ink,true),Space(6),hint,Space(7),pick,image,Space(5),Pair(text,copy));
    }
    bool ChooseMobileConflicts(MobileConflict[] conflicts,Dictionary<string,string> choices){
        var w=Form("确认同步冲突",588);
        var body=Stack(WrapText("两端都修改了以下内容。请逐项选出要保留的版本，取消后可稍后再处理。",14,Ink),Space(10));
        var rows=new List<ComboBox>();
        var error=WrapText("",13,Danger);
        bool confirmed=false;
        foreach(var item in conflicts){
            if(item==null||String.IsNullOrEmpty(item.key))throw new InvalidDataException("冲突信息不完整。");
            var row=Combo(new[]{"请选择","保留本机","保留服务端"});
            rows.Add(row);
            Add(body,Box(Stack(WrapText(item.title,15,Ink,true),WrapText(item.detail,13,Sub),Space(6),
                WrapText("本机    "+item.local,13,Ink),WrapText("服务端    "+item.remote,13,Ink),Space(7),row),Soft,9,11));
            Add(body,Space(9));
        }
        Add(body,error);
        var accept=Primary("确认并同步",()=>{
            var missing=rows.FirstOrDefault(r=>r.SelectedIndex<1);
            if(missing!=null){error.Text="还有未选择的冲突项。";missing.Focus();missing.BringIntoView();return;}
            for(int i=0;i<rows.Count;i++)choices[conflicts[i].key]=rows[i].SelectedIndex==1?"local":"remote";
            confirmed=true;w.Close();
        });
        Present(w,body,RightActions(CancelButton(w),accept),"\uE7BA",Blue,Pale);
        return confirmed;
    }
}
}
