(() => {
  'use strict';
  const L = window.SGLogic;
  const weekNames = Array.from('一二三四五六日');
  const states = ['未开始', '进行中', '已完成', '已取消'];
  const monthStart = date => date.slice(0, 7) + '-01';
  const monthEnd = date => L.add(L.addMonths(monthStart(date), 1), -1);
  const distance = (a, b) => (Date.parse(b) - Date.parse(a)) / 86400000;
  const md = date => Number(date.slice(5, 7)) + '/' + Number(date.slice(8));
  const ym = date => date.slice(0, 4) + '年' + Number(date.slice(5, 7)) + '月';
  const span = (a, b) => a === b ? a : a.slice(0, 4) + ' 年 ' + md(a) + ' – ' +
    (a.slice(0, 4) === b.slice(0, 4) ? '' : b.slice(0, 4) + ' 年 ') + md(b);
  const color = cat => /^#[a-f0-9]{6}$/i.test(cat.Color) ? cat.Color : 'var(--accent)';
  // Match the desktop's midpoint-to-even rounding (e.g. one of eight = 12%).
  const rounded = x => {
    const lo = Math.floor(x);
    return x - lo === 0.5 ? lo + Math.abs(lo % 2) : Math.round(x);
  };
  const pct = (a, b) => b ? rounded(100 * a / b) + '%' : '—';
  const width = (a, b) => b ? Math.min(100, 100 * a / b) + '%' : '0%';
  const delta = (n, format) => !n ? '持平' : (n > 0 ? '+' : '−') + format(Math.abs(n));
  const level = seconds => !seconds ? 0 : seconds < 1800 ? 1 : seconds < 3600 ? 2 : seconds < 7200 ? 3 : 4;
  function duration(seconds) {
    const h = Math.floor(seconds / 3600), m = Math.floor(seconds / 60) % 60;
    if (!h && !m) return Math.floor(seconds) + '秒';
    return (h ? h + '小时' : '') + (m ? m + '分' : '');
  }

  // Keep plan dates, actual dates and completion dates independent, as in Data.cs.
  function report(entries, a, b) {
    const plans = [], daily = new Map(), actual = new Map(), targets = new Map();
    let total = 0, planned = 0, done = 0;
    for (const e of entries) {
      if (!e.Inbox && e.Status !== 3 && e.Day >= a && e.Day <= b) {
        plans.push(e);
        if (e.Status === 2) done++;
        planned += 60 * e.Estimate;
        targets.set(e.Cat, (targets.get(e.Cat) || 0) + 60 * e.Estimate);
      }
      for (const [day, seconds] of Object.entries(e.Seconds)) {
        if (day < a || day > b || !seconds) continue;
        if (!daily.has(day)) daily.set(day, { total: 0, byCat: new Map() });
        const row = daily.get(day);
        row.total += seconds;
        row.byCat.set(e.Cat, (row.byCat.get(e.Cat) || 0) + seconds);
        actual.set(e.Cat, (actual.get(e.Cat) || 0) + seconds);
        total += seconds;
      }
    }
    return { a, b, days: distance(a, b) + 1, plans, done, count: plans.length, planned, total, daily, actual, targets };
  }

  function streak(entries, today) {
    const days = new Set(entries.filter(e => e.Status === 2).map(e => e.DoneAt ? e.DoneAt.slice(0, 10) : e.Day));
    const yesterday = !days.has(today);
    let n = 0, d = yesterday ? L.add(today, -1) : today;
    while (days.has(d)) { n++; d = L.add(d, -1); }
    return n ? (yesterday ? '截至昨天 · ' : '') + '连续完成 ' + n + ' 天' : '';
  }

  function overtime(plans) {
    const groups = new Map();
    for (const e of plans) {
      if (e.Status !== 2 || !e.Estimate) continue;
      const spent = L.logged(e);
      if (!spent) continue;
      const key = JSON.stringify([e.Cat, e.Title]);
      if (!groups.has(key)) groups.set(key, { title: e.Title, cat: e.Cat, seen: 0, over: 0, excess: 0 });
      const g = groups.get(key);
      g.seen++;
      if (spent > 60 * e.Estimate) { g.over++; g.excess += spent - 60 * e.Estimate; }
    }
    return Array.from(groups.values()).filter(g => g.over)
      .sort((a, b) => b.over - a.over || b.excess - a.excess).slice(0, 8);
  }

  // CSV uses the desktop header, UTF-8 BOM and a stable task ID for overnight rows.
  function cell(text) {
    let s = String(text == null ? '' : text);
    if (/^[\s\u200b]*[=+@\-＝＋－＠]/.test(s)) s = "'" + s;
    return '"' + s.replace(/"/g, '""') + '"';
  }
  function csv(entries, categories, a, b, now) {
    const rows = ['\uFEFF记录类型,日期,任务,分类,状态,计划分钟,实际秒数,完成时间,初始计划日,备注,任务ID,计入计划统计'];
    const names = new Map(categories.map(c => [c.Id, c.Name]));
    const inRange = d => d >= a && d <= b;
    for (const task of entries) {
      const e = L.snapshot(task, now);
      const common = [cell(e.Title), cell(names.get(e.Cat)), states[e.Status]];
      if (!e.Inbox && inRange(e.Day)) {
        rows.push(['计划', e.Day, ...common, e.Estimate, '', cell(task.DoneAt), cell(e.Original),
          cell(e.Note), cell(e.Id), e.Status === 3 ? '否' : '是'].join(','));
      }
      for (const [date, seconds] of Object.entries(e.Seconds)) {
        if (inRange(date)) rows.push(['用时', date, ...common, '', seconds, '', '', '', cell(e.Id), '否'].join(','));
      }
    }
    return rows.join('\r\n') + '\r\n';
  }

  const U = window.SGUI;
  const { esc, icon } = U;
  const on = (name, action) => U.on('r-' + name, action);
  const call = (action, id = '') => `data-act="r-${action}" data-id="${esc(id)}"`;
  const title = text => `<strong class="rp-title">${esc(text)}</strong>`;
  const hint = text => `<div class="rp-note">${esc(text)}</div>`;
  const panel = body => `<section class="panel rp-panel">${body}</section>`;
  const pair = (a, b) => `<div class="between rp-pair">${a}${b}</div>`;
  const value = n => `<b class="rp-accent">${esc(n)}</b>`;
  const tags = names => names.map(name => `<span>${esc(name)}</span>`).join('');
  const weekday = () => `<div class="rp-week rp-labels">${tags(weekNames)}</div>`;
  const circle = () => `<span class="rp-symbol">${icon('check', 14)}</span>`;
  const dot = c => `<i class="rp-dot" style="background:${color(c)}"></i>`;
  const meter = (x, total, fill = 'var(--accent)') =>
    `<div class="rp-meter"><i style="width:${width(x, total)};background:${fill}"></i></div>`;
  const tabs = (names, action, selected) => `<div class="rp-tabs">${names.map((label, i) =>
    `<button ${call(action, i)} aria-pressed="${selected === i}">${esc(label)}</button>`).join('')}</div>`;
  function nav(label, action, prev, next, home, what) {
    const arrow = (id, name, enabled, direction) => `<button ${call(action, id)} class="rp-arrow" aria-label="${name}${what}" ${enabled ? '' : 'disabled'}>${icon(direction, 19)}</button>`;
    return `<div class="rp-nav">${arrow(-1, '上一', prev, 'left')}
      <button ${call(action, 0)} class="rp-nav-title" aria-label="${esc(label)}，返回${home}">${esc(label)}</button>
      ${arrow(1, '下一', next, 'right')}</div>`;
  }

  // Each habit is independent from the task inbox, plan and timer.
  let habitMonday = null;
  const habit = (book, id) => {
    const h = book.Habits.find(item => item.Id === id);
    if (!h) throw new Error('该习惯已删除，请返回习惯页。');
    return h;
  };
  function rule(h) {
    if (h.WeeklyGoal) return '每周任选 ' + h.WeeklyGoal + ' 天';
    if (h.Weekdays === 127) return '每天';
    if (h.Weekdays === 31) return '周一至周五';
    if (h.Weekdays === 96) return '周末';
    return '每周' + weekNames.filter((_, i) => (h.Weekdays & (1 << i))).join('、');
  }
  function stamp(h, d, today, marked, inMonth) {
    const done = marked.has(d);
    const future = d > today, early = d < h.Since;
    const planned = L.habitPlanned(h, d), can = !future && (done || (!early && planned));
    const why = future ? '尚未到达' : done ? '取消打卡' : early ? '尚未开始' : planned ? '打卡' : '休息日';
    const label = h.Title + ' · ' + d + ' · ' + why;
    const classes = ['rp-mark', done ? 'rp-yes' : '', d === today ? 'rp-now' : '', inMonth ? 'rp-hday' : ''].join(' ');
    const symbol = done ? icon('check', 18) : can ? icon('plus', 16) : future && planned && !early ? '○' : '–';
    return `<button class="${classes}" ${call('stamp', h.Id)} data-day="${d}" data-in-month="${inMonth ? '1' : '0'}"
      aria-label="${esc(label)}" aria-pressed="${done}" ${can ? '' : 'disabled'}>
      ${inMonth ? Number(d.slice(8)) : `<span>${d === today ? '今' : weekNames[distance(L.monday(d), d)]} ${Number(d.slice(8))}</span><i>${symbol}</i>`}</button>`;
  }
  function habits() {
    const list = U.book().Habits, today = L.day(), current = L.monday(today);
    const create = `<button class="btn primary" ${call('habit-edit')}>${icon('plus', 18)}新建习惯</button>`;
    const header = pair('<h1>习惯</h1>', list.length ? create : '');
    if (!list.length) return `<div class="rp-page">${header}
      <div class="panel rp-blank"><div class="rp-demo" aria-hidden="true">${circle()}${circle()}${circle()}<span>${icon('plus', 14)}</span></div>
        ${title('想坚持做哪件事？')}${hint('选好打卡日，或每周任选几天。')}${create}</div></div>`;
    const first = L.monday(list.reduce((d, h) => d < h.Since ? d : h.Since, today));
    if (habitMonday && (habitMonday < first || habitMonday >= current)) habitMonday = null;
    const mon = habitMonday || current;
    const days = weekNames.map((_, i) => L.add(mon, i));
    let eligible = 0, met = 0, stamped = 0;
    const cards = list.map(h => {
      const marked = new Set(h.Days), p = L.habitProgress(h, today);
      const { count, goal } = L.habitWeek(h, mon, today);
      if (goal) { eligible++; if (count >= goal) met++; }
      if (marked.has(today)) stamped++;
      const progress = goal ? count + ' / ' + goal + ' 天' : '暂无安排';
      const streakText = '连续 ' + p.streak + (h.WeeklyGoal ? ' 周' : ' 次');
      const caption = `<div class="rp-grow">${title(h.Title)}${hint(rule(h))}</div>`;
      const progressText = `<div class="rp-progress">${goal && count >= goal ? circle() : ''}${value(progress)}</div>`;
      return panel(pair(caption, progressText) +
        `<div class="rp-week">${days.map(d => stamp(h, d, today, marked, false)).join('')}</div>
        <div class="rp-card-foot">${hint(streakText)}
          <button class="rp-link" ${call('history', h.Id)}>历史</button>
          <button class="rp-link" ${call('habit-edit', h.Id)}>编辑</button></div>`);
    }).join('');
    const text = habitMonday ? '当周达标' : '本周达标';
    const summary = pair(`<span>${text}　${value(met + ' / ' + eligible)} 项</span>`,
      habitMonday ? `<button class="rp-link" ${call('habit-week', 0)}>回到本周</button>` : hint('今天已打卡 ' + stamped + ' 项'));
    return `<div class="rp-page">${header}
      ${nav(span(mon, days[6]), 'habit-week', mon > first, mon < current, '本周', '周')}
      <div class="rp-summary">${summary}${meter(met, eligible)}</div>
      ${cards}${hint('点日期打卡或取消。进入历史可按月补录。')}</div>`;
  }
  on('habit-week', ({ id }) => {
    habitMonday = +id ? L.add(habitMonday || L.monday(L.day()), 7 * +id) : null;
    U.render();
  });
  on('stamp', ({ id, day, inMonth }) => {
    const h = habit(U.book(), id);
    if (!L.habitPlanned(h, day) && h.Days.includes(day) &&
        !confirm('按当前频率，这天是休息日。取消记录后需修改频率才能重新打卡。确定取消吗？')) return;
    U.change(book => L.habitToggle(habit(book, id), day, L.day()));
    if (inMonth === '1') history(id, monthStart(day));
  });

  function history(id, date) {
    const h = habit(U.book(), id), today = L.day(), p = L.habitProgress(h, today);
    const first = monthStart(h.Since), current = monthStart(today);
    const month = date < first ? first : date > current ? current : date;
    const marked = new Set(h.Days.filter(d => d <= today));
    const total = Array.from(marked).filter(d => d.slice(0, 7) === month.slice(0, 7)).length;
    const unit = h.WeeklyGoal ? ' 周' : ' 次';
    let grid = '<span></span>'.repeat(distance(L.monday(month), month));
    for (let d = month, end = monthEnd(month); d <= end; d = L.add(d, 1)) {
      grid += stamp(h, d, today, marked, true);
    }
    const info = `从 ${h.Since} 开始，已达标 ${p.met} / ${p.periods}${unit}。${h.WeeklyGoal ? '本周未达标时，周末结束后再计入。' : '休息日不影响连续记录。今天未打卡时，过了今天再计入。'}`;
    const stat = (name, n) => `<div>${hint(name)}${value(n)}</div>`;
    U.sheet('打卡历史', `<div class="rp-page" id="rp-history" data-habit="${esc(id)}" data-month="${month}">
      ${pair(title(h.Title), hint('累计 ' + marked.size + ' 次'))}
      <div class="rp-metrics">${stat('达标率', pct(p.met, p.periods))}${stat('当前连续', p.streak + unit)}${stat('最长连续', p.best + unit)}</div>
      ${nav(ym(month), 'habit-month', month > first, month < current, '本月', '月')}
      ${weekday()}<div class="rp-week">${grid}</div>
      ${pair(hint('点日期补打卡或取消'), value('打卡 ' + total + ' 天'))}
      ${hint(info)}
    </div>`);
  }
  on('history', ({ id }) => history(id, monthStart(habitMonday || L.day())));
  on('habit-month', ({ id }) => {
    const d = document.querySelector('#rp-history').dataset;
    history(d.habit, +id ? L.addMonths(d.month, +id) : monthStart(L.day()));
  });

  on('habit-edit', ({ id }) => {
    const h = id ? habit(U.book(), id) : { Title: '', Since: L.day(), Weekdays: 127, WeeklyGoal: 0 };
    const mode = h.WeeklyGoal ? 2 : h.Weekdays === 127 ? 0 : 1;
    const mask = h.Weekdays === 127 ? 31 : h.Weekdays;
    const options = (labels, n) => labels.map((label, i) => `<option value="${i}" ${n === i ? 'selected' : ''}>${label}</option>`).join('');
    const days = weekNames.map((name, i) => `<label><input type="checkbox" value="${1 << i}" aria-label="周${name}"
      ${(mask & (1 << i)) ? 'checked' : ''}><span>${name}</span></label>`).join('');
    U.sheet(id ? '编辑习惯' : '新建习惯', `<div class="rp-page rp-form" id="rp-editor">
      <label>习惯名称<input id="rp-name" maxlength="50" placeholder="例如，睡前阅读" value="${esc(h.Title)}"></label>
      <label>开始日期<input type="date" id="rp-since" min="1902-01-01" max="${L.day()}" value="${esc(h.Since)}"></label>
      <label>打卡频率<select id="rp-mode">${options(['每天', '指定星期', '每周天数'], mode)}</select></label>
      <div id="rp-days" ${mode === 1 ? '' : 'hidden'}>每周打卡日<div class="rp-week">${days}</div></div>
      <label id="rp-goal-field" ${mode === 2 ? '' : 'hidden'}>每周任选几天<select id="rp-goal">
        ${options(weekNames.map((_, i) => `每周 ${i + 1} 天`), (h.WeeklyGoal || 3) - 1)}
      </select></label>
      ${hint(id ? '修改频率后保留历史记录，按新规则重新计算达标率和连续记录。' : '每天最多打卡一次。选更早的开始日期可补录历史。')}
      <button class="btn primary" ${call('habit-save', id)}>保存习惯</button>
      ${id ? `<button class="btn danger" ${call('habit-delete', id)}>删除习惯</button>` : ''}
    </div>`);
  });
  document.addEventListener('change', e => {
    if (e.target.id !== 'rp-mode') return;
    document.getElementById('rp-days').hidden = e.target.value !== '1';
    document.getElementById('rp-goal-field').hidden = e.target.value !== '2';
  });
  on('habit-save', ({ id }) => {
    const get = name => document.getElementById('rp-' + name).value;
    const Title = get('name').trim(), Since = get('since'), mode = +get('mode');
    if (!Title || Title.length > 50) throw new Error('请填写 1 至 50 个字的习惯名称。');
    if (!L.validDay(Since) || Since > L.day()) throw new Error('开始日期应为今天或此前的日期。');
    const checked = Array.from(document.querySelectorAll('#rp-days input:checked'));
    const Weekdays = mode === 1 ? checked.reduce((mask, input) => mask | +input.value, 0) : 127;
    if (!Weekdays) throw new Error('请至少选择一天。');
    const WeeklyGoal = mode === 2 ? +get('goal') + 1 : 0;
    const patch = { Title, Since, Weekdays, WeeklyGoal };
    U.change(book => {
      if (id) {
        const h = habit(book, id);
        if (h.Days.some(d => d < Since)) throw new Error('开始日期不能晚于已有的打卡记录。');
        Object.assign(h, patch);
      } else {
        habitMonday = null;
        book.Habits.unshift({ Id: L.id(), Days: [], ...patch });
      }
    }, '习惯已保存');
    U.close();
  });
  on('habit-delete', ({ id }) => {
    const h = habit(U.book(), id);
    if (!confirm(`确定删除「${h.Title}」和全部 ${h.Days.length} 次打卡记录吗？`)) return;
    U.change(book => { book.Habits.splice(book.Habits.indexOf(habit(book, id)), 1); }, '习惯已删除');
    U.close();
  });

  // The scope at the top drives summary + export. Review week and heatmap year
  // have independent navigation, so neither changes the CSV scope.
  let scope = 'week', anchor, sourceDay, category = '', tab = 0, review, year, custom;
  const scopes = ['day', 'week', 'month', 'year', 'custom'];
  const scopeLabels = ['日', '周', '月', '年', '自定义'];
  function resetAnchor(date) {
    anchor = date;
    review = L.monday(date);
    year = Number(date.slice(0, 4));
  }
  function range() {
    if (scope === 'custom') return custom;
    if (scope === 'year') return [anchor.slice(0, 4) + '-01-01', anchor.slice(0, 4) + '-12-31'];
    if (scope === 'month') return [monthStart(anchor), monthEnd(anchor)];
    if (scope === 'week') return [L.monday(anchor), L.add(L.monday(anchor), 6)];
    return [anchor, anchor];
  }
  function shift(n) {
    if (!n) return L.day();
    if (scope === 'year') return L.addMonths(anchor, n * 12);
    if (scope === 'month') return L.addMonths(anchor, n);
    return L.add(anchor, scope === 'week' ? n * 7 : n);
  }
  function filtered() {
    const book = U.book();
    if (category && !book.Categories.some(c => c.Id === category)) category = '';
    return {
      cats: category ? book.Categories.filter(c => c.Id === category) : book.Categories,
      tasks: category ? book.Items.filter(e => e.Cat === category) : book.Items
    };
  }
  on('scope', ({ id }) => {
    if (scopes[+id] === 'custom') {
      const [a, b] = custom || range();
      const picker = (label, name, d) => `<label>${label}<input id="rp-${name}" type="date" min="1902-01-01" max="2099-12-31" value="${d}"></label>`;
      U.sheet('统计范围', `<div class="rp-page rp-form">${picker('开始日期', 'from', a)}${picker('结束日期', 'until', b)}
        <button class="btn primary" ${call('dates')}>应用</button></div>`);
      return;
    }
    scope = scopes[+id]; resetAnchor(anchor); U.render();
  });
  on('dates', () => {
    const a = document.getElementById('rp-from').value, b = document.getElementById('rp-until').value;
    if (!L.validDay(a) || !L.validDay(b) || b < a) throw new Error('请检查统计日期，结束日不能早于开始日。');
    custom = [a, b]; scope = 'custom'; resetAnchor(b); U.close(); U.render();
  });
  on('tab', ({ id }) => { tab = +id; U.render(); });
  on('shift', ({ id }) => { const d = shift(+id); if (L.validDay(d)) { resetAnchor(d); U.render(); } });
  on('category', ({ id }) => { category = category === id ? '' : id; U.render(); });
  on('plan', ({ id }) => { U.close(); U.go('plan', id); });
  on('csv', () => {
    const { tasks, cats } = filtered(), [a, b] = range();
    return U.exportText(`拾光_${a}_${b}.csv`, csv(tasks, cats, a, b, Date.now()));
  });

  function summary(r, currentStreak) {
    const metric = (label, text) => `<div>${hint(label)}<strong>${esc(text)}</strong></div>`;
    const completed = pct(r.done, r.count);
    return panel(`<div class="rp-summary-grid">
        <div class="rp-grow">${hint('实际投入')}<strong class="rp-total">${duration(r.total)}</strong></div>
        <div class="rp-ring" style="--progress:${width(r.done, r.count)}"><div><b>${completed}</b>${hint('完成率')}</div></div>
      </div><div class="rp-basics">${metric('计划时间', duration(r.planned))}${metric('已完成', r.done + ' / ' + r.count + ' 项')}</div>
      ${currentStreak ? `<div class="rp-streak">${circle()}${esc(currentStreak)}</div>` : ''}`);
  }
  function stats() {
    const selected = U.selected() || L.day();
    if (!anchor || sourceDay !== selected) {
      if (sourceDay && scope === 'custom') scope = 'week';
      sourceDay = selected; resetAnchor(selected);
    }
    const [a, b] = range(), now = Date.now(), today = L.day(now);
    const { tasks, cats } = filtered();
    const entries = tasks.map(e => L.snapshot(e, now));
    const r = report(entries, a, b);
    const button = (id, name, marker = '') => `<button class="chip${category === id ? ' active' : ''}" ${call('category', id)}>${marker}${esc(name)}</button>`;
    const filters = button('', '全部分类') + U.book().Categories.map(c => button(c.Id, c.Name, dot(c))).join('');
    const dateLabel = scope === 'year' ? anchor.slice(0, 4) + '年' : scope === 'month' ? ym(anchor) : span(a, b);
    const navigation = scope === 'custom'
      ? `<button class="rp-custom" ${call('scope', 4)}>${icon('calendar', 16)}${esc(dateLabel)}${icon('edit', 16)}</button>`
      : nav(dateLabel, 'shift', L.validDay(shift(-1)), L.validDay(shift(1)),
        ['今天', '本周', '本月', '今年'][scopes.indexOf(scope)], scopeLabels[scopes.indexOf(scope)]);
    const content = tab === 1 ? comparison(r, cats) : tab === 2 ? weekly(entries, cats) :
      tab === 3 ? annual(entries, today) : overview(r, cats);
    const download = `<button class="btn" ${call('csv')}>${icon('download', 17)}导出 CSV</button>`;
    return `<div class="rp-page">${pair('<h1>统计</h1>', download)}
      <div class="rp-scope">${tabs(scopeLabels, 'scope', scopes.indexOf(scope))}${navigation}
        <div class="chips rp-filter">${filters}</div></div>
      ${summary(r, streak(tasks, today))}
      ${tabs(['概览', '计划对比', '每周复盘', '年度投入'], 'tab', tab)}
      ${content}</div>`;
  }

  function chart(r, cats) {
    const step = r.days <= 31 ? 1 : r.days <= 90 ? 7 : Math.max(30, Math.ceil(r.days / 31));
    const byMonth = scope === 'year';
    const groups = Array.from({ length: byMonth ? 12 : Math.ceil(r.days / step) }, (_, i) => {
      const date = byMonth ? L.addMonths(r.a, i) : L.add(r.a, i * step);
      const end = byMonth ? monthEnd(date) : L.add(date, Math.min(step - 1, r.days - 1 - i * step));
      return { date, end, total: 0, cats: new Map() };
    });
    for (const [d, row] of r.daily) {
      const bucket = groups[byMonth ? Number(d.slice(5, 7)) - 1 : Math.floor(distance(r.a, d) / step)];
      bucket.total += row.total;
      for (const [cat, seconds] of row.byCat) bucket.cats.set(cat, (bucket.cats.get(cat) || 0) + seconds);
    }
    const peak = Math.max(1, ...groups.map(g => g.total));
    const intervals = Math.ceil(groups.length / (step === 1 ? 7 : 5));
    const columns = groups.map((g, i) => {
      const segments = cats.map(c => {
        const time = g.cats.get(c.Id);
        return time ? `<i style="height:${width(time, peak)};background:${color(c)}"></i>` : '';
      }).join('');
      const day = g.date;
      const label = r.days === 1 ? '当日' : byMonth ? i + 1 + '月' : step !== 1 ? md(day) :
        r.days === 7 ? '周' + weekNames[distance(L.monday(day), day)] : String(Number(day.slice(8)));
      return `<button ${call('bar', day)} data-end="${g.end}" aria-label="${esc(span(day, g.end) + ' 投入 ' + duration(g.total))}">
        <span>${segments}</span><small>${i % intervals === 0 ? esc(label) : ''}</small></button>`;
    }).join('');
    const label = byMonth ? '每月投入' : step === 1 ? '每日投入' : '每 ' + step + ' 天投入';
    return panel(pair(title(label), hint('峰值 ' + duration(peak))) + `<div class="rp-plot">${columns}</div>`);
  }
  on('bar', ({ id, end }) => {
    const now = Date.now(), { tasks, cats } = filtered();
    const r = report(tasks.map(e => L.snapshot(e, now)), id, end);
    const rows = cats.filter(c => r.actual.has(c.Id)).map(c => pair(
      `<span>${dot(c)}${esc(c.Name)}</span>`, value(duration(r.actual.get(c.Id))))).join('');
    U.sheet(span(id, end), `<div class="rp-page">${pair(title('实际投入'), value(duration(r.total)))}${rows}
      <button class="btn primary" ${call('plan', id)}>查看 ${md(id)} 的计划</button></div>`);
  });
  function overview(r, cats) {
    const goals = cats.map(c => {
      const goal = c.Goal * 60 * r.days / 7, time = r.actual.get(c.Id) || 0;
      const label = `<button class="rp-link rp-cat" ${call('category', c.Id)}>${dot(c)}${esc(c.Name)}</button>`;
      const rate = r.total ? pct(time, r.total) : '';
      return `<div class="rp-goal">${pair(label, value(rate))}
        ${meter(time, goal, color(c))}
        ${hint(duration(time) + ' / ' + (goal ? duration(goal) : '未设目标'))}</div>`;
    }).join('');
    const first = r.total ? chart(r, cats) :
      panel(`<div class="rp-blank">${title('还没有用时记录')}${hint('可在任务里开始计时，或补录实际用时。')}
        <button class="btn" ${call('plan', anchor)}>查看 ${md(anchor)} 的计划</button></div>`);
    return first + panel(title('分类占比与目标') + hint('百分比为实际投入占比，进度按每周目标和所选天数折算。') + goals);
  }
  function bars(cats, previous, current, a, b) {
    const peak = Math.max(1, ...previous.values(), ...current.values());
    return cats.map(c => {
      const left = previous.get(c.Id) || 0, right = current.get(c.Id) || 0;
      const row = (label, x, fill) => `<div class="rp-bar-row"><span>${label}</span>${meter(x, peak, fill)}<span>${duration(x)}</span></div>`;
      return `<div class="rp-compare">${pair(`<b>${dot(c)}${esc(c.Name)}</b>`, value(delta(right - left, duration)))}
        ${row(a, left, 'var(--muted)')}${row(b, right, color(c))}</div>`;
    }).join('');
  }
  function comparison(r, cats) {
    const table = bars(cats, r.targets, r.actual, '计划', '实际');
    const over = overtime(r.plans);
    const rows = over.map(g => {
      const c = cats.find(c => c.Id === g.cat);
      const details = c.Name + ' · ' + g.seen + ' 次完成中有 ' + g.over + ' 次超时';
      return pair(`<div>${title(g.title)}${hint(details)}</div>`, value('+' + duration(g.excess)));
    }).join('');
    return panel(pair(title('计划与实际'), value(delta(r.total - r.planned, duration))) + table +
      hint('计划按安排日期统计，排除已取消项。实际按用时发生日拆分，番茄钟休息时间不计入。')) +
      panel(title('超出预计的任务') + (rows || hint('所选范围内还没有超时任务。')) +
        hint('同分类同名合并，按超时次数取前 8 项。只统计有预计时长和实际用时的已完成任务。'));
  }

  on('review', ({ id }) => { review = +id ? L.add(review, 7 * +id) : L.monday(L.day()); U.render(); });
  function weekly(entries, cats) {
    const r = report(entries, review, L.add(review, 6)), prev = report(entries, L.add(review, -7), L.add(review, -1));
    const navWeek = nav(span(review, r.b), 'review', review > '1902-01-01', r.b < '2099-12-31', '本周', '周');
    const points = r.count && prev.count ? delta(rounded(10 * (100 * r.done / r.count - 100 * prev.done / prev.count)) / 10,
      n => n + ' 个百分点') : '—';
    const row = (label, a, b, d) => `<div class="rp-weekly">${tags([label, a, b, d])}</div>`;
    const table = row('指标', '上周', '当周', '变化') +
      row('实际', duration(prev.total), duration(r.total), delta(r.total - prev.total, duration)) +
      row('计划', duration(prev.planned), duration(r.planned), delta(r.planned - prev.planned, duration)) +
      row('完成', prev.done + '/' + prev.count, r.done + '/' + r.count, delta(r.done - prev.done, n => n + ' 项')) +
      row('完成率', pct(prev.done, prev.count), pct(r.done, r.count), points);
    return panel(title('每周复盘') + navWeek + `<div>${table}</div>` +
      hint('切换复盘周时，顶部汇总与导出仍按所选日期范围。')) +
      panel(title('各类投入变化') + bars(cats, prev.actual, r.actual, '上周', '当周'));
  }

  // A month is one large touch target; open it to inspect/select a full-size day.
  on('year', ({ id }) => { year = +id ? year + Number(id) : new Date().getFullYear(); U.render(); });
  function heatDays(r, month, today, detailed) {
    const end = monthEnd(month), first = L.monday(month);
    let grid = '<span></span>'.repeat(distance(first, month));
    for (let d = month; d <= end; d = L.add(d, 1)) {
      const seconds = r.daily.has(d) ? r.daily.get(d).total : 0;
      const classes = 'rp-heat-' + level(seconds) + (d === today ? ' rp-now' : '');
      grid += detailed ?
        `<button class="rp-hday ${classes}" ${call('plan', d)} aria-label="${d} · ${duration(seconds)}，查看计划">${Number(d.slice(8))}</button>` :
        `<i class="${classes}"></i>`;
    }
    return grid;
  }
  function heatScale() {
    return `<div class="rp-scale">无${[0, 1, 2, 3, 4].map(i => `<i class="rp-heat-${i}"></i>`).join('')}≥ 2 小时</div>`;
  }
  function annual(entries, today) {
    const r = report(entries, year + '-01-01', year + '-12-31');
    let peak = 0, best = '';
    for (const [d, row] of r.daily) {
      if (row.total > peak || (row.total === peak && best > d)) { peak = row.total; best = d; }
    }
    const months = Array.from({ length: 12 }, (_, i) => {
      const d = L.addMonths(r.a, i);
      return `<button ${call('heat-month', d)} aria-label="查看 ${i + 1} 月投入">${i + 1}月
        <span class="rp-mini" aria-hidden="true">${heatDays(r, d, today, false)}</span></button>`;
    }).join('');
    const note = peak ? `有记录的日子平均投入 ${duration(r.total / r.daily.size)}。投入最多的一天是 ${md(best)}，共 ${duration(peak)}。` : '这一年还没有用时记录。';
    return panel(pair(title('年度投入'), heatScale()) + nav(year + '年', 'year', year > 1902, year < 2099, '今年', '年') +
      pair(hint('投入 ' + r.daily.size + ' 天'), value('累计 ' + duration(r.total))) +
      `<div class="rp-year">${months}</div>` + hint(note) + hint('点月份查看每日投入。切换年份不改变顶部汇总与导出范围。'));
  }
  on('heat-month', ({ id }) => {
    const { tasks } = filtered(), now = Date.now();
    const r = report(tasks.map(e => L.snapshot(e, now)), id, monthEnd(id));
    const days = Array.from(r.daily.keys()).sort().map(d => `<button class="rp-day-item" ${call('plan', d)}>
      <span>${md(d)}　周${weekNames[distance(L.monday(d), d)]}</span>${value(duration(r.daily.get(d).total))}${icon('chevron', 15)}</button>`).join('');
    U.sheet(ym(id), `<div class="rp-page">${pair(value('累计 ' + duration(r.total)), heatScale())}
      ${weekday()}<div class="rp-week">${heatDays(r, id, L.day(now), true)}</div>
      ${hint('点日期查看当天计划。') }${days}</div>`);
  });

  window.SGReports = { habits, stats };
})();
