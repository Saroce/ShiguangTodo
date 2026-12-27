(() => {
  'use strict';
  const L = window.SGLogic, $ = id => document.getElementById(id);
  const esc = v => String(v == null ? '' : v).replace(/[&<>"']/g, c => ({
    '&':'&amp;', '<':'&lt;', '>':'&gt;', '"':'&quot;', "'":'&#39;'
  })[c]);
  const icons = {
    plus:'M12 5v14M5 12h14', check:'m5 12 4 4L19 6', close:'M6 6l12 12M18 6 6 18',
    chevron:'m9 6 6 6-6 6', left:'m15 6-6 6 6 6', right:'m9 6 6 6-6 6', arrow:'M4 12h16m-7-7 7 7-7 7',
    play:'M7 4.8v14.4L19 12Z', star:'m12 3 2.9 6.1 6.6.8-4.8 4.6 1.2 6.5-5.9-3.1L6.1 21l1.2-6.5-4.8-4.6 6.6-.8Z',
    more:'M5 12h.1M12 12h.1M19 12h.1', edit:'m15 5 4 4m-15 11 5-1L21 7l-4-4L5 15Z',
    trash:'M4 6h16M9 6V3h6v3M6 6l1 15h10l1-15M10 10v7m4-7v7',
    calendar:'M5 5h14q2 0 2 2v12q0 2-2 2H5q-2 0-2-2V7q0-2 2-2ZM7 3v4m10-4v4M3 10h18M8 15h3',
    clock:'M21 12a9 9 0 1 1-18 0 9 9 0 1 1 18 0M12 7v5l3 2',
    list:'M10 6h10M10 12h10M10 18h10M4 6l1 1 2-2m-3 7 1 1 2-2m-3 7h2',
    search:'M17 10a7 7 0 1 1-14 0 7 7 0 1 1 14 0m-2 5 6 6',
    filter:'M4 8h4m4 0h8M4 16h8m4 0h4M8 6h4v4H8Zm4 8h4v4h-4Z',
    settings:'M20 12v2l-2 .5-1 2 1 2-3 2-1.7-1.5h-2.6L9 20.5l-3-2 1-2-1-2L4 14v-4l2-.5 1-2-1-2 3-2L10.7 5h2.6L15 3.5l3 2-1 2 1 2 2 .5ZM15 12a3 3 0 1 1-6 0 3 3 0 1 1 6 0',
    download:'M12 3v12m-5-5 5 5 5-5M4 16v4h16v-4',
    refresh:'M20 10a8 8 0 0 0-14-3L4 10m0-5v5h5m-5 4a8 8 0 0 0 14 3l2-3m0 5v-5h-5',
    stats:'M5 19v-6m7 6V5m7 14V9', habit:'M4 21c0-8 9-6 15-16M7 15C-1 2 15 5 20 3c0 13-3 18-13 12Z',
    inbox:'M3 13l3-9h12l3 9v7H3Zm0 0h6l1 3h4l1-3h6',
    undo:'M4 10h10a6 6 0 0 1 0 12h-2M9 5l-5 5 5 5', bell:'M5 10a7 7 0 0 1 14 0l2 7H3Zm5 10q2 2 4 0'
  };
  const icon = (key,size=20) => `<svg width="${size}" height="${size}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="${key==='more'?4:1.85}" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="${icons[key] || icons.chevron}"/></svg>`;
  const nav = [['plan','日程','calendar'],['list','清单','list'],['habits','习惯','habit'],['stats','统计','stats'],['settings','设置','settings']];
  let state, page = 'plan', selected = L.day(), last = selected, toastHandle, generation = 0;
  const undo = [], actions = new Map();
  const on = (name,fn) => actions.set(name,fn);
  const book = () => state.book;
  const find = id => book().Items.find(e=>e.Id===id);
  const fail = error => toast(error.message || '操作失败，请重试');
  const overlay = $('overlay');
  const opened = () => !overlay.hidden;
  function toast(message) {
    clearTimeout(toastHandle);
    $('toast').textContent = message; $('toast').hidden = false;
    toastHandle = setTimeout(()=>$('toast').hidden = true,3500);
  }
  function sheet(title,html) {
    $('toast').hidden=true;
    $('sheetTitle').textContent = title; $('sheetBody').innerHTML = html;
    overlay.hidden = false; document.body.classList.add('locked');
    $('sheetBody').scrollTop = 0;
  }
  function close() {
    document.activeElement.blur();
    overlay.hidden = true; document.body.classList.remove('locked'); $('sheetBody').textContent='';
  }
  const key = 'sg.mobile.1';
  function save(next) {
    const json = JSON.stringify(next);
    if (window.Android) {
      if (!Android.writeData(json)) throw Error('本机保存失败，请检查存储空间');
    } else localStorage.setItem(key,json);
    state = next;
  }
  function config(patch) { save({...state,...patch}); }
  function remember(old) {
    undo.push(old);
    while (undo.length > 15 || undo.length > 1 && undo.reduce((n,s)=>n+s.length,0)>4000000) undo.shift();
  }
  function change(fn,message='',history=true) {
    const before = JSON.stringify(book());
    try {
      fn(book()); SGMerge.validate(book());
      if (before===JSON.stringify(book())) return;
      save(state);
    } catch(e) {state.book=JSON.parse(before);throw e;}
    generation++;
    if (history) remember(before); else undo.length = 0;
    schedule(); render();
    if (message) toast(message);
    SGSync.changed();
  }
  function accept(next, extra) {
    SGMerge.validate(next);
    const old = JSON.stringify(book());
    if (old === JSON.stringify(next)) { config(extra); return; }
    save({...state,...extra,book:next,recovery:book()});
    generation++; undo.length = 0;
    schedule(); render();
  }
  function exportText(name,text) {
    if (window.Android) return Android.exportText(name,text);
    const a = document.createElement('a');
    a.href=URL.createObjectURL(new Blob([text],{type:'application/octet-stream'})); a.download=name; a.click();
    setTimeout(()=>URL.revokeObjectURL(a.href),30000);
  }
  const time = n => String(Math.floor(n/60)).padStart(2,'0')+':'+String(n%60).padStart(2,'0');
  function card(e) {
    const cat = book().Categories.find(c=>c.Id===e.Cat), done = e.Status>=2, today=L.day();
    const meta = [`<span><i class="sg-dot" style="background:var(--cat)"></i>${esc(cat.Name)}</span>`];
    if (e.Inbox) meta.push('收件箱');
    else {
      if (page!=='plan' || e.Day!==selected) meta.push(e.Day.slice(5).replace('-','/'));
      if (e.Start>=0) meta.push(time(e.Start));
    }
    if (e.Estimate) meta.push(e.Estimate+' 分钟');
    if (e.Steps.length) meta.push('步骤 '+e.Steps.filter(s=>s.Done).length+'/'+e.Steps.length);
    if (e.DueDay && !done) meta.push(`<span class="${e.DueDay<today?'danger':''}">${e.DueDay.slice(5)} 截止</span>`);
    if (e.Status===1) meta.push(L.running(e)?'计时中':'进行中');
    if (e.Status===3) meta.push('已取消');
    return `<article class="sg-card ${done?'done':''}" style="--cat:${cat.Color}">
      <button data-act="status" data-id="${e.Id}" aria-label="${done?'重新打开':'完成'} ${esc(e.Title)}" class="mark"><span>${done?icon(e.Status===3?'close':'check',16):''}</span></button>
      <button class="body" data-act="detail" data-id="${e.Id}"><strong>${e.FocusDay===today?'<span style="color:var(--orange)">'+icon('star',16)+'</span> ':''}${e.Priority?'<span class="danger">! </span>':''}${esc(e.Title)}</strong>
      <span class="meta">${meta.map(t=>'<span>'+t+'</span>').join('')}</span></button>
      <button class="go" data-act="${done||L.running(e)?'detail':'start'}" data-id="${e.Id}" aria-label="${done||L.running(e)?'详情':'开始计时'}">${icon(done?'chevron':L.running(e)?'clock':'play')}</button>
    </article>`;
  }
  function mini() {
    const e=L.active(book());
    document.body.classList.toggle('timing',!!e);
    $('mini').innerHTML=e?`<button data-act="detail" data-id="${e.Id}">${esc(e.Title)}</button><b id="timeLeft"></b><button class="circle" data-act="status" data-id="${e.Id}" aria-label="结束并完成">${icon('check')}</button>`:'';
    timer(e);
  }
  function timer(e) {
    if (!e || !$('timeLeft')) return;
    if (!L.running(e)) { $('timeLeft').textContent='进行中'; return; }
    const info=L.timer(e), phase=info.phase;
    const n = phase ? phase.remaining : Math.abs(info.left===null?info.total:info.left);
    $('timeLeft').textContent=(phase?phase.label+' ':info.overtime?'+':'')+time(n);
  }
  function render() {
    const dark=state.theme==='dark' || state.theme==='auto' && (window.Android && Android.systemDark?
      Android.systemDark():matchMedia('(prefers-color-scheme: dark)').matches);
    if(window.Android && Android.setDark)Android.setDark(dark);
    document.documentElement.classList.toggle('dark', dark);
    document.querySelector('meta[name=theme-color]').content=dark?'#121b1a':'#f4f6f3';
    $('page').innerHTML=({plan:SGPlanner.render,list:SGTasks.list,habits:SGReports.habits,stats:SGReports.stats,settings:SGSettings.render})[page]();
    $('nav').innerHTML=nav.map(([name,label,glyph])=>`<button data-act="nav" data-page="${name}" class="${name===page?'current':''}"><span>${icon(glyph,21)}</span>${label}</button>`).join('');
    mini();
    if (page==='plan') SGPlanner.afterRender();
  }
  function go(name,date) {
    if(date && !L.validDay(date)) throw Error('该日期超出显示范围');
    if(date) selected=date;
    close(); page=name; render(); window.scrollTo(0,0);
  }
  function schedule() {
    if (!window.Android || !Android.schedule) return;
    try {
      const alarms=[], now=Date.now();
      for (const e of state.notifications?book().Items:[]) {
        if(e.Status>=2) continue;
        if(!e.Inbox && e.Start>=0 && e.Remind>=0 && (!e.Notified || +e.SnoozeUtc)) {
          const at=+e.SnoozeUtc? Number(e.SnoozeUtc.slice(0,-4))-62135596800000:
            new Date(e.Day+'T00:00:00').setMinutes(e.Start-e.Remind);
          if(at>now) alarms.push({id:e.Id,title:e.Title,at,body:time(e.Start)+' · 计划提醒'});
        }
        if(L.running(e)) {
          const at=L.timer(e).deadline;
          if(at>now) alarms.push({id:'timer-'+e.Id,title:e.Title,at,body:'计划专注时长已到'});
        }
      }
      if(Android.schedule(JSON.stringify(alarms.sort((a,b)=>a.at-b.at).slice(0,64)))===false && state.notifications)
        toast('系统提醒安排失败，请检查系统权限和可用空间');
    } catch (_) {toast('系统提醒未能安排，可在设置中检查权限');}
  }
  let asked='',statsMinute=0;
  function tick() {
    if(document.hidden) return;
    const today=L.day();
    if(today!==last) {
      if(selected===last) selected=today;
      last=today; render(); schedule();
    }
    const e=L.active(book());
    if(e && L.running(e)) {
      if(page==='stats' && !opened() && statsMinute!==Math.floor(Date.now()/60000)){
        statsMinute=Math.floor(Date.now()/60000); render();
      }
      const t=L.timer(e);
      if(t.deadline && Date.now()>=t.deadline && e.TimerMode===0) {
        change(b=>L.completeDue(b),'计时完成 · '+e.Title,false);
      } else if(e.TimerMode===2 && t.overtime && asked!==e.Id+t.deadline && !opened()) {
        asked=e.Id+t.deadline; SGTasks.detail(e.Id);
      }
    }
    const due=L.dueReminders(book());
    if(due.length) {
      change(()=>due.forEach(item=>L.notified(item)),'计划提醒 · '+due.map(t=>t.Title).join('、'),false);
      if(!opened()) SGSettings.reminders();
    }
    timer(L.active(book())); SGTasks.tick(); SGPlanner.tick();
  }
  on('close',close); on('nav',d=>go(d.page)); on('detail',d=>SGTasks.detail(d.id));
  on('status',d=>change(b=>{const e=find(d.id); L.status(b,e,e.Status>=2?0:2);}));
  on('start',d=>SGTasks.start(d.id,book().UsePomodoro));
  on('undo',()=>{
    if(!undo.length) return toast('当前没有可以撤销的操作');
    const previous=JSON.parse(undo[undo.length-1]);
    save({...state,book:previous}); undo.pop(); generation++; schedule(); render(); SGSync.changed(); toast('已撤销');
  });
  document.addEventListener('click',async event=>{
    const el=event.target.closest('[data-act]');
    if(event.target===overlay) return close();
    if (!el || el.disabled) return;
    const handler=actions.get(el.dataset.act);
    if(handler) {event.preventDefault();try {await handler(el.dataset,el);} catch(error){fail(error);}}
  });
  window.mobileBack=()=>{if(opened())close();else if(page!=='plan')go('plan');else return false;return true;};
  document.addEventListener('keydown',e=>{if(e.key==='Escape' && opened()) close();});
  window.SGUI={book,selected:()=>selected,page:()=>page,go,render,change,toast,esc,icon,sheet,close,opened,card,on,exportText,
    config,accept,state:()=>state,generation:()=>generation,canUndo:()=>undo.length>0,find,time,schedule};
  document.addEventListener('DOMContentLoaded',()=>{
    try {
      const raw=window.Android?Android.readData():localStorage.getItem(key)||'';
      if(raw===null) throw Error('无法读取本机文件');
      state=raw?JSON.parse(raw):{version:1,book:L.newBook(),theme:'auto',notifications:false};
      if(state.version!==1) throw Error('数据版本不兼容');
      SGMerge.validate(book());
      if(!raw) save(state);
      $('close').innerHTML=icon('close'); render(); schedule();
    } catch(error) {
      $('page').innerHTML='<h2>未能打开拾光</h2><p>'+esc(error.message)+'</p><p>已停止写入，请保留应用数据并检查版本与存储权限。</p>';
      return;
    }
    const pulse=()=>{try{tick();SGSync.tick();}catch(error){fail(error);}};
    pulse(); setInterval(pulse,1000);
    document.addEventListener('visibilitychange',()=>{if(!document.hidden) pulse();});
    window.mobileThemeChanged=()=>{if(state.theme==='auto')render();};
    const media=matchMedia('(prefers-color-scheme: dark)');
    if(media.addEventListener)media.addEventListener('change',window.mobileThemeChanged);
    else media.addListener(window.mobileThemeChanged);
  });
})();
