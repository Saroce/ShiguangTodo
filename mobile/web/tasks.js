// A task editor works on a draft. Task details, check-ins and batch operations
// resolve IDs again at commit time so they never write a stale object to storage.
(function () {
  'use strict';
  const L = globalThis.SGLogic;
  const states = ['未开始', '进行中', '已完成', '已取消'];
  const plans = ['全部日期', '今天', '明天', '未来 7 天', '本周', '下周', '本月', '自定义区间', '收件箱', '已排期'];
  const deadlines = ['不限截止日期', '今天截止', '3 天内截止', '已过截止日', '已设截止日期', '无截止日期'];
  const reminders = [[-1, '关闭提醒'], [0, '开始时提醒'], [5, '提前 5 分钟'], [10, '提前 10 分钟'],
    [15, '提前 15 分钟'], [30, '提前 30 分钟'], [60, '提前 1 小时']];
  const pad = n => String(n).padStart(2, '0');
  const hm = min => min < 0 ? '' : pad(Math.floor(min / 60)) + ':' + pad(min % 60);
  const copy = o => JSON.parse(JSON.stringify(o));
  const when = e => e.Inbox ? '收件箱' : e.Day + ' · ' + (hm(e.Start) || '全天');
  const eq = (a, b) => a.toLowerCase() === b.toLowerCase();
  const dates = 'min="1902-01-01" max="2099-12-31"';
  const minutes = 'min="0" max="1440" step="1" inputmode="numeric"';
  const options = (pairs, selected) => pairs.map((item, i) => {
    const [key, label] = Array.isArray(item) ? item : [i, item];
    return `<option value="${esc(key)}"${key === selected ? ' selected' : ''}>${esc(label)}</option>`;
  }).join('');
  const field = (label, html) => `<label class="tk-field"><span>${esc(label)}</span>${html}</label>`;
  const input = (key, value, type = 'text', attrs = '') =>
    `<input name="${key}" type="${type}" value="${esc(value == null ? '' : value)}" ${attrs}>`;
  const select = (key, pairs, selected) => `<select name="${key}">${options(pairs, selected)}</select>`;
  const check = (key, label, on) =>
    `<label class="tk-check"><input type="checkbox" name="${key}"${on ? ' checked' : ''}>${esc(label)}</label>`;
  const date = (key, value) => input(key, value, 'date', dates);
  // Some Android date and time pickers omit the system clear action.
  function optionalField(label, key, value, type) {
    return `<div class="tk-field">
      <span class="tk-optional"><label for="tk-${key}">${esc(label)}</label>
        <button type="button" class="tk-clear" data-act="tasks-clear-field" data-id="${key}">清除</button></span>
      ${input(key, value, type, `id="tk-${key}" ` + (type === 'date' ? dates : ''))}
    </div>`;
  }
  const pair = (a, b, extra = '') => `<div class="tk-pair ${extra}">${a}${b}</div>`;
  const row = (...children) => `<div class="tk-row">${children.join('')}</div>`;
  const hint = text => `<div class="tk-muted">${esc(text)}</div>`;
  const find = (b, id) => b.Items.find(t => t.Id === id);
  function current(b, id) {
    const task = find(b, id);
    if (!task) throw new Error('任务已变更，请重新打开。');
    return task;
  }

  // A series only inherits edited plan fields. Work, status, and individual
  // adjustments on other days stay local to those occurrences.
  function laterPlans(book, e) {
    return e.Series ? book.Items.filter(t => t.Series === e.Series && t.Id !== e.Id &&
      (t.Original || t.Day) > (e.Original || e.Day) && !t.Customized && t.Status === 0 && !L.logged(t)) : [];
  }
  function changeSeries(before, after, later) {
    const diff = (a, b) => (Date.parse(a) - Date.parse(b)) / 86400000;
    const shift = diff(after.Day, before.Day);
    for (const t of later) {
      for (const k of ['Title', 'Note', 'Cat', 'Estimate', 'Priority', 'Start', 'Remind', 'Tags']) {
        if (JSON.stringify(before[k]) !== JSON.stringify(after[k])) t[k] = copy(after[k]);
      }
      if (shift || before.Start !== after.Start || before.Remind !== after.Remind) L.resetReminder(t);
      if (shift) {
        t.Day = L.add(t.Day, shift);
        t.Order = 0;
      }
      if (before.DueDay !== after.DueDay) {
        t.DueDay = after.DueDay ? L.add(t.Day, diff(after.DueDay, after.Day)) : null;
      }
      L.record(t, '系列更新   ' + t.Title + ' · ' + when(t));
    }
  }

  const U = globalThis.SGUI, {esc, icon, book, change, toast, close} = U;
  const cats = () => book().Categories.map(c => [c.Id, c.Name]);
  const catName = e => (book().Categories.find(c => c.Id === e.Cat) || {}).Name || '';
  const button = (act, label, id = '', cls = 'btn') =>
    `<button type="button" class="${cls}" data-act="tasks-${act}" data-id="${esc(id)}">${label}</button>`;
  const on = (act, fn) => U.on('tasks-' + act, (data, el) => fn(data.id, el));
  const panel = (title, html) => U.sheet(title, `<div class="tk-sheet">${html}</div>`);
  const footer = (...children) => `<div class="tk-footer">${children.join('')}</div>`;
  const requiredDate = value => {
    if (!L.validDay(value)) throw new Error('日期请选在 1902 至 2099 年之间。');
    return value;
  };
  function readMinutes(value) {
    if (!/^\d+$/.test(value) || +value > 1440) throw new Error('用时请填写 0 到 1440 的整数分钟。');
    return Number(value);
  }
  function readTime(value) {
    if (!value) return -1;
    const [h, m] = value.split(':').map(Number);
    return h * 60 + m;
  }
  function duration(sec) {
    return (sec >= 3600 ? Math.floor(sec / 3600) + ':' : '') + pad(Math.floor(sec / 60) % 60) + ':' + pad(sec % 60);
  }
  function readStamp(e) {
    // Reminders and automatic timer completion can arrive while editing.
    const fields = ['Title', 'Note', 'Cat', 'Priority', 'Start', 'Day', 'Inbox', 'DueDay',
      'Estimate', 'Remind', 'Tags', 'Steps', 'ParentId', 'Series'];
    return JSON.stringify(fields.map(k => e[k]));
  }
  const stepEditor = step =>
    `<div class="tk-step">
      <input type="checkbox" aria-label="完成步骤" ${step.Done ? 'checked' : ''}>
      <input type="text" maxlength="120" placeholder="填写步骤" aria-label="步骤内容" value="${esc(step.Title)}">
      ${button('drop-step', icon('close'), '', 'tk-x')}
    </div>`;
  function edit(id = null, patch = {}) {
    const b = book(), fresh = !id;
    const e = fresh ? L.entry(b, Object.assign({Day: U.selected()}, patch)) : current(b, id);
    const day = e.Inbox ? L.day() : e.Day;
    const logged = Math.floor((e.Seconds[day] || 0) / 60);
    const count = fresh ? 0 : laterPlans(b, e).length;
    const canRepeat = fresh && !e.ParentId;
    const formHtml = `<div id="tk-edit" class="tk-form">
      ${input('Title', e.Title, 'text', 'maxlength="120" aria-label="任务名称" placeholder="想完成什么？" autocomplete="off"')}
      <div id="tk-parse" hidden></div>
      <div class="tk-rule">
        ${check('Inbox', '放入收件箱', e.Inbox)}
        ${check('Priority', '重要', e.Priority)}
      </div>
      ${pair(field('计划日期', date('Day', day)), optionalField('开始时间', 'Start', hm(e.Start), 'time'), 'tk-planned')}
      ${pair(field('分类', select('Cat', cats(), e.Cat)), field('预计分钟 · 0 为手动', input('Estimate', e.Estimate, 'number', minutes)))}
      <div id="tk-estimate" hidden></div>
      ${pair(optionalField('截止日期', 'DueDay', e.DueDay, 'date'), field('任务状态', select('Status', states, e.Status)))}
      ${field('标签', input('Tags', e.Tags.join(' '), 'text', 'maxlength="600" placeholder="用空格或逗号分隔"'))}
      ${tagChips()}
      <details class="tk-details" ${e.Steps.length ? 'open' : ''}>
        <summary>检查清单<span id="tk-step-count"></span></summary>
        <div id="tk-steps">${e.Steps.map(stepEditor).join('')}</div>
        ${button('add-step', icon('plus', 16) + ' 添加步骤', '', 'tk-link')}
      </details>
      <details class="tk-details" ${e.Remind >= 0 || e.Note ? 'open' : ''}>
        <summary>提醒、备注${canRepeat ? '、重复' : ''}与模板</summary>
        <div class="tk-form">
          ${pair(field('提醒', select('Remind', reminders, e.Remind)),
            field((fresh ? '实际' : day.slice(5).replace('-', '/') + ' 实际') + '分钟',
              input('Actual', logged, 'number', minutes + (L.running(e) ? ' disabled' : ''))))}
          ${canRepeat ? pair(field('重复规则', select('Repeat', ['不重复', '每天', '工作日', '每周', '每月'], 0)),
            field('重复至', date('Until', L.add(day, 28))), 'tk-planned') : ''}
          ${count ? `<div class="tk-planned">${check('Series', '同步修改后续 ' + count + ' 条未调整的待办', false)}</div>` : ''}
          ${field('备注', `<textarea rows="3" name="Note" maxlength="3000" placeholder="补充说明…">${esc(e.Note)}</textarea>`)}
          ${check('Template', '同时保存为常用模板', false)}
        </div>
      </details>
      ${footer(fresh ? '' : button('detail', '返回详情', id), button('save', fresh ? '添加任务' : '保存修改', id, 'primary'))}
    </div>`;
    panel(fresh ? (e.ParentId ? '新建子任务' : '新建任务') : '编辑任务', formHtml);
    const form = document.getElementById('tk-edit');
    form.draft = {id, source: copy(e), stamp: readStamp(e), logDay: day, logged, parsed: null};
    const fields = controls(form);
    fields.Remind.parentElement.classList.add('tk-planned');
    const active = L.active(b);
    fields.Status.options[1].disabled = !!active && active.Id !== id;
    if (L.running(e)) fields.Status.options[0].disabled = fields.Status.options[3].disabled = true;
    form.addEventListener('input', ev => {
      if (['Title', 'Cat', 'Day', 'Start', 'DueDay', 'Estimate', 'Inbox', 'Repeat'].includes(ev.target.name)) {
        if (ev.target === fields.Title) form.draft.parsed = null;
        updateEditor(form);
      }
    });
    form.addEventListener('keydown', ev => {
      if (ev.key !== 'Enter' || ev.isComposing) return;
      if (ev.target.closest('.tk-step') && ev.target.type === 'text') {
        ev.preventDefault();
        addStep();
      }
    });
    countSteps();
    updateEditor(form);
    if (fresh && !e.Title) fields.Title.focus({preventScroll:true});
  }
  function controls(form) {
    const result = Object.create(null);
    for (const el of form.querySelectorAll('[name]')) result[el.name] = el;
    return result;
  }
  function updateEditor(form) {
    const f = controls(form), draft = form.draft;
    const inbox = f.Inbox.checked;
    form.classList.toggle('tk-inbox', inbox);
    for (const key of ['Start', 'DueDay']) f[key].parentElement.querySelector('button').hidden = !f[key].value;
    if (f.Until) f.Until.parentElement.hidden = !Number(f.Repeat.value);
    if (inbox && draft.parsed) {
      f.Title.value = draft.parsed.raw;
      draft.parsed = null;
    }
    const suggestion = document.getElementById('tk-parse');
    const parsed = !inbox && !draft.id && L.parse(f.Title.value, f.Day.value || L.day(), L.day());
    suggestion.hidden = !(parsed || draft.parsed);
    suggestion.innerHTML = draft.parsed ? button('parse', '恢复原文', '', 'tk-link') :
      parsed ? button('parse', '应用识别 · ' + esc(when(parsed)) + ' · ' + parsed.Estimate + ' 分钟', '', 'tk-link') : '';
    const history = document.getElementById('tk-estimate');
    const match = L.estimate(book(), f.Cat.value, f.Title.value.trim(), draft.id);
    history.hidden = !match || match.minutes === +f.Estimate.value;
    if (!history.hidden) {
      history.innerHTML = button('estimate', '采用' + (match.exact ? '同名' : '同类') +
        ' ' + match.count + ' 项均值 · ' + match.minutes + ' 分钟', match.minutes, 'tk-link');
    }
  }
  on('clear-field', key => {
    const form = document.getElementById('tk-edit'), f = controls(form);
    f[key].value = '';
    if (key === 'Start') f.Remind.value = '-1';
    updateEditor(form);
  });
  on('parse', () => {
    const form = document.getElementById('tk-edit'), f = controls(form), draft = form.draft;
    if (draft.parsed) {
      const old = draft.parsed;
      f.Title.value = old.raw;
      f.Day.value = old.day;
      f.Start.value = old.start;
      f.Estimate.value = old.estimate;
      draft.parsed = null;
    } else {
      const proposal = L.parse(f.Title.value, f.Day.value || L.day(), L.day());
      if (!proposal) return;
      draft.parsed = {raw: f.Title.value, day: f.Day.value, start: f.Start.value, estimate: f.Estimate.value};
      f.Title.value = proposal.Title;
      f.Day.value = proposal.Day;
      f.Start.value = hm(proposal.Start);
      f.Estimate.value = proposal.Estimate;
      if (f.Until) f.Until.value = L.add(proposal.Day, 28);
    }
    updateEditor(form);
  });
  on('estimate', id => {
    const form = document.getElementById('tk-edit');
    controls(form).Estimate.value = id;
    updateEditor(form);
  });
  function countSteps() {
    const n = document.querySelectorAll('#tk-steps .tk-step').length;
    document.getElementById('tk-step-count').textContent = n ? ' · ' + n + ' 项' : '';
    return n;
  }
  function addStep() {
    if (countSteps() >= 200) return toast('最多添加 200 个步骤。');
    const box = document.getElementById('tk-steps');
    box.insertAdjacentHTML('beforeend', stepEditor({Title: ''}));
    countSteps();
    box.lastElementChild.querySelector('input[type=text]').focus();
  }
  on('add-step', addStep);
  on('drop-step', (_, el) => {
    el.closest('.tk-step').remove();
    countSteps();
  });


  on('save', () => {
    const form = document.getElementById('tk-edit');
    const {id, source, stamp, logDay, logged} = form.draft;
    const f = controls(form), fresh = !id;
    const title = f.Title.value.trim();
    if (!title) {
      f.Title.focus();
      return toast('请填写任务名称。');
    }
    const tags = L.tags(f.Tags.value);
    const inbox = f.Inbox.checked;
    const day = inbox ? (fresh ? L.day() : source.Day) : requiredDate(f.Day.value);
    const due = f.DueDay.value ? requiredDate(f.DueDay.value) : null;
    const at = inbox ? -1 : readTime(f.Start.value);
    const remind = inbox ? -1 : +f.Remind.value;
    if (remind >= 0 && at < 0) return toast('开启提醒时需要选择开始时间。');
    const estimate = readMinutes(f.Estimate.value);
    const actual = f.Actual.disabled || f.Actual.value === String(logged) ? logged : readMinutes(f.Actual.value);
    const rule = !inbox && f.Repeat ? +f.Repeat.value : 0;
    if (rule && (requiredDate(f.Until.value) <= day || f.Until.value > L.add(day, 730)))
      return toast('重复截止日期需在任务日期之后的两年内。');
    const steps = [...form.querySelectorAll('.tk-step')].map(el => ({
      Title: el.querySelector('input[type=text]').value.trim(), Done: el.querySelector('input[type=checkbox]').checked
    })).filter(step => step.Title);
    if (!fresh && inbox && !source.Inbox && (source.Start >= 0 || source.Series) &&
        !confirm('放入收件箱会清除开始时间与提醒，并将本次任务移出重复系列。保留截止日期，继续吗？')) return;
    if (!fresh && L.needsSettlement(current(book(), id), estimate) &&
        !confirm('新的预计时长已用完。保留累计用时并完成任务吗？')) return;
    const saved = inbox ? '已放入收件箱' : '已安排到 ' + day;
    change(b => {
      const now = Date.now();
      L.completeDue(b, now);
      const e = fresh ? copy(source) : current(b, id);
      const before = copy(e);
      if (readStamp(e) !== stamp || (!fresh && !L.running(source) &&
          (e.Status !== source.Status || L.running(e) || e.Seconds[logDay] !== source.Seconds[logDay])))
        throw new Error('任务已更新，请重新打开编辑。');
      const later = !inbox && f.Series && f.Series.checked ? laterPlans(b, e) : [];
      if (fresh) {
        if (e.ParentId && current(b, e.ParentId).ParentId) throw new Error('子任务不能再添加下级。');
        b.Items.push(e);
        e.Original = inbox ? null : day;
      } else e.Customized = true;
      if (inbox !== e.Inbox || day !== e.Day || at !== e.Start || remind !== e.Remind) L.resetReminder(e);
      if (inbox !== e.Inbox || e.Day !== day) e.Order = 0;
      if (e.Inbox && !inbox && !e.Original) e.Original = day;
      if (inbox) e.Series = null;
      Object.assign(e, {Title: title, Day: day, Cat: f.Cat.value, Inbox: inbox, DueDay: due, Start: at,
        Remind: remind, Tags: tags, Priority: +f.Priority.checked, Note: f.Note.value.trim(), Steps: steps});
      L.setEstimate(e, estimate, now);
      if (actual !== logged) e.Seconds[fresh ? day : logDay] = actual * 60;
      if ((!L.running(source) || L.running(e)) && e.Status !== +f.Status.value) L.status(b, e, +f.Status.value, now);
      if (rule) L.repeat(b, e, rule, f.Until.value);
      if (later.length) changeSeries(before, e, later);
      L.record(e, (fresh ? '新建   ' : '编辑   ') + title + ' · ' + when(e) + ' · ' + estimate + ' 分钟', now);
      if (f.Template.checked) b.Templates.push(L.planFor(e, day));
    }, fresh || inbox !== source.Inbox || day !== source.Day ? saved : '已保存');
    close();
    if (fresh && source.ParentId) return detail(source.ParentId);
    if (U.page() === 'plan') {
      const quick = document.getElementById('quick');
      if (fresh && source.Title && quick && quick.value.trim() === source.Title) SGPlanner.clearDraft();
      if (!inbox && (day !== source.Day || fresh) && day !== U.selected()) SGPlanner.pick(day);
    }
  });

  // A running task uses a single slot for either timer type. The clock and
  // phase controls update without replacing the whole sheet or stealing focus.
  function start(id, pomodoro) {
    const e = current(book(), id);
    const manual = e.Estimate > 0 && L.logged(e) >= 60 * e.Estimate;
    if (manual && !confirm('预计时长已用完。将预计时长改为 0，改用手动完成并开始计时吗？')) return;
    change(b => {
      const now = Date.now();
      L.completeDue(b, now);
      const task = current(b, id);
      if (manual) {
        L.setEstimate(task, 0, now);
        L.record(task, '改为手动完成');
      }
      L.start(b, task, pomodoro, now);
    }, '已开始' + ((pomodoro == null ? book().UsePomodoro : pomodoro) ? '番茄钟' : '计时'), false);
    if (document.getElementById('tk-detail')) detail(id);
  }
  function tick() {
    const sheet = document.getElementById('tk-detail');
    if (!sheet) return;
    const e = find(book(), sheet.dataset.id);
    if (!e) return close();
    if (e.Status !== Number(sheet.dataset.state) || L.running(e) !== (sheet.dataset.running === 'yes')) return detail(e.Id);
    if (!L.running(e)) return;
    const t = L.timer(e);
    const prefix = t.left === null ? '已用' : t.overtime ? '超时' : '剩余';
    const clock = duration(t.left === null ? t.total : Math.abs(t.left));
    sheet.querySelector('.tk-clock').textContent = t.phase ?
      '第 ' + t.phase.round + ' 轮 · ' + t.phase.label + ' ' + duration(t.phase.remaining) : prefix + ' ' + clock;
    sheet.querySelector('.tk-current').textContent = (t.phase ? prefix + ' ' + clock + ' · ' : '') +
      '累计' + (t.phase ? '专注 ' : '用时 ') + duration(t.total);
    sheet.querySelector('.tk-skip').hidden = !t.phase || !t.phase.rest;
    sheet.querySelector('.tk-overtime').hidden = !t.overtime || e.TimerMode !== 2;
  }
  function taskTimers(e) {
    if (e.Status >= 2) return button('done', e.Status === 2 ? '重新打开' : '恢复为待办', e.Id);
    const finish = button('done', icon('check', 17) + ' 完成', e.Id, 'primary');
    if (!L.running(e)) {
      return `<div class="tk-controls">${button('start', '计时', e.Id)}${button('pomo', '番茄钟', e.Id)}${finish}</div>`;
    }
    return `<div class="tk-timer">
      <div class="tk-clock"></div><div class="tk-current tk-muted"></div>
      <div class="tk-controls tk-overtime" hidden>${button('extend', '再计 15 分钟', e.Id)}${button('continue', '继续计时', e.Id)}</div>
      <div class="tk-controls">${button('skip', '跳过休息', e.Id, 'btn tk-skip')}${finish}</div>
    </div>`;
  }
  function detail(id) {
    const b = book(), e = current(b, id);
    const focus = e.FocusDay === L.day();
    const children = b.Items.filter(t => t.ParentId === id);
    const parent = find(b, e.ParentId);
    const isRunning = L.running(e);
    const meta = [catName(e), states[e.Status], e.Priority ? '重要' : '', e.Series ? '重复任务' : ''].filter(Boolean);
    const reminder = reminders.find(r => r[0] === e.Remind);
    const prompts = e.Notified && e.Status < 2 && e.Remind >= 0;
    const later = e.Series ? b.Items.filter(t => t.Series === e.Series && t.Day > e.Day) : [];
    const history = e.History.slice().reverse();
    const seconds = L.snapshot(e).Seconds;
    panel('任务详情', `<div id="tk-detail" data-id="${esc(id)}" data-state="${e.Status}" data-running="${isRunning ? 'yes' : 'no'}">
      <div class="tk-top"><h2>${esc(e.Title)}</h2>
        ${e.Status < 2 || focus ? button('focus', icon('star', 22) + `<span>${focus ? '移出重点' : '今日重点'}</span>`,
          id, 'tk-star' + (focus ? ' is-set' : '')) : ''}
      </div>
      ${hint(meta.join(' · '))}
      <div class="tk-summary">
        <div>${icon('calendar', 16)}${esc(when(e))}</div>
        <div>${icon('clock', 16)}${e.Estimate ? '预计 ' + e.Estimate + ' 分钟' : '手动完成'}${!isRunning ? ' · 已用 ' + duration(L.logged(e)) : ''}</div>
        ${e.DueDay ? `<div class="${e.Status < 2 && e.DueDay < L.day() ? 'danger' : ''}">截止于 ${esc(e.DueDay)}</div>` : ''}
        ${e.Remind >= 0 && reminder ? hint(reminder[1]) : ''}
        ${prompts ? (Number(e.SnoozeUtc) > 0 ? button('snooze-off', '取消稍后提醒', id) :
          row(button('snooze-5', '5 分钟后再提醒', id), button('snooze-15', '15 分钟后', id))) : ''}
      </div>
      ${taskTimers(e)}
      ${e.Note ? `<p class="tk-note">${esc(e.Note)}</p>` : ''}
      ${e.Tags.length ? `<div class="tk-tags">${e.Tags.map(tag => button('tag-list', '#' + esc(tag), tag, 'chip')).join('')}
        ${button('tags', '管理标签', '', 'tk-link')}</div>` : ''}
      ${e.Steps.length ? `<section class="tk-section"><b>检查清单 · ${e.Steps.filter(s => s.Done).length} / ${e.Steps.length}</b>
        ${e.Steps.map((s, i) => `<label class="tk-check"><input type="checkbox" data-tk-step="${i}"
          ${s.Done ? 'checked' : ''}><span>${esc(s.Title)}</span></label>`).join('')}</section>` : ''}
      <section class="tk-section">
        ${e.ParentId ? row(parent ? button('detail', '父任务 · ' + esc(parent.Title), parent.Id, 'tk-title') : hint('父任务在回收站'),
          button('unlink', '解绑', id)) :
          `<div class="tk-section-head"><b>子任务${children.length ? ' · ' + children.length : ''}</b>
            ${row(button('link', '关联已有', id, 'tk-link'), button('child', '新建', id, 'tk-link'))}</div>
          ${children.map(t => row(button('detail', esc(t.Title) + hint(when(t) + ' · ' + states[t.Status]), t.Id, 'tk-title'),
            button('unlink', '解绑', t.Id))).join('')}`}
      </section>
      <details class="tk-details">
        <summary>任务历史 · ${history.length} 条</summary>
        ${Object.keys(seconds).sort().reverse().map(d => hint(d + ' · ' + duration(seconds[d]))).join('')}
        ${history.map(line => `<div class="tk-log">${esc(line)}</div>`).join('') || hint('暂无操作记录')}
      </details>
      ${later.length ? check('DeleteSeries', '删除时包括之后的 ' + later.length + ' 条重复任务', false) : ''}
      ${footer(button('delete', '删除', id, 'btn danger'),
        e.Inbox ? '' : button('locate', '查看当天', id), button('edit', '编辑任务', id, 'primary'))}
    </div>`);
    tick();
  }
  on('detail', id => detail(id));
  on('edit', id => edit(id));
  on('start', id => start(id, false));
  on('pomo', id => start(id, true));
  on('locate', id => {
    const day = current(book(), id).Day;
    close();
    SGPlanner.pick(day);
  });
  on('done', id => {
    change(b => {
      const e = current(b, id);
      L.status(b, e, e.Status >= 2 ? 0 : 2);
    });
    close();
  });
  function changeDetail(act, fn) {
    on(act, id => {
      change(b => fn(b, current(b, id)));
      detail(id);
    });
  }
  changeDetail('focus', (b, e) => L.focus(b, e));
  changeDetail('skip', (_, e) => L.skip(e));
  changeDetail('extend', (_, e) => L.overtime(e, 'extend'));
  changeDetail('continue', (_, e) => L.overtime(e, 'continue'));
  changeDetail('snooze-5', (_, e) => L.snooze(e, 5));
  changeDetail('snooze-15', (_, e) => L.snooze(e, 15));
  changeDetail('snooze-off', (_, e) => L.snooze(e, 0));
  document.addEventListener('change', event => {
    const el = event.target;
    if (!el.matches('input[data-tk-step]')) return;
    const index = el.dataset.tkStep, id = el.closest('#tk-detail').dataset.id;
    const before = el.checked;
    try {
      change(b => {
        const e = current(b, id), step = e.Steps[+index];
        if (!step || step.Title !== el.nextElementSibling.textContent) throw new Error('步骤已更新，请重新打开。');
        step.Done = before;
        e.Customized = true;
        L.record(e, (step.Done ? '完成步骤   ' : '重新打开步骤   ') + step.Title);
      });
      const e = current(book(), id);
      el.closest('section').querySelector('b').textContent = '检查清单 · ' + e.Steps.filter(t => t.Done).length + ' / ' + e.Steps.length;
    } catch (error) { el.checked = !before; toast(error.message); }
  });
  function removeTasks(ids) {
    const active = ids.some(id => L.running(current(book(), id)));
    if (!confirm('将 ' + ids.length + ' 项任务移入回收站吗？' + (active ? '正在计时的任务会立即结算。' : ''))) return;
    const group = L.id(), now = Date.now();
    change(b => {
      for (const id of ids) L.trash(b, current(b, id), now, group);
    }, '已移入回收站');
    close();
  }
  on('delete', id => {
    const e = current(book(), id);
    const box = document.querySelector('#tk-detail [name=DeleteSeries]');
    const later = box && box.checked ? book().Items.filter(t => t.Series === e.Series && t.Day > e.Day) : [];
    removeTasks([id, ...later.map(t => t.Id)]);
  });


  on('child', id => {
    const parent = current(book(), id);
    edit(null, {ParentId:id, Cat:parent.Cat, Day:parent.Inbox ? L.day() : parent.Day});
  });
  on('unlink', (id, el) => {
    const target = el.closest('#tk-detail').dataset.id;
    change(b => L.link(b, current(b, id), null), '已解除关联');
    detail(target);
  });
  on('link', id => {
    const b = book(), parent = current(b, id);
    const parents = new Set(b.Items.concat(b.Trash).map(t => t.ParentId));
    const candidates = b.Items.filter(t => t.Id !== id && !t.ParentId && !parents.has(t.Id) && t.Status !== 3);
    panel('关联已有任务', `<div class="tk-form" id="tk-link" data-id="${esc(id)}">
      ${hint('为「' + parent.Title + '」选择独立任务，保留原计划与计时。')}
      ${input('Query', '', 'search', 'placeholder="搜索标题或备注"')}
      <div id="tk-links"></div>${button('detail', '返回详情', id)}</div>`);
    const query = document.querySelector('#tk-link input');
    function search() {
      const items = candidates.filter(t => L.match(t, {Query:query.value.trim()}));
      document.getElementById('tk-links').innerHTML = items.slice(0, 50).map(t =>
        button('attach', esc(t.Title) + hint(when(t) + ' · ' + states[t.Status]), t.Id, 'tk-title tk-separate')
      ).join('') + (items.length > 50 ? hint('显示前 50 项，输入关键词缩小范围。') : !items.length ? hint('暂无匹配的独立任务。') : '');
    }
    query.oninput = search;
    search();
  });
  on('attach', (id, el) => {
    const parent = el.closest('#tk-link').dataset.id;
    change(b => {
      const child = current(b, id);
      if (child.ParentId || child.Status === 3) throw new Error('这项任务现在无法关联。');
      L.link(b, child, current(b, parent));
    });
    detail(parent);
  });

  // The query belongs to the list view, not to the stored smart list.
  const emptyQuery = () => ({Name:'', Query:'', Category:null, From:null, Until:null, State:0, Plan:0, Due:0, AnyTag:false, Tags:[]});
  let mode = 'all', spec = emptyQuery(), limit = 50;
  function selectList(name) {
    mode = name;
    spec = emptyQuery();
    limit = 50;
  }
  function applyFilter(s) {
    mode = 'all';
    spec = copy(s);
    limit = 50;
    close();
    U.go('list');
  }
  function description(s) {
    const c = book().Categories.find(t => t.Id === s.Category);
    return [
      c && c.Name, s.State === 5 ? '计划已过期' : states[s.State - 1],
      s.Plan === 7 ? s.From + ' 至 ' + s.Until : s.Plan && plans[s.Plan],
      s.Due && deadlines[s.Due],
      s.Tags.map(t => '#' + t).join(s.AnyTag ? ' 或 ' : ' + ')
    ].filter(Boolean).join(' · ');
  }
  function matches() {
    const b = book(), today = L.day();
    if (mode === 'inbox') return b.Items.filter(e => e.Inbox && L.match(e, spec, today)).reverse();
    if (mode === 'all') return b.Items.filter(e => L.match(e, spec, today)).sort((a, b) => {
      if (a.Inbox !== b.Inbox) return a.Inbox ? -1 : 1;
      if (a.Day !== b.Day) return a.Day > b.Day ? -1 : 1;
      return a.Start - b.Start;
    });
    return (mode === 'trash' ? b.Trash : b.Templates).filter(e => L.match(e, spec, today)).reverse();
  }
  const library = () => mode === 'trash' || mode === 'templates';
  function list() {
    const b = book();
    if (spec.Category && !b.Categories.some(c => c.Id === spec.Category)) spec = emptyQuery();
    const inbox = b.Items.filter(e => e.Inbox && e.Status < 2).length;
    const tabs = [['all', '全部'], ['inbox', '收件箱' + (inbox ? ' ' + inbox : '')], ['templates', '模板'], ['trash', '回收站']];
    const detail = description(spec);
    return `<div class="tk-list">
      <div class="between"><h1>清单</h1>${row(button('smart', '智能清单', '', 'tk-link'), button('tags', '管理标签', '', 'tk-link'))}</div>
      <div class="chips">${tabs.map(([key, name]) => button('tab', name, key, 'chip' + (mode === key ? ' active' : ''))).join('')}</div>
      <div class="tk-search">
        <label>${icon('search', 18)}${input('Search', spec.Query, 'search', 'id="tk-query" aria-label="搜索任务" placeholder="搜索标题或备注" maxlength="300"')}</label>
        ${library() ? '' : button('filter', icon('filter', 17) + ' 筛选', '', 'btn')}
      </div>
      ${detail ? `<div class="tk-filter">${hint(detail)}${button('clear', '清空筛选', '', 'tk-link')}</div>` : ''}
      ${mode === 'inbox' ? `<div class="tk-capture">${input('Quick', '', 'text', 'id="tk-inbox" placeholder="记下想法，稍后排期" maxlength="120"')}${button('capture', '添加', '', 'primary')}</div>` : ''}
      <div id="tk-results">${results()}</div>
    </div>`;
  }
  function results() {
    const all = matches(), shown = all.slice(0, limit);
    const total = '共 ' + all.length + ' 项';
    const head = library() ? hint(mode === 'trash' ? '同步至电脑后，删除超过 30 天的任务会自动清理。' :
      '使用模板创建新任务，原任务的计时和完成状态不会带入。') :
      `<div class="between">${hint(total)}${row(button('batch', '批量整理', '', 'tk-link'), button('new', icon('plus', 16) + ' 新建', '', 'tk-link'))}</div>`;
    let content = '';
    if (!all.length) {
      const tip = spec.Query || description(spec) ? '没有符合条件的任务' : {
        all:'清单还是空的', inbox:'收件箱已清空', templates:'编辑任务时可勾选「同时保存为常用模板」', trash:'回收站是空的'
      }[mode];
      content = `<div class="empty">${esc(tip)}</div>`;
    } else if (library()) {
      const groups = new Map();
      for (const e of all) if (e.DeleteGroup) groups.set(e.DeleteGroup, (groups.get(e.DeleteGroup) || 0) + 1);
      for (const e of shown) {
        const trash = mode === 'trash';
        const caption = trash ? '删除于 ' + e.DeletedAt.slice(0, 10) + ' · 已用 ' + duration(L.logged(e)) :
          (hm(e.Start) || '全天') + ' · ' + e.Estimate + ' 分钟';
        content += `<div class="panel tk-library"><b>${esc(e.Title)}</b>${hint(catName(e) + ' · ' + caption)}
          ${row(button(trash ? 'restore' : 'use', trash ? '恢复' : '使用模板', e.Id),
            trash && groups.get(e.DeleteGroup) > 1 ? button('restore-group', '恢复这批', e.Id) : '',
            button(trash ? 'purge' : 'remove-template', trash ? '永久删除' : '移除模板', e.Id, 'tk-link danger'))}
        </div>`;
      }
    } else {
      let previous = '';
      for (const e of shown) {
        const key = e.Inbox ? '收件箱' : e.Day;
        if (mode === 'all' && key !== previous) {
          previous = key;
          content += `<div class="tk-day">${esc(key)}${key === L.day() ? ' · 今天' : ''}</div>`;
        }
        content += U.card(e);
      }
    }
    return head + `<div class="tk-results">${content}</div>` + (limit < all.length ?
      button('more', '查看更多 · 已显示 ' + shown.length + ' / ' + all.length, '', 'btn tk-wide') : '');
  }
  on('more', () => {
    limit += 50;
    document.getElementById('tk-results').innerHTML = results();
  });
  on('tab', key => { selectList(key); U.render(); });
  on('new', () => edit(null, {Inbox:mode === 'inbox', Cat:spec.Category || book().Categories[0].Id}));
  on('clear', () => { spec = emptyQuery(); limit = 50; U.render(); });
  document.addEventListener('input', ev => {
    if (ev.target.id !== 'tk-query') return;
    spec.Query = ev.target.value;
    limit = 50;
    document.getElementById('tk-results').innerHTML = results();
  });
  function capture() {
    const title = document.getElementById('tk-inbox').value.trim();
    if (!title) return toast('先写下一个想法。');
    change(b => {
      const e = L.entry(b, {Title:title, Inbox:true, Cat:spec.Category || b.Categories[0].Id});
      L.record(e, '快速添加到收件箱');
      b.Items.push(e);
    }, '已放入收件箱');
  }
  document.addEventListener('keydown', ev => {
    if (ev.target.id === 'tk-inbox' && ev.key === 'Enter' && !ev.isComposing) {
      ev.preventDefault();
      try { capture(); } catch (error) { toast(error.message); }
    }
  });
  on('capture', capture);
  on('use', id => edit(null, L.planFor(book().Templates.find(t => t.Id === id), U.selected())));
  on('remove-template', id => {
    if (!confirm('移除这个模板吗？原任务会保留。')) return;
    change(b => { b.Templates = b.Templates.filter(t => t.Id !== id); }, '已移除模板');
  });
  on('restore', id => change(b => L.restore(b, b.Trash.find(t => t.Id === id)), '已恢复任务'));
  on('restore-group', id => {
    const source = book().Trash.find(t => t.Id === id);
    if (!source || !source.DeleteGroup) return;
    const group = source.DeleteGroup, n = book().Trash.filter(t => t.DeleteGroup === group).length;
    if (!confirm('恢复同一批删除的 ' + n + ' 项任务吗？')) return;
    change(b => {
      for (const t of b.Trash.filter(t => t.DeleteGroup === group)) L.restore(b, t);
    }, '已恢复 ' + n + ' 项任务');
  });
  on('purge', id => {
    if (!confirm('永久删除这项任务和用时记录吗？之后无法从回收站恢复。')) return;
    change(b => L.purge(b, b.Trash.find(t => t.Id === id)), '已永久删除', false);
  });


  on('batch', () => {
    const items = matches();
    if (!items.length) return toast('当前没有可整理的任务。');
    panel('批量整理', `<div id="tk-batch" class="tk-form">
      ${pair(field('安排日期', date('Day', L.day())), field('目标分类', select('Cat', [['', '保留原分类'], ...cats()], '')))}
      ${hint('改期会保留各自的开始时间和截止日期，也可只调整分类。')}
      <div class="between"><b id="tk-total"></b>${button('select-all', '全选', '', 'tk-link')}</div>
      <div id="tk-picks"></div>
      ${footer(button('batch-delete', '删除', '', 'btn danger'), button('batch-cat', '只改分类'), button('batch-day', '安排日期', '', 'primary'))}
    </div>`);
    const form = document.getElementById('tk-batch'), picked = new Set();
    let cap = 50;
    function count() {
      form.querySelector('#tk-total').textContent = '已选 ' + picked.size + ' / ' + items.length + ' 项';
      form.querySelector('[data-act=tasks-select-all]').textContent = picked.size === items.length ? '取消全选' : '全选';
    }
    function draw() {
      form.querySelector('#tk-picks').innerHTML = items.slice(0, cap).map(e =>
        `<label class="tk-check tk-separate"><input type="checkbox" value="${esc(e.Id)}" ${picked.has(e.Id) ? 'checked' : ''}>
          <span>${esc(e.Title)}${hint(when(e) + ' · ' + catName(e))}</span></label>`).join('') +
        (items.length > cap ? button('batch-more', '显示更多', '', 'btn tk-wide') : '');
      count();
    }
    form.addEventListener('change', ev => {
      if (ev.target.type !== 'checkbox') return;
      if (ev.target.checked) picked.add(ev.target.value);
      else picked.delete(ev.target.value);
      count();
    });
    form.selection = {
      ids: picked,
      all() {
        if (picked.size === items.length) picked.clear();
        else items.forEach(e => picked.add(e.Id));
        draw();
      },
      more() { cap += 50; draw(); }
    };
    draw();
  });
  function batch(action) {
    const form = document.getElementById('tk-batch');
    const ids = [...form.selection.ids];
    if (!ids.length) return toast('请先选择任务。');
    if (action === 'remove') return removeTasks(ids);
    const f = controls(form);
    const day = action === 'day' ? requiredDate(f.Day.value) : null;
    const cat = f.Cat.value;
    if (!cat && !day) return toast('请选择目标分类。');
    change(b => {
      for (const id of ids) {
        const e = current(b, id);
        if (day) L.move(e, day);
        if (cat && cat !== e.Cat) {
          e.Cat = cat;
          e.Customized = true;
          L.record(e, '调整分类   ' + b.Categories.find(c => c.Id === cat).Name);
        }
      }
    }, '已整理 ' + ids.length + ' 项任务');
    close();
  }
  on('select-all', () => document.getElementById('tk-batch').selection.all());
  on('batch-more', () => document.getElementById('tk-batch').selection.more());
  on('batch-delete', () => batch('remove'));
  on('batch-cat', () => batch('cat'));
  on('batch-day', () => batch('day'));

  function allTags(b) {
    const names = new Map();
    for (const item of b.Items.concat(b.Trash, b.Templates, b.SmartLists)) {
      for (const tag of item.Tags) names.set(tag.toLowerCase(), tag);
    }
    return [...names.values()];
  }
  function tagChips() {
    const top = allTags(book()).slice(0, 12);
    return top.length ? `<div class="chips tk-chips">${top.map(tag => button('pick-tag', '#' + esc(tag), tag, 'chip')).join('')}</div>` : '';
  }
  on('pick-tag', (tag, el) => {
    const box = el.closest('.tk-form').querySelector('[name=Tags]');
    const chosen = L.tags(box.value);
    const i = chosen.findIndex(t => eq(t, tag));
    if (i < 0) chosen.push(tag);
    else chosen.splice(i, 1);
    box.value = L.tags(chosen.join(' ')).join(' ');
  });
  on('tag-list', tag => applyFilter(Object.assign(emptyQuery(), {Tags:[tag]})));
  function tagLibrary() {
    const tags = allTags(book());
    panel('管理标签', `<div class="tk-form">
      ${hint('更名或移除时，会一起修改任务、回收站、模板和智能清单。')}
      ${input('Query', '', 'search', 'id="tk-tag-query" placeholder="查找标签"')}
      <div id="tk-tag-results"></div></div>`);
    const query = document.getElementById('tk-tag-query');
    function draw() {
      const text = query.value.trim().replace(/^[#＃]/, '').toLowerCase();
      const visible = tags.filter(tag => tag.toLowerCase().includes(text));
      document.getElementById('tk-tag-results').innerHTML = visible.slice(0, 50).map(tag =>
        row(button('tag-list', '#' + esc(tag), tag, 'tk-title'), button('rename', '更名', tag),
          button('remove-tag', '移除', tag, 'tk-link danger'))).join('') +
        (!visible.length ? hint('暂无匹配标签，编辑任务时可以添加。') : visible.length > 50 ? hint('显示前 50 项。') : '');
    }
    query.oninput = draw;
    draw();
  }
  function rename(tag, name) {
    const next = copy(spec);
    change(b => {
      for (const item of b.Items.concat(b.Trash, b.Templates, b.SmartLists, next)) {
        const i = item.Tags.findIndex(t => eq(tag, t));
        if (i < 0) continue;
        if (name) item.Tags[i] = name;
        else item.Tags.splice(i, 1);
      }
    }, name ? '标签已更名' : '标签已移除');
    spec = next;
    U.render();
    tagLibrary();
  }
  on('tags', tagLibrary);
  on('rename', tag => {
    const value = prompt('将 #' + tag + ' 更名为', tag);
    if (value === null) return;
    const names = L.tags(value);
    if (names.length !== 1) return toast('请填写一个标签名。');
    if (!eq(names[0], tag) && allTags(book()).some(t => eq(t, names[0]))) return toast('已存在同名标签。');
    rename(tag, names[0]);
  });
  on('remove-tag', tag => {
    if (confirm('确定从全部任务、模板、回收站和智能清单中移除 #' + tag + ' 吗？')) rename(tag, null);
  });

  function smartLibrary() {
    const saved = book().SmartLists;
    panel('智能清单', `<div class="tk-form">
      ${hint('按保存的条件查找任务，每天自动更新结果。')}
      ${saved.map(s => row(button('open-smart', esc(s.Name) + hint([s.Query, description(s)].filter(Boolean).join(' · ') || '全部任务'),
        s.Name, 'tk-title'), button('edit-smart', '编辑', s.Name))).join('') || hint('还没有保存的清单。')}
      ${footer(button('filter', '用当前条件新建', '', 'primary'))}
    </div>`);
  }
  function filter(existing) {
    const s = existing || (library() ? emptyQuery() : copy(spec));
    if (!existing && mode === 'inbox') s.Plan = 8;
    panel(existing ? '编辑智能清单' : '筛选条件', `<div id="tk-filter" class="tk-form" data-original="${esc(existing ? s.Name : '')}">
      ${input('Query', s.Query, 'search', 'placeholder="搜索标题或备注" maxlength="300"')}
      ${pair(field('任务状态', select('State', ['全部状态', ...states, '计划已过期'], s.State)),
        field('分类', select('Category', [['', '全部分类'], ...cats()], s.Category || '')))}
      ${pair(field('计划日期', select('Plan', plans, s.Plan)), field('截止日期', select('Due', deadlines, s.Due)))}
      ${pair(field('开始日期', date('From', s.From || L.day())), field('结束日期', date('Until', s.Until || L.day())), 'tk-range')}
      ${field('标签', input('Tags', s.Tags.join(' '), 'text', 'maxlength="600" placeholder="用空格或逗号分隔"'))}
      ${tagChips()}
      ${check('AnyTag', '匹配任一标签即可', s.AnyTag)}
      ${field('智能清单名称', input('Name', existing ? s.Name : '', 'text', 'placeholder="保存为智能清单时填写" maxlength="40"'))}
      ${footer(existing ? button('delete-smart', '删除清单', s.Name, 'btn danger') : button('apply', '仅应用'),
        button('save-smart', '保存并应用', '', 'primary'))}
    </div>`);
    const form = document.getElementById('tk-filter'), plan = controls(form).Plan;
    const show = () => { form.querySelector('.tk-range').hidden = plan.value !== '7'; };
    plan.onchange = show;
    show();
  }
  function apply(save) {
    const form = document.getElementById('tk-filter'), f = controls(form);
    const item = {Name:f.Name.value.trim(), Query:f.Query.value.trim(), State:+f.State.value, Plan:+f.Plan.value,
      Due:+f.Due.value, Category:f.Category.value || null, Tags:L.tags(f.Tags.value), AnyTag:f.AnyTag.checked,
      From:null, Until:null};
    if (item.Plan === 7) {
      item.From = requiredDate(f.From.value);
      item.Until = requiredDate(f.Until.value);
      if (item.From > item.Until) return toast('结束日期不能早于开始日期。');
    }
    if (save) {
      if (!item.Name) return toast('请填写清单名称。');
      const original = form.dataset.original;
      change(b => {
        const existing = b.SmartLists.findIndex(s => s.Name === original);
        if (original && existing < 0) throw new Error('清单已变更，请重新打开。');
        if (b.SmartLists.some((s, i) => i !== existing && eq(s.Name, item.Name))) throw new Error('已有同名清单。');
        if (existing < 0) b.SmartLists.push(item);
        else b.SmartLists[existing] = item;
      }, '已保存智能清单');
    }
    applyFilter(item);
  }
  on('smart', smartLibrary);
  on('filter', () => filter(null));
  on('apply', () => apply(false));
  on('save-smart', () => apply(true));
  on('open-smart', name => applyFilter(book().SmartLists.find(s => s.Name === name)));
  on('edit-smart', name => filter(book().SmartLists.find(s => s.Name === name)));
  on('delete-smart', name => {
    if (!confirm('删除智能清单「' + name + '」吗？原任务会保留。')) return;
    change(b => { b.SmartLists = b.SmartLists.filter(s => s.Name !== name); }, '已删除清单');
    smartLibrary();
  });
  globalThis.SGTasks = {edit, detail, start, list, tick, selectList};
})();
