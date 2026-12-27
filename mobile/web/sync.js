(() => {
  'use strict';
  const U=SGUI,{on,esc,toast,config,book,sheet,state}=U;
  const $=id=>document.getElementById(id);
  const requests=new Map();
  let busy=false,next=0,status='',pending=null,probe=null;
  const account=()=>state().account || {};
  const connected=()=>!!account().token;
  function split(address) {
    const parts=/^https:\/\/(\d+\.\d+\.\d+\.\d+):(\d{1,5})\/?#([a-fA-F0-9]{32})$/.exec(address.trim());
    if(!parts) throw Error('请粘贴完整手机连接地址，保留 # 和后面的 32 位指纹');
    const ip=parts[1].split('.').map(Number),port=Number(parts[2]);
    if(ip.some(v=>v>255)||ip.join('.')!==parts[1] || !port || port>65535 ||
      !(ip[0]===10||ip[0]===192&&ip[1]===168||ip[0]===172&&ip[1]>=16&&ip[1]<=31))
      throw Error('请使用电脑显示的局域网地址，不能使用 127.0.0.1');
    return {url:'https://'+parts[1]+':'+port,pin:parts[3].toLowerCase()};
  }
  function post(user,method,body) {
    if(!window.Android) throw Error('请在安卓安装包中使用同一 Wi-Fi 同步');
    const {url,pin}=split(user.address);
    return new Promise((resolve,reject)=>{
      const id=SGLogic.id();
      const timeout=setTimeout(()=>{requests.delete(id);reject(Error('同步超时，请确认电脑端拾光已打开并连接同一 Wi-Fi'));},55000);
      requests.set(id,(code,text)=>{
        clearTimeout(timeout);
        if(!code) return reject(Error(text||'无法连接电脑'));
        let data;
        try { data=JSON.parse(text); } catch(_){return reject(Error('电脑返回的数据格式有误'));}
        if(code!==200 && !(code===409 && method==='sync')) {
          const error=Error(data.error || '请求失败，请检查连接和账号');
          error.code=code;
          return reject(error);
        }
        resolve(data);
      });
      try{Android.request(id,url,pin,'/v1/'+method,user.token||'',JSON.stringify(body));}
      catch(error){clearTimeout(timeout);requests.delete(id);reject(error);}
    });
  }
  window.mobileResponse=(id,code,text)=>{
    const finish=requests.get(id);
    if(finish){requests.delete(id);finish(code,text);}
  };
  function summary() {
    if(busy) return '正在连接电脑…';
    if(!connected()) return status || '未登录 · 仅保存在手机';
    if(pending) return '有 '+pending.conflicts.length+' 项冲突待处理';
    if(status) return status;
    const seen=probe && probe.userId===account().userId ? probe.at : account().last;
    return (account().auto?'自动同步':'手动同步')+(seen?' · '+new Date(seen).toLocaleString('zh-CN',{hour12:false}):' · 尚未同步');
  }
  function update() {
    if($('sync-summary')) $('sync-summary').textContent=summary();
    if($('sync-state')) $('sync-state').textContent=summary();
    if($('sync-panel')) $('sync-panel').querySelectorAll('button,input').forEach(el=>el.disabled=busy);
    const mark=document.querySelector('[data-act=sync-open].circle');
    if(mark)mark.style.color=warning()?'var(--red)':'var(--muted)';
  }
  const warning=()=>!!(pending || status);
  function open() {
    const user=account();
    sheet('同一 Wi-Fi 同步',`<div id="sync-panel" class="stack">
    <div class="panel" style="background:var(--soft)"><h3>${connected()?esc(user.username):'连接 Windows 电脑'}</h3>
    <div id="sync-state" class="small">${esc(summary())}</div></div>
    ${connected()?`<p class="small muted">已连接 ${esc(split(user.address).url)}。自动同步在应用前台约每 20 秒检查一次，离线修改保留在本机。</p>
      <button class="primary" data-act="sync-now">${pending?'处理冲突':'立即同步'}</button>
      <button class="btn" data-act="sync-auto">${user.auto?'暂停自动同步':'开启自动同步'}</button>
      <button class="btn" data-act="sync-address">更换电脑局域网地址</button>
      <button class="btn danger" data-act="sync-logout">退出账号</button>`:`
      <p class="muted">1. 打开电脑端拾光，在「设置 → 数据与备份 → 手机同步」注册或登录。同步服务会自动启动。</p>
      <p class="muted">2. 手机连同一 Wi-Fi。用系统扫码工具复制电脑显示的手机地址，在下方粘贴。</p>
      <label class="sg-field">手机连接地址<textarea id="sg-url" rows="2" placeholder="https://192.168.…:43861#…" spellcheck="false" autocapitalize="off">${esc(user.address)}</textarea></label>
      <label class="sg-field">账号<input id="sg-user" maxlength="32" value="${esc(user.username)}" autocomplete="username" autocapitalize="none"></label>
      <label class="sg-field">密码<input id="sg-password" type="password" maxlength="128" autocomplete="current-password"></label>
      <button class="primary" data-act="sync-login">登录并合并两端数据</button>
      <p class="small muted">服务由你的电脑提供。登录后会上传这部手机的任务、习惯、分类和专注设置，并下载电脑端数据。请只使用自己电脑显示的地址。</p>`}
    </div>`);
    update();
  }
  function conflict() {
    if(!pending) return open();
    sheet('选择保留版本',`<div class="stack" id="resolve">
      <p class="muted">两端都做了修改。选择每项要保留的版本，其余修改会自动合并。</p>
      ${pending.conflicts.map((c,i)=>`<div class="stack panel">
        <h3>${esc(c.title)}</h3><p class="muted small">${esc(c.detail)}</p>
        <label class="row"><input type="radio" name="choice-${i}" value="local">本机　${esc(c.local)}</label>
        <label class="row"><input type="radio" name="choice-${i}" value="remote">服务端　${esc(c.remote)}</label>
      </div>`).join('')}
      <button class="primary" data-act="sync-resolve">确认选择并同步</button>
    </div>`);
  }
  function idle() {
    const reading=!U.opened() || $('tk-detail') || ($('sync-panel') && connected());
    return reading && !document.hidden && !document.activeElement.matches('input,textarea,select');
  }
  async function sync(manual=false,resolution=null) {
    if(busy||!connected()) return;
    const user=account(), version=U.generation();
    const panel=$('sync-panel');
    if(manual && pending && !resolution && pending.version===version) return conflict();
    const checking=!manual && probe && probe.version===version && probe.userId===user.userId;
    const local=checking?null:JSON.parse(JSON.stringify(book()));
    busy=true;update();
    try {
      const payload=checking?{probe:probe.revision}:{base:user.base||null,local};
      if(resolution) Object.assign(payload,resolution);
      const reply=await post(user,'sync',payload);
      if(user!==account()) return;
      if(checking && reply.unchanged && probe && reply.revision===probe.revision) {
        probe.at=Date.now();status='';return;
      }
      if(version!==U.generation() || (!idle() && (!panel || panel!==$('sync-panel')))) {
        // On success our sent snapshot is already shared. Rebase newer edits
        // against that snapshot without replacing a draft or a local deletion.
        if(reply.book && !checking) { SGMerge.validate(reply.book); config({account:{...user,base:local}}); }
        status='本机有新操作，稍后将重试';pending=null;return;
      }
      if(reply.conflicts && reply.conflicts.length) {
        pending={version,revision:reply.revision,conflicts:reply.conflicts,
          choices:resolution && resolution.revision===reply.revision?resolution.choices:{}};
        if(manual && panel) conflict();
        else toast('同步有冲突，点「日程」右上方同步按钮处理');
        return;
      }
      const incoming=reply.book;
      SGMerge.validate(incoming);
      const base=JSON.parse(JSON.stringify(incoming));
      const updated={...user,base,last:Date.now()};
      const detail=$('tk-detail');
      U.accept(incoming,{account:updated});
      probe={version:U.generation(),userId:user.userId,revision:reply.revision,at:updated.last};
      if(detail && U.generation()!==version) {
        const id=detail.dataset.id;
        if(U.find(id))SGTasks.detail(id);else U.close();
      }
      status='';pending=null;
      if(manual && panel===$('sync-panel')) {open();toast('已同步 · '+incoming.Items.length+' 项任务，'+incoming.Habits.length+' 个习惯');}
    } catch(e) {
      if(user!==account())return;
      status=e.message;
      if(e.code===401) {
        config({account:{...user,auto:false,token:null}});pending=null;
        if(panel && panel===$('sync-panel'))open();
      }
      if(manual)toast(status);
    } finally {busy=false;next=Date.now()+(version!==U.generation()&&!probe?3000:20000);update();}
  }
  on('sync-open',open);
  on('sync-now',()=>sync(true));
  on('sync-login',async()=>{
    if(busy)return;
    const address=$('sg-url').value.trim(),username=$('sg-user').value.trim(),password=$('sg-password').value;
    split(address);
    if(!/^[a-zA-Z0-9_-]{3,32}$/.test(username)||password.length<8)throw Error('请填写电脑上注册的账号和密码');
    const before=account(),panel=$('sync-panel');
    let issued;
    busy=true;update();
    try {
      const reply=await post({address},'login',{username,password});
      if(!/^[a-f0-9]{64}$/.test(reply.token)||!reply.userId)throw Error('登录信息不完整');
      issued={address,token:reply.token};
      if(panel!==$('sync-panel'))return;
      const same=reply.userId===before.userId && split(address).pin===split(before.address).pin;
      if(!same && before.userId && !confirm('与上次的同步账号不同，继续会将本机所有任务和习惯合并到新账号。确认继续？')) return;
      config({account:{address,username:reply.username,token:reply.token,userId:reply.userId,auto:true,base:same?before.base:null}});
      issued=null;pending=null;status='';probe=null;
    } catch(e) {status=e.message;throw e;}
    finally {
      busy=false;update();
      if(issued)post(issued,'logout',{}).catch(()=>{});
    }
    open();await sync(true);
  });
  on('sync-auto',()=>{config({account:{...account(),auto:!account().auto}});next=0;open();});
  on('sync-resolve',async()=>{
    if(!pending || pending.version!==U.generation()) {open();return toast('本机数据有变化，请重新同步');}
    const choices={...pending.choices};
    pending.conflicts.forEach((item,i)=>{
      const checked=document.querySelector('#resolve [name="choice-'+i+'"]:checked');
      if(!checked)throw Error('请为每一项选择保留版本');
      choices[item.key]=checked.value;
    });
    open();await sync(true,{choices,revision:pending.revision});
  });
  on('sync-address',()=>{
    const address=prompt('粘贴电脑上新的手机连接地址，证书指纹必须和原来相同',account().address);
    if(!address)return;
    if(split(address).pin!==split(account().address).pin)throw Error('证书已更换，请核实后退出并重新登录');
    config({account:{...account(),address:address.trim()}});next=0;open();
  });
  on('sync-logout',async()=>{
    if(!confirm('退出后本地日程和上次同步记录将保留，自动同步会停止。'))return;
    const user=account();
    config({account:{...user,auto:false,token:null}});
    pending=null;status='';probe=null;open();
    try{await post(user,'logout',{});}catch(_){toast('已从本机退出。电脑离线，旧会话将在服务端到期失效。');}
  });
  window.SGSync={summary,warning,busy:()=>busy,open,changed(){
    probe=null;pending=null;next=Date.now()+2200;update();
  },tick(){
    if(connected() && account().auto && !busy && !pending && idle() && (Date.now()>=next || next-Date.now()>60000))sync();
  }};
})();
