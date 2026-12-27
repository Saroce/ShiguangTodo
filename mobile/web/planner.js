(() => {
  'use strict';
  const U=SGUI,L=SGLogic,{book,selected,go,on,render:refresh,card,esc,icon,time}=U;
  const labels='一二三四五六日', names=['日','周','月'];
  let view=0, category='', draft='', expanded=false;
  function pick(day) {view=0;go('plan',day);}
  function calendar(items,day) {
    const first=day.slice(0,7)+'-01', start=L.monday(view===2?first:day);
    const count=view===2?Math.ceil((1+(Date.parse(L.add(L.addMonths(first,1),-1))-Date.parse(start))/86400000)/7)*7:7;
    const byDay=new Map();
    for(const item of items) {
      if(item.Inbox || item.Status>=2) continue;
      if(!byDay.has(item.Day)) byDay.set(item.Day,new Set());
      byDay.get(item.Day).add(book().Categories.find(c=>c.Id===item.Cat).Color);
    }
    let html='';
    if(view===2)html+=Array.from(labels,c=>`<div class="small muted">${c}</div>`).join('');
    for(let i=0;i<count;i++) {
      const d=L.add(start,i),dots=Array.from(byDay.get(d)||[]).slice(0,3);
      html+=`<button class="sg-date ${d===L.day()?'today':''} ${d===day?'sel':''} ${view===2 && d.slice(0,7)!==day.slice(0,7)?'dim':''}" data-act="pick" data-id="${d}" aria-label="${d}">
       ${view===0?labels[i]:''}<b>${+d.slice(-2)}</b>${view===2?SGWeek.lunar(d):''}
       <span class="sg-mark">${dots.map(c=>`<i style="color:${d===day?'currentColor':c}"></i>`).join('')}</span></button>`;
    }
    return `<div class="sg-month sg-grid">${html}</div>`;
  }
  function progress(items,day) {
    const planned=items.filter(e=>e.Status!==3), done=planned.filter(e=>e.Status===2).length;
    const total=planned.reduce((s,e)=>s+e.Estimate,0), left=planned.length-done;
    const title=day===L.day()?'今日':day===L.add(L.day(),1)?'明日':'当日';
    return `<div class="sg-summary">
      <svg viewBox="0 0 220 125" preserveAspectRatio="xMaxYMax slice" aria-hidden="true">
        <defs><linearGradient id="mist"><stop stop-color="#125f54"/><stop offset="1" stop-color="#3b8b78"/></linearGradient></defs>
        <rect width="220" height="125" fill="url(#mist)"/>
        <circle cx="157" cy="53" r="26" fill="#ffda8a"/>
        <path d="M2 101Q47 97 85 71T156 74Q190 93 220 76V125H2Z" fill="#70ae96"/>
        <path d="M0 93Q49 65 110 91Q138 107 167 76T220 54V125H0Z" fill="#36806c"/>
        <path d="M0 102Q63 85 108 103T220 79V125H0Z" fill="#205c52"/>
        <path d="M22 125Q65 86 143 111T228 97V125" fill="#164d45"/>
        <path d="M75 37q7-2 12 4q1-7 10-8m-2 15q4-1 7 2q1-4 6-5" stroke="#d4f0d9" stroke-width="1.7" stroke-linecap="round" fill="none"/>
      </svg>
      <h2>${title}完成</h2><b>${done}</b><small>/ ${planned.length} 项</small>
      <p>${planned.length?(left?'剩余 '+left+' 项':'全部完成')+'　·　预计 '+(total>=60?Math.floor(total/60)+' 小时 ':'')+(total%60||!total?total%60+' 分钟':''):'还没有安排，记下第一件事吧'}</p>
    </div>`;
  }
  function order(e) {
    return [e.Status>=2?3:L.running(e)?0:e.Status===1?1:2,e.Order||1e9,1-e.Priority,e.Start<0?1441:e.Start];
  }
  function sorted(items) {
    return items.sort((a,b)=>{const x=order(a),y=order(b);for(let i=0;i<x.length;i++)if(x[i]!==y[i])return x[i]-y[i];return 0;});
  }
  function render() {
    const b=book(),d=selected(),today=L.day(),m=L.monday(d);
    if(!b.Categories.some(c=>c.Id===category)) category='';
    const source=b.Items.filter(e=>!category || e.Cat===category);
    const planned=sorted(source.filter(e=>!e.Inbox && e.Day===d));
    const focus=d===today?sorted(source.filter(e=>e.FocusDay===today && e.Status!==3)):[];
    const rest=planned.filter(e=>!focus.includes(e));
    const finished=rest.filter(e=>e.Status>=2);
    const visible=U.state().fold?rest.filter(e=>e.Status<2):rest;
    const night=source.filter(e=>!e.Inbox && e.Day<today && e.Status===0);
    const label=view===1?m.slice(5).replace('-','/')+' – '+L.add(m,6).slice(5).replace('-','/'):d.slice(0,4)+' 年 '+Number(d.slice(5,7))+' 月';
    const controls=`<div class="sg-bar">
      <h1>${d===today?'今天':+d.slice(5,7)+'月'+Number(d.slice(8))+'日'}</h1>
      ${U.canUndo()?`<button class="circle" aria-label="撤销" data-act="undo">${icon('undo',18)}</button>`:''}
      <button data-act="sync-open" class="circle" aria-label="手机同步" style="color:${SGSync.warning()?'var(--red)':'var(--muted)'}">${icon('refresh',18)}</button>
      <div class="sg-switch">${names.map((name,i)=>`<button data-act="view" data-id="${i}" class="${i===view?'active':''}">${name}</button>`).join('')}</div>
    </div>`;
    const period=`<div class="between">
      <button type="button" data-act="jump" class="row"><strong>${label}</strong>${icon('calendar',16)}</button>
      <div class="row"><button data-act="step" data-id="-1" class="circle" aria-label="上期">${icon('left',17)}</button>
      <button data-act="today" style="color:var(--accent);font-weight:600;font-size:13px">今天</button>
      <button data-act="step" data-id="1" class="circle" aria-label="下期">${icon('right',17)}</button></div>
    </div>`;
    const filter=`<div class="chips"><button class="chip ${!category?'active':''}" data-act="category" data-id="">全部</button>${b.Categories.map(c=>`<button class="chip ${category===c.Id?'active':''}" data-act="category" data-id="${c.Id}"><i class="sg-dot" style="background:${c.Color}"></i>${esc(c.Name)}</button>`).join('')}</div>`;
    const hidden=category?b.Items.filter(e=>!e.Inbox && e.Cat!==category && (view===1?e.Day>=m&&e.Day<L.add(m,7):view===2?e.Day.slice(0,7)===d.slice(0,7):e.Day===d)).length:0;
    return controls+`<div class="stack">
      ${period}
      ${view===1?'':calendar(source,d)}
      ${view===0?progress(planned,d):''}
      <div class="sg-quick"><input id="quick" autocomplete="off" enterkeyhint="done" placeholder="快速添加，如 明天 9点 阅读 30分钟" aria-label="快速添加" maxlength="120" value="${esc(draft)}">
        <button data-act="quick" class="primary" aria-label="新建任务">${icon('plus',24)}</button></div>
      ${filter}
      ${hidden?`<button class="muted small" data-act="category" data-id="">已隐藏其他分类的 ${hidden} 项　·　显示全部</button>`:''}
      ${view===1?SGWeek.render(d,source):`
        ${focus.length?`<div class="between sg-head"><h3>今日重点</h3><span class="muted small">${focus.length} / 3</span></div>${focus.map(card).join('')}`:''}
        <div class="between sg-head"><h3>${d===today?'今日':Number(d.slice(-2))+' 日'}安排${focus.length?' · 其他':''} <span class="muted small">${rest.length}</span></h3>
        <div class="row">${planned.filter(e=>e.Status===0).length>1?'<button data-act="arrange">排序</button>':''}
        <button class="row" data-act="inbox">${icon('inbox',17)}收件箱 ${b.Items.filter(e=>e.Inbox&&e.Status<2).length}</button></div></div>
        ${visible.map(card).join('')||(!finished.length?`<button data-act="quick" class="panel empty">${icon('plus',17)} 为这一天添加任务</button>`:'')}
        ${finished.length?`<button class="btn muted" data-act="fold">${U.state().fold?'显示':'收起'}已结束的 ${finished.length} 项</button>`:''}
        ${d===today && night.length?`<div class="panel stack"><button data-act="past" class="between">过期待办 · ${night.length} 项 ${icon('chevron')}</button>
           ${expanded?`<button class="btn" data-act="carry">全部移至今天</button>${sorted(night).map(card).join('')}`:''}</div>`:''}`}
    </div>`;
  }
  function add() {
    const title=draft.trim(), day=selected(), cat=category || book().Categories[0].Id;
    if(!title) return SGTasks.edit(null,{Day:day,Cat:cat});
    const parsed=L.parse(title,day);
    if(parsed) {
      const message=parsed.Day+' '+(parsed.Start>=0?time(parsed.Start):'全天')+' · '+parsed.Estimate+' 分钟\n'+parsed.Title;
      if(!confirm('按识别结果添加？取消后可编辑原文。\n\n'+message)) return SGTasks.edit(null,{Title:title,Day:day,Cat:cat});
    }
    const patch=parsed || {Title:title,Day:day};
    const keep=draft;draft='';
    try {
      U.change(b=>{const e=L.entry(b,{...patch,Cat:cat});L.record(e,'新建任务');b.Items.push(e);},'已添加到 '+patch.Day);
    } catch(e) {draft=keep;throw e;}
    if(day!==patch.Day) pick(patch.Day);
  }
  document.addEventListener('input',e=>{if(e.target.id==='quick') draft=e.target.value;});
  document.addEventListener('keydown',e=>{if(e.target.id==='quick' && e.key==='Enter' && !e.isComposing) document.querySelector('[data-act=quick]').click();});
  on('quick',add); on('category',d=>{category=d.id;refresh();});
  on('fold',()=>{U.config({fold:!U.state().fold});refresh();});
  function movable() {
    return sorted(book().Items.filter(e=>!e.Inbox && e.Status===0 && e.Day===selected()));
  }
  function arrange() {
    const list=movable();
    U.sheet('调整当天排序',`<div class="stack"><p class="small muted">可调整当天所有分类的未开始任务。今日重点仍会单独列出。</p>
      ${list.map((e,i)=>`<div class="between"><span>${esc(e.Title)}</span>
      <div class="row" style="flex:none">${[-1,1].map(dir=>`<button class="circle" data-act="shift" data-id="${e.Id}" data-dir="${dir}"
        aria-label="${dir<0?'上移':'下移'}" ${!list[i+dir]?'disabled':''} style="transform:rotate(${dir*90}deg)">${icon('right')}</button>`).join('')}</div></div>`).join('')}
      <button class="primary" data-act="close">完成排序</button></div>`);
  }
  on('arrange',arrange);
  on('shift',({id,dir})=>{
    const list=movable(), i=list.findIndex(e=>e.Id===id), j=i+Number(dir);
    if(i<0 || !list[j])return;
    const sheet=document.getElementById('sheetBody'),top=sheet.scrollTop;
    U.change(()=>{
      L.record(list[i],'调整当天排序');
      [list[i],list[j]]=[list[j],list[i]];
      list.forEach((e,n)=>e.Order=n+1);
    });
    arrange();sheet.scrollTop=top;
  });
  on('past',()=>{expanded=!expanded;refresh();});
  on('carry',()=>{
    if(!confirm('将当前分类中过期且未开始的任务全部移到今天？原截止日期会保留。'))return;
    U.change(b=>b.Items.filter(e=>e.Status===0 && !e.Inbox && e.Day<L.day() && (!category || e.Cat===category)).forEach(e=>L.move(e,L.day())),'已移至今天');
  });
  on('inbox',()=>{SGTasks.selectList('inbox');go('list');});
  on('pick',d=>go('plan',d.id)); on('today',()=>go('plan',L.day()));
  on('step',d=>go('plan',view===2?L.addMonths(selected(),+d.id):L.add(selected(),7*d.id)));
  on('view',d=>{view=+d.id;refresh();});
  on('jump',()=>U.sheet('选择日期',`<div class="stack"><input id="jump-date" type="date" value="${selected()}" min="1902-01-01" max="2099-12-31"><button class="primary" data-act="jump-ok">查看日程</button></div>`));
  on('jump-ok',()=>{const date=document.getElementById('jump-date').value;if(L.validDay(date))go('plan',date);});
  function clearDraft() {
    draft='';
    const input=document.getElementById('quick');
    if(input) input.value='';
  }
  window.SGPlanner={render,pick,clearDraft,afterRender(){if(view===1)SGWeek.afterRender(selected());},tick(){if(view===1 && U.page()==='plan')SGWeek.tick();}};
})();
