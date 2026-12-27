(() => {
  'use strict';
  const U=SGUI,L=SGLogic,{on,book,sheet,esc,icon,change,close,state,toast,config,render:refresh}=U;
  const $=id=>document.getElementById(id);
  const val=id=>$(id).value.trim();
  const row=(action,title,summary='',glyph='')=>`<button class="sg-action" data-act="${action}">${glyph?icon(glyph,19):''}<span>${title}</span><small class="muted">${esc(summary)}</small>${icon('chevron',17)}</button>`;
  const modes=['自动完成','继续计时','到点询问'], themes={auto:'跟随系统',light:'浅色',dark:'深色'};
  function render() {
    const b=book(),user=state().account;
    return `<h1>设置</h1><div class="stack">
      <button class="panel sg-action" data-act="sync-open" style="padding:18px">
        <b class="circle" style="color:var(--accent);background:var(--soft)">${icon('refresh')}</b>
        <span><strong>同一 Wi-Fi 同步</strong>${user&&user.token?' · '+esc(user.username):''}
        <div id="sync-summary" class="small muted">${esc(SGSync.summary())}</div></span>${icon('chevron',18)}</button>
      <div class="panel">
        ${row('categories','分类与每周目标',b.Categories.length+' 个','list')}
        ${row('rhythm','计时与番茄钟',modes[b.TimerMode],'clock')}
        ${row('reminders','计划提醒',state().notifications?'已开启':'应用内','bell')}
        ${row('theme','外观',themes[state().theme],'settings')}
      </div>
      <h3>本机数据</h3>
      <div class="panel">
        <p class="muted small">${b.Items.length} 项任务　·　${b.Habits.length} 个习惯　·　${b.Trash.length} 项回收站</p>
        ${row('backup','导出手机备份','JSON','download')}
        ${row('restore','从文件恢复','','refresh')}
        ${state().recovery?row('recovery','恢复上次替换前的副本','','undo'):''}
        ${U.canUndo()?row('undo','撤销上一次操作','','undo'):''}
      </div>
      <p class="muted small">拾光 Todo · Android<br>数据默认保存在本机。卸载前请同步或导出备份。导出的文件含任务和习惯，不含登录信息。</p>
    </div>`;
  }
  function categories() {
    sheet('分类与每周目标',`<div class="stack">${book().Categories.map(c=>`<button data-act="cat-edit" data-id="${c.Id}" class="sg-action"><i class="sg-dot" style="background:${c.Color};height:12px;width:12px"></i><span>${esc(c.Name)}</span>${c.Goal?c.Goal+' 分钟':'未设置'}${icon('chevron')}</button>`).join('')}
      <button class="primary" data-act="cat-edit">添加分类</button></div>`);
  }
  const field=(name,id,attrs,value)=>`<label class="sg-field">${name}<input id="${id}" ${attrs} value="${esc(value)}"></label>`;
  on('categories',categories);
  on('cat-edit',({id})=>{
    const b=book(), c=b.Categories.find(c=>c.Id===id);
    sheet(c?'编辑分类':'添加分类',`<div class="stack">
      ${field('分类名称','cat-name','maxlength="10"',c?c.Name:'')}
      <div class="sg-options">${field('分类颜色','cat-color','type="color"',c?c.Color:'#057766')}
      ${field('每周目标（分钟）','cat-goal','type="number" min="0" max="10080"',c?c.Goal:0)}</div>
      <button class="primary" data-act="cat-save" data-id="${id||''}">保存分类</button>
      ${c&&b.Categories.length>1?`<label class="sg-field">删除时将关联任务转入<select id="cat-replace">${b.Categories.filter(x=>x!==c).map(x=>`<option value="${x.Id}">${esc(x.Name)}</option>`).join('')}</select></label>
        <button class="btn danger" data-act="cat-delete" data-id="${id}">转移并删除此分类</button>`:''}
    </div>`);
  });
  function number(id,min,max) {
    const n=val(id);
    if(!/^\d+$/.test(n)||+n<min||+n>max)throw Error('请输入 '+min+' 至 '+max+' 的整数');
    return +n;
  }
  on('cat-save',({id})=>{
    const c={Id:id||L.id(),Name:val('cat-name'),Color:val('cat-color'),Goal:number('cat-goal',0,10080)};
    if(!c.Name||book().Categories.some(x=>x.Id!==id&&x.Name===c.Name))throw Error('分类名称不能为空或重复');
    change(b=>{if(id)Object.assign(b.Categories.find(x=>x.Id===id),c);else b.Categories.push(c);});
    categories();
  });
  on('cat-delete',({id})=>{
    const target=val('cat-replace');
    if(!confirm('删除分类并转移相关任务、模板、回收站和智能清单？'))return;
    change(b=>{
      for(const e of b.Items.concat(b.Trash,b.Templates))if(e.Cat===id)e.Cat=target;
      for(const list of b.SmartLists)if(list.Category===id)list.Category=target;
      b.Categories=b.Categories.filter(x=>x.Id!==id);
    });categories();
  });
  on('theme',()=>sheet('选择外观',`<div class="stack">${Object.keys(themes).map(k=>`<button class="${state().theme===k?'primary':'btn'}" data-act="set-theme" data-id="${k}">${themes[k]}</button>`).join('')}</div>`));
  on('set-theme',({id})=>{config({theme:id});close();refresh();});
  on('rhythm',()=>{
    const b=book(),r=b.Rhythm;
    sheet('计时与番茄钟',`<div class="stack">
      <label class="sg-field">预计时间用完后<select id="mode">${modes.map((m,i)=>`<option value="${i}" ${b.TimerMode===i?'selected':''}>${m}</option>`).join('')}</select></label>
      <label class="row"><input id="pomo" type="checkbox" ${b.UsePomodoro?'checked':''}>默认使用番茄钟</label>
      <div class="sg-options">${['Focus','Short','Long','Rounds'].map((k,i)=>field(['专注（分钟）','短休息（分钟）','长休息（分钟）','几轮后长休息'][i],k,'type="number"',r[k])).join('')}</div>
      <p class="small muted">更改从下一次计时生效。休息时间不会计入专注。预计 0 分钟的任务需要手动完成。</p>
      <button class="primary" data-act="rhythm-save">保存</button>
    </div>`);
  });
  on('rhythm-save',()=>{
    const Rhythm={Focus:number('Focus',1,180),Short:number('Short',1,60),Long:number('Long',1,120),Rounds:number('Rounds',1,12)};
    if(Rhythm.Long<Rhythm.Short)throw Error('长休息不能短于短休息');
    change(b=>{b.Rhythm=Rhythm;b.UsePomodoro=$('pomo').checked;b.TimerMode=+val('mode');});
    close();
  });
  function reminders() {
    const items=book().Items.filter(e=>!e.Inbox && e.Status<2 && e.Start>=0 && e.Remind>=0)
      .sort((a,b)=>Number(b.Notified)-Number(a.Notified) || a.Day.localeCompare(b.Day) || a.Start-b.Start);
    const enabled=state().notifications;
    const need=enabled&&window.Android&&!Android.notificationsEnabled();
    sheet('计划提醒',`<div class="stack">
      ${window.Android?`<button class="btn" data-act="alerts">${enabled?'关闭':'启用'}安卓系统通知</button>
      ${need?'<button class="btn danger" data-act="allow">检查系统通知权限</button>':''}
      <p class="muted small">应用内会显示到点提醒。开启通知后会安排最近 64 条计划及计时结束提醒，系统省电时可能延迟。</p>`:''}
      ${items.map(e=>`<div class="panel stack">
        <button class="between" data-act="detail" data-id="${e.Id}"><strong>${esc(e.Title)}</strong>${icon('chevron')}</button>
        <p class="muted small">${e.Day}　${U.time(e.Start)}　${e.Remind?'提前 '+e.Remind+' 分钟':'开始时提醒'}</p>
        ${e.Notified?`<div class="row"><button data-act="snooze" data-id="${e.Id}" data-n="5" class="btn">5 分钟后</button><button data-act="snooze" data-id="${e.Id}" data-n="15" class="btn">15 分钟后</button></div>`:''}
        ${+e.SnoozeUtc?`<button data-act="snooze" data-id="${e.Id}" data-n="0" class="btn">取消稍后提醒</button>`:''}
      </div>`).join('')||'<p class="empty">还没有设置提醒</p>'}</div>`);
  }
  on('reminders',reminders);
  on('alerts',()=>{
    config({notifications:!state().notifications});
    if(state().notifications)Android.enableNotifications();
    U.schedule();refresh();reminders();
  });
  on('allow',()=>Android.enableNotifications());
  on('snooze',({id,n})=>{change(()=>L.snooze(U.find(id),+n));reminders();});
  on('backup',()=>U.exportText('拾光手机备份-'+L.day()+'.json',JSON.stringify({version:1,book:book()})));
  function restore(data) {
    if(SGSync.busy())throw Error('当前正在同步，请结束后再恢复');
    SGMerge.validate(data);
    if(!confirm('要用这份副本中的 '+data.Items.length+' 项任务、'+data.Habits.length+' 个习惯替换手机数据？自动同步将暂停，当前内容会留作上一次副本。'))return;
    const account=state().account;
    U.accept(data,{account:account?{...account,auto:false,base:null,last:null}:null});
    SGSync.changed();close();toast('已恢复，检查后可手动同步');
  }
  window.mobileFile=(error,text)=>{
    if(error)return toast(error);
    if(text==null)return toast('已导出');
    try {
      const data=JSON.parse(text.replace(/^\uFEFF/,''));
      if(data.version!==1||!data.book)throw Error('请选取拾光手机备份文件');
      restore(data.book);
    } catch(e){toast(e instanceof SyntaxError?'文件格式错误':e.message);}
  };
  on('recovery',()=>restore(state().recovery));
  on('restore',()=>window.Android?Android.importText():$('file').click());
  $('file').addEventListener('change',async e=>{
    const f=e.target.files[0];if(!f)return;
    try{window.mobileFile(null,await f.text());}catch(_){toast('读取文件失败');}
    e.target.value='';
  });
  window.SGSettings={render,reminders};
})();
