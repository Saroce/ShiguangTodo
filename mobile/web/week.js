// Seven local-calendar columns. The event positions mirror src/Week.cs.
(function (root) {
  "use strict";
  const L = root.SGLogic, U = root.SGUI, esc = U.esc;
  const $ = selector => document.querySelector(selector);
  const pad = n => String(n).padStart(2, '0');
  const clock = n => pad(Math.floor(n / 60)) + ':' + pad(Math.floor(n % 60));
  const minutes = d => d.getHours() * 60 + d.getMinutes() + d.getSeconds() / 60;

  // Same shortened VSOP87 series and Beijing solar-term boundaries as
  // src/ChineseCalendar.cs. Cache the crossings for each visited year.
  const series = [
    [175347046,0,0,3341656,4.6692568,6283.07585,34894,4.6261,12566.1517,3497,2.7441,5753.3849,3418,2.8289,3.5231,3136,3.6277,77713.7715,
      2676,4.4181,7860.4194,2343,6.1352,3930.2097,1324,.7425,11506.7698,1273,2.0371,529.691,1199,1.1096,1577.3435,990,5.233,5884.927,
      902,2.045,26.298,857,3.508,398.149,780,1.179,5223.694,753,2.533,5507.553,505,4.583,18849.228,492,4.205,775.523,
      357,2.92,.067,317,5.849,11790.629,284,1.899,796.298,271,.315,10977.079,243,.345,5486.778,206,4.806,2544.314,205,1.869,5573.143,
      202,2.458,6069.777,156,.833,213.299,132,3.411,2942.463,126,1.083,20.775,115,.645,.98,103,.636,4694.003,102,.976,15720.839,
      102,4.267,7.114,99,6.21,2146.17,98,.68,155.42,86,5.98,161000.69,85,1.30,6275.96,85,3.67,71430.7,80,1.81,17260.15,
      79,3.04,12036.46,75,1.76,5088.63,74,3.5,3154.69,74,4.68,801.82,70,.83,9437.76,62,3.98,8827.39,61,1.82,7084.90,
      57,2.78,6286.60,56,4.39,14143.5,56,3.47,6279.55,52,.19,12139.55,52,1.33,1748.02,51,.28,5856.48,49,.49,1194.45,
      41,5.37,8429.24,41,2.4,19651.05,39,6.17,10447.39,37,6.04,10213.29,37,2.57,1059.38,36,1.71,2352.87,36,1.78,6812.77,
      33,.59,17789.85,30,.44,83996.85,30,2.74,1349.87,25,3.16,4690.48],
    [628331966747,0,0,206059,2.678235,6283.07585,4303,2.6351,12566.1517,425,1.59,3.523,119,5.796,26.298,109,2.966,1577.344,
      93,2.59,18849.23,72,1.14,529.69,68,1.87,398.15,67,4.41,5507.55,59,2.89,5223.69,56,2.17,155.42,45,.4,796.30,
      36,.47,775.52,29,2.65,7.11,21,5.34,.98,19,1.85,5486.78,19,4.97,213.3,17,2.99,6275.96,16,.03,2544.31,16,1.43,2146.17,
      15,1.21,10977.08,12,2.83,1748.02,12,3.26,5088.63,12,5.27,1194.45,12,2.08,4694,11,.77,553.57,10,1.3,6286.60,10,4.24,1349.87,
      9,2.70,242.73,9,5.64,951.72,8,5.3,2352.87,6,2.65,9437.76,6,4.67,4690.48],
    [52919,0,0,8720,1.0721,6283.0758,309,.867,12566.152,27,.05,3.52,16,5.19,26.30,16,3.68,155.42,10,.76,18849.23,9,2.06,77713.77,
      7,.83,775.52,5,4.66,1577.34,4,1.03,7.11,4,3.44,5573.14,3,5.14,796.30,3,6.05,5507.55,3,1.19,242.73,3,6.12,529.69,
      3,.31,398.15,3,2.28,553.57,2,4.38,5223.69,2,3.75,.98],
    [289,5.844,6283.076,35,0,0,17,5.49,12566.15,3,5.20,155.42,1,4.72,3.52,1,5.30,18849.23,1,5.97,242.73],
    [114,3.142,0,8,4.13,6283.08,1,3.84,12566.15],
    [1,3.14,0]
  ];
  const termNames = '小寒 大寒 立春 雨水 惊蛰 春分 清明 谷雨 立夏 小满 芒种 夏至 小暑 大暑 立秋 处暑 白露 秋分 寒露 霜降 立冬 小雪 大雪 冬至'.split(' ');
  const years = new Map();
  function longitude(tt) {
    const u = tt / 365250, t = u * 10, rad = Math.PI / 180;
    let lon = 0;
    for (let i = series.length - 1; i >= 0; i--) {
      let sum = 0;
      const a = series[i];
      for (let j = 0; j < a.length; j += 3) sum += a[j] * Math.cos(a[j+1] + a[j+2] * u);
      lon = lon * u + sum;
    }
    const node = (125.04452 - 1934.136261 * t) * rad;
    const sun = (280.4665 + 36000.7698 * t) * rad, moon = (218.3165 + 481267.8813 * t) * rad;
    const nut = -17.2 * Math.sin(node) - 1.32 * Math.sin(2*sun) - .23 * Math.sin(2*moon) + .21 * Math.sin(2*node);
    const r = 1 - .01671 * Math.cos((357.5291 + 35999.0503 * t) * rad);
    return lon / (1e8 * rad) + 180 + (nut - .09033 - 20.4898 / r) / 3600;
  }
  function term(key) {
    const year = +key.slice(0, 4);
    if (!years.has(year)) {
      const terms = new Map(), epoch = Date.UTC(2000, 0, 1, 12);
      const delta = year < 2000 ? 64 + .67 * (year - 2000) :
        year < 2025 ? 64 + .22 * (year - 2000) : 69 + .45 * (year - 2025);
      for (let i = 0; i < termNames.length; i++) {
        let tt = (Date.UTC(year, 0, 1) - epoch) / 86400000 + 5 + i * 365.2422 / 24;
        for (let pass = 0; pass < 6; pass++) {
          const error = longitude(tt) - (285 + i * 15);
          tt -= (error - 360 * Math.round(error / 360)) / .985647;
        }
        const date = new Date(epoch + tt * 86400000 + (28800 - delta) * 1000);
        terms.set(date.toISOString().slice(0, 10), termNames[i]);
      }
      years.set(year, terms);
    }
    return years.get(year).get(key);
  }
  const festivals = {101:'春节', 115:'元宵节', 202:'龙抬头', 505:'端午节', 707:'七夕', 715:'中元节', 815:'中秋节', 909:'重阳节', 1208:'腊八'};
  const holidays = {101:'元旦', 214:'情人节', 308:'妇女节', 312:'植树节', 501:'劳动节', 504:'青年节',
    601:'儿童节', 701:'建党节', 801:'建军节', 910:'教师节', 1001:'国庆节', 1225:'圣诞节'};
  let chinese;
  function readLunar(key) {
    if (chinese === undefined) {
      try {
        chinese = new Intl.DateTimeFormat('zh-CN-u-ca-chinese', {month:'numeric', day:'numeric', timeZone:'Asia/Shanghai'});
        if (chinese.resolvedOptions().calendar !== 'chinese' || !chinese.formatToParts) chinese = null;
      } catch (_) { chinese = null; }
    }
    if (!chinese) return {};
    const parts = chinese.formatToParts(new Date(key + 'T12:00:00+08:00'));
    const value = type => (parts.find(part => part.type === type) || {}).value || '';
    const raw = value('month'), m = Number(raw.replace('闰', '').replace('月', '')), d = +value('day');
    return m >= 1 && m <= 12 && d >= 1 && d <= 30 ? {m, d, leap:raw.startsWith('闰')} : {};
  }
  const captions = new Map();
  function lunar(key) {
    if (!L.validDay(key)) return '';
    if (captions.has(key)) return captions.get(key);
    try {
      const {m, d, leap} = readLunar(key);
      const month = +key.slice(5, 7), date = +key.slice(8);
      let text = !leap && festivals[100 * m + d];
      if (m === 12 && d >= 29 && readLunar(L.add(key, 1)).m === 1) text = '除夕';
      if (!text) text = holidays[100 * month + date];
      if (!text && new Date(key + 'T12:00:00').getDay() === 0) {
        if (month === 5 && date >= 8 && date <= 14) text = '母亲节';
        if (month === 6 && date >= 15 && date <= 21) text = '父亲节';
      }
      if (!text) text = term(key);
      if (!text && d) {
        text = d === 1 ? (leap ? '闰' : '') + '正二三四五六七八九十冬腊'[m - 1] + '月' :
          d === 20 ? '二十' : d === 30 ? '三十' : '初十廿'[Math.floor((d - 1) / 10)] + '一二三四五六七八九十'[(d - 1) % 10];
      }
      if (captions.size >= 2000) captions.clear();
      captions.set(key, text || '');
      return text || '';
    } catch (_) { return ''; }
  }

  function pack(slots) {
    slots.sort((a,b) => a.top - b.top || b.end - a.end);
    const groups = [];
    let current, edges, width = 1;
    for (const slot of slots) {
      if (!current || slot.top >= current.end) {
        current = {top:slot.top, end:slot.end, lanes:0, cells:[]};
        groups.push(current);
        edges = [];
      }
      let lane = edges.findIndex(y => y <= slot.top);
      if (lane < 0) lane = edges.length;
      edges[lane] = slot.end;
      current.end = Math.max(current.end, slot.end);
      current.lanes = edges.length;
      current.cells.push({...slot, lane});
      if (current.lanes <= 4) width = Math.max(width, current.lanes);
    }
    return {groups, width};
  }
  function layout(first, items, now) {
    const days = Array.from({length:7}, (_,i) => ({date:L.add(first,i), all:[], slots:[]}));
    const offset = key => (Date.parse(key) - Date.parse(first)) / 60000;
    const position = d => offset(L.day(d)) + minutes(d);
    for (const e of items) {
      if (e.Inbox || e.Status === 3) continue;
      let begin, finish, actual = true;
      if (L.running(e)) {
        begin = position(new Date(Number(e.Running.slice(0, -4)) - 62135596800000));
        const t = L.timer(e, now);
        finish = position(t.deadline && !t.overtime ? new Date(t.deadline) : now);
      } else if (e.Status === 2 && e.StartedAt && e.DoneAt) {
        begin = position(new Date(e.StartedAt));
        finish = position(new Date(e.DoneAt));
      } else {
        const pos = offset(e.Day);
        if (e.Start < 0) {
          if (pos >= 0 && pos < 7 * 1440) days[pos / 1440].all.push(e);
          continue;
        }
        actual = false;
        begin = pos + e.Start;
        finish = begin + e.Estimate;
      }
      // Endpoints are exclusive. An instant task remains visible on its own day.
      finish = Math.max(finish, begin + .001);
      for (let i = Math.max(0, Math.floor(begin/1440)); i < 7 && i*1440 < finish; i++) {
        const from = Math.max(0, begin - i*1440), to = Math.min(1440, finish - i*1440);
        const end = Math.min(1440, Math.max(to, from + 26));
        days[i].slots.push({e, actual, from, to, top:Math.min(from, end - 26), end,
          continuation:begin < i*1440, continues:finish > (i+1)*1440});
      }
    }
    for (const item of days) Object.assign(item, pack(item.slots));
    return days;
  }
  const defaultHint = '点空白新增 · 时间取整到 15 分钟';
  let current, previous;
  function timed(date, colors) {
    let html = '';
    for (const g of date.groups) {
      if (g.lanes > 4) {
        html += '<button class="sg-slot" data-act="wk-list" data-day="' + date.date +
          '" style="top:' + g.top + 'px;height:' + (g.end-g.top) + 'px">' + g.cells.length + ' 项重叠</button>';
        continue;
      }
      for (const cell of g.cells) {
        const {e, top, end, lane, from, to, continuation, continues} = cell;
        const color = colors.get(e.Cat) || 'var(--accent)';
        const time = (continuation ? '前日' : clock(from)) + '–' + (continues ? '次日' : clock(to));
        const style = 'top:' + top + 'px;height:' + (end-top) + 'px;left:' + (lane*100/g.lanes) +
          '%;width:' + (100/g.lanes) + '%;border-color:' + color;
        const status = L.running(e) ? '▶ ' : e.Status === 2 ? '✓ ' : '';
        const title = status + (continuation ? '↳ ' : '') + e.Title + (continues ? ' ↘' : '');
        html += '<button class="sg-slot' + (e.Status === 2 ? ' wk-done' : '') +
          '" data-act="wk-task" data-id="' + esc(e.Id) + '" style="' + esc(style) +
          '" aria-label="' + esc(time + ' ' + title) + '"><b>' + esc(title) + '</b>' +
          (end-top >= 39 ? '<small>' + (g.lanes === 1 ? time : clock(from)) + '</small>' : '') + '</button>';
      }
    }
    return html;
  }
  function render(selected, filteredItems) {
    const old = $('.sg-week');
    previous = old && old.dataset.selected === selected ? {top:old.scrollTop, left:old.scrollLeft} : null;
    const now = new Date(), today = L.day(now), first = L.monday(selected);
    const colors = new Map(U.book().Categories.map(c => [c.Id,c.Color]));
    const days = layout(first, filteredItems, now);
    current = {days, colors, first, items:filteredItems, minute:minutes(now) | 0, moving:false, target:null};
    let html = '<div class="wk-board"><div class="sg-week" data-selected="' + esc(selected) + '">' +
      '<div class="times"><header><button data-act="wk-mode" aria-pressed="false">改期</button>' +
      '<small>全天</small></header><div class="sg-daycol">';
    for (let h = 0; h < 24; h++) html += '<span>' + pad(h) + ':00</span>';
    html += '</div></div>';
    days.forEach((item, i) => {
      const d = item.date;
      const label = item.all.length ? item.all.length + ' · ' + item.all[0].Title : '＋';
      html += '<section data-day="' + d + '" class="' + (d === today ? 'wk-today ' : '') +
        (d === selected ? 'wk-selected' : '') + '" style="min-width:' + Math.max(96, item.width * 57) + 'px">' +
        '<header><button data-act="wk-day" data-day="' + d + '"><strong>周' + '一二三四五六日'[i] +
        ' · ' + +d.slice(-2) + '</strong></button><button data-act="wk-all" data-day="' + d +
        '" aria-label="' + d + ' 全天 ' + item.all.length + ' 项">' + esc(label) + '</button></header>' +
        '<div class="sg-daycol"><button class="wk-add" data-act="wk-add" data-day="' + d +
        '" aria-label="' + d + ' 新增任务"></button><div class="wk-cards">' + timed(item,colors) + '</div>' +
        (d === today ? '<i class="sg-now"></i>' : '') + '</div></section>';
    });
    return html + '</div><div class="wk-hint muted small" role="status">' + defaultHint + '</div></div>';
  }
  function afterRender(selected) {
    const board = $('.sg-week');
    if (!board) return;
    const col = board.querySelector('section[data-day="' + selected + '"]');
    const header = board.querySelector('header').offsetHeight;
    const gutter = board.querySelector('.times').offsetWidth;
    board.scrollTop = previous ? previous.top :
      Math.max(0, minutes(new Date()) - (board.clientHeight - header)/2);
    if (col) board.scrollLeft = previous ? previous.left : Math.max(0, col.offsetLeft - gutter -
      (board.clientWidth - gutter - col.offsetWidth)/2);
    // Capture the actual tap before the app's delegated click handler runs.
    board.addEventListener('click', event => {
      const el = event.target.closest('.wk-add');
      if (!el) return;
      const box = el.getBoundingClientRect();
      const at = event.detail ? 1440 * (event.clientY - box.top) / box.height : 540;
      el.dataset.minute = Math.max(0, Math.min(1425, Math.round(at / 15) * 15));
    }, true);
    tick();
  }
  function tick() {
    const board = $('.sg-week');
    if (!board || !current) return;
    const now = new Date(), pos = minutes(now), red = board.querySelector('.sg-now');
    if (red) red.style.top = Math.min(pos, 1438) + 'px';
    if (current.minute === Math.floor(pos)) return;
    current.minute = Math.floor(pos);
    const active = L.active(U.book());
    if (!active || !L.running(active)) return;
    // Refresh the live interval without replacing the scroll container.
    current.days = layout(current.first, current.items, now);
    board.querySelectorAll('section').forEach((column, i) => {
      const item = current.days[i];
      column.querySelector('.wk-cards').innerHTML = timed(item, current.colors);
      column.style.minWidth = Math.max(96, item.width * 57) + 'px';
    });
    highlight();
  }
  function highlight() {
    const button = $('[data-act="wk-mode"]');
    button.textContent = current.moving ? '取消' : '改期';
    button.setAttribute('aria-pressed', String(current.moving));
    $('.wk-hint').textContent = !current.moving ? defaultHint : current.target ?
      '点空白安排「' + current.target.Title + '」，点全天栏可清除时刻' : '先选一项待办，再点目标时段';
    $('.sg-week').querySelectorAll('.sg-slot').forEach(el =>
      el.classList.toggle('wk-target', !!current.target && current.target.Id === el.dataset.id));
  }
  U.on('wk-mode', () => {
    current.moving = !current.moving;
    current.target = null;
    highlight();
    if (current.moving) U.toast('点选一项待办，再点目标时段');
  });
  U.on('wk-day', ({day}) => root.SGPlanner.pick(day));
  U.on('wk-task', ({id}) => {
    if (!current.moving) return root.SGTasks.detail(id);
    const e = U.book().Items.find(t => t.Id === id);
    if (!e || e.Status >= 2 || L.running(e)) throw Error('请选择未完成且未计时的任务');
    current.target = e;
    U.close();
    highlight();
    U.toast('点目标时段，或点全天栏');
  });
  function destination(day, minute) {
    if (!current.moving) return root.SGTasks.edit(null, {Day:day, Start:minute});
    const target = current.target;
    if (!target) return U.toast('请先选择要改期的任务');
    if (minute < 0 && target.Remind >= 0 && !confirm('移至全天会关闭原计划提醒，继续吗？')) return;
    U.change(b => {
      const e = b.Items.find(t => t.Id === target.Id);
      if (!e || L.running(e) || e.Status >= 2) throw Error('任务已变化，请重新选择');
      L.move(e, day, minute);
    }, '已改至 ' + day + (minute < 0 ? ' 全天' : ' ' + clock(minute)));
  }
  function showList(day, allOnly) {
    const item = current.days.find(d => d.date === day);
    if (!item) return;
    const rows = item.all.map(e => [e, '全天']);
    if (!allOnly) for (const s of item.slots) rows.push([s.e, clock(s.from) + '–' + clock(s.to)]);
    const html = rows.map(([e, label]) =>
      '<button class="sg-action" data-act="wk-task" data-id="' + esc(e.Id) + '"><small class="muted">' +
      label + '</small><span>' + esc(e.Title) + '</span>' + U.icon('chevron', 16) + '</button>').join('');
    U.sheet(day + (allOnly ? ' 全天' : ' 日程'), html + (!current.moving ?
      '<button class="primary" data-act="wk-new" data-day="' + day + '">添加全天任务</button>' : ''));
  }
  U.on('wk-list', ({day}) => showList(day, false));
  U.on('wk-all', ({day}) => {
    if (current.target || !current.days.some(d => d.date === day && d.all.length)) return destination(day, -1);
    showList(day, true);
  });
  U.on('wk-add', ({day, minute}) => destination(day, Number(minute)));
  U.on('wk-new', ({day}) => destination(day, -1));
  root.SGWeek = {render, afterRender, tick, lunar};
})(globalThis);
