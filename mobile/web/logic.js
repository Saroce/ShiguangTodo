// Shared Windows model, with tick fields encoded as decimal strings on the wire.
// All calendar keys are local dates. UTC is only used for measuring elapsed time.
(function (root) {
  "use strict";
  const pad = n => String(n).padStart(2, "0");
  const floor = Math.floor;
  const states = ["未开始", "进行中", "已完成", "已取消"];
  function check(ok, message) { if (!ok) throw new Error(message); }
  function id() {
    const bytes = root.crypto.getRandomValues(new Uint8Array(16));
    bytes[6] = (bytes[6] & 15) | 64;
    bytes[8] = (bytes[8] & 63) | 128;
    return Array.from(bytes, x => x.toString(16).padStart(2, "0")).join("");
  }
  function day(now = Date.now()) {
    const d = new Date(now);
    return String(d.getFullYear()).padStart(4, "0") + "-" + pad(d.getMonth() + 1) + "-" + pad(d.getDate());
  }
  function local(key) { return new Date(key + "T00:00:00"); }
  function stamp(now) {
    const d = new Date(now);
    return day(d) + "T" + pad(d.getHours()) + ":" + pad(d.getMinutes()) + ":" + pad(d.getSeconds());
  }
  function validDay(key) {
    return typeof key === "string" && /^\d{4}-\d{2}-\d{2}$/.test(key) &&
      key >= "1902-01-01" && key <= "2099-12-31" && day(local(key)) === key;
  }
  function add(key, count) {
    const d = local(key);
    d.setDate(d.getDate() + count);
    return day(d);
  }
  function addMonths(key, count) {
    const d = local(key);
    const end = new Date(d.getFullYear(), d.getMonth() + count + 1, 0);
    end.setDate(Math.min(d.getDate(), end.getDate()));
    return day(end);
  }
  // Date-only strings are interpreted as UTC here to count calendar days across DST.
  const daysApart = (a, b) => (Date.parse(a) - Date.parse(b)) / 86400000;
  const weekday = key => (local(key).getDay() + 6) % 7;
  const monday = key => add(key, -weekday(key));
  function record(e, message, now = Date.now()) {
    e.History.push(stamp(now).replace("T", " ") + "   " + message);
    return true;
  }
  function newBook() {
    return {
      Categories: [
        {Id:id(), Name:"工作", Color:"#398FE6", Goal:1080},
        {Id:id(), Name:"学习", Color:"#35B98B", Goal:480},
        {Id:id(), Name:"生活", Color:"#F5994D", Goal:240}
      ],
      Items:[], Trash:[], Templates:[], Habits:[], SmartLists:[],
      TimerMode:0, UsePomodoro:false, Rhythm:{Focus:25, Short:5, Long:15, Rounds:4}
    };
  }
  function entry(book, patch = {}) {
    const key = patch.Day || day();
    const e = {
      Id:id(), Title:"", Cat:book ? book.Categories[0].Id : null, Day:key,
      Original:patch.Inbox ? null : key, Note:"", Series:null, StartedAt:null, DoneAt:null,
      Start:-1, Estimate:30, Status:0, Priority:0, Remind:-1, Notified:false, Customized:false,
      FocusDay:null, Inbox:false, DueDay:null, ParentId:null, Tags:[], Steps:[],
      SnoozeUtc:"0", LastReminderUtc:"0", TimerMode:0, ExtraSeconds:0,
      Order:0, DeletedAt:null, DeleteGroup:null, History:[], Running:"0", Seconds:{}, Pomodoro:null
    };
    for (const field of Object.keys(e)) if (patch[field] !== undefined) e[field] = patch[field];
    if (e.Inbox) { e.Start = e.Remind = -1; e.Series = null; }
    return e;
  }
  function tags(text) {
    const list = [], seen = new Set();
    for (const tag of (text || "").split(/[\s#＃,，;；]+/)) {
      const key = tag.toUpperCase();
      if (!tag || seen.has(key)) continue;
      check(tag.length <= 24, "每个标签最多 24 个字符");
      check(!/[\x00-\x1f\x7f-\x9f]/.test(tag), "标签中不能使用控制字符");
      seen.add(key);
      list.push(tag);
    }
    check(list.length <= 20, "每项最多 20 个标签");
    return list;
  }

  // Use the whole-millisecond prefix, never parse 18 decimal digits into a Number.
  // Rounding up preserves the .NET deadline comparison at sub-millisecond boundaries.
  const epoch = 62135596800000;
  const ticks = now => String(+now + epoch) + "0000";
  function milliseconds(t, ceil = false) {
    const digits = String(t);
    return Number(digits.slice(0, -4)) - epoch + (ceil && +digits.slice(-4) ? 1 : 0);
  }
  const running = e => +e.Running > 0;
  const logged = e => Object.values(e.Seconds).reduce((sum, seconds) => sum + seconds, 0);
  const active = book => book.Items.find(running) || book.Items.find(e => e.Status === 1) || null;

  // A skip is recorded in wall time and carries the total offset in the original
  // schedule. Automatic phase transitions never need to write the book.
  function offsetAt(run, seconds, schedule = false) {
    const skips = run.Skips;
    let lo = 0, hi = skips.length;
    while (lo < hi) {
      const mid = floor((lo + hi) / 2), skip = skips[mid];
      if (skip.Wall + (schedule ? skip.Offset : 0) <= seconds) lo = mid + 1;
      else hi = mid;
    }
    return lo ? skips[lo - 1].Offset : 0;
  }
  function phaseAt(run, wall) {
    const r = run.Rhythm, seconds = wall + offsetAt(run, wall);
    const focus = r.Focus * 60, short = r.Short * 60, long = r.Long * 60;
    const cycle = (focus + short) * r.Rounds + long - short;
    const within = seconds % cycle, index = Math.min(r.Rounds - 1, floor(within / (focus + short)));
    const completed = floor(seconds / cycle) * r.Rounds + index;
    const pos = within - index * (focus + short), rest = pos >= focus, last = index === r.Rounds - 1;
    const duration = !rest ? focus : last ? long : short;
    return {
      rest, label: !rest ? "专注" : last ? "长休息" : "短休息", round: completed + 1, duration,
      remaining: duration - (rest ? pos - focus : pos), worked: completed * focus + Math.min(pos, focus)
    };
  }
  function wallForFocus(run, seconds) {
    if (seconds <= 0) return 0;
    if (!run) return seconds;
    const r = run.Rhythm;
    const breaks = floor((seconds - 1) / (r.Focus * 60));
    const schedule = seconds + 60 * (breaks * r.Short + floor(breaks / r.Rounds) * (r.Long - r.Short));
    return schedule - offsetAt(run, schedule, true);
  }
  function timer(e, now = Date.now()) {
    const old = logged(e), hasLimit = e.Estimate > 0;
    const budget = e.Estimate * 60 + e.ExtraSeconds - old;
    const startMs = milliseconds(e.Running, true);
    const deadline = running(e) && hasLimit ? startMs + wallForFocus(e.Pomodoro, budget) * 1000 : null;
    const end = e.TimerMode === 0 && deadline !== null ? Math.min(+now, deadline) : +now;
    const wall = running(e) ? Math.max(0, floor((end - startMs) / 1000)) : 0;
    const phase = e.Pomodoro ? phaseAt(e.Pomodoro, wall) : null;
    const elapsed = phase ? phase.worked : wall, left = hasLimit ? budget - elapsed : null;
    if (phase && e.TimerMode === 0 && !phase.rest && left > 0 && left < phase.remaining) {
      phase.duration -= phase.remaining - left;
      phase.remaining = left;
    }
    return {
      wall, elapsed, logged: old, total: old + elapsed, left, deadline, phase,
      overtime: deadline !== null && +now >= deadline && e.TimerMode !== 0
    };
  }
  function start(book, e, pomodoro = book.UsePomodoro, now = Date.now()) {
    if (pomodoro == null) pomodoro = book.UsePomodoro;
    const current = active(book);
    check(book.Items.includes(e) && e.Status < 2 && !running(e), "该任务无法开始计时");
    check(!current || current === e, "请先完成「" + (current && current.Title) + "」");
    check(e.Estimate === 0 || logged(e) < e.Estimate * 60, "预计时长已用完，请增加预计时长或改为 0 分钟");
    e.Status = 1;
    e.StartedAt = e.DoneAt = null;
    e.Running = ticks(now);
    e.TimerMode = book.TimerMode;
    e.ExtraSeconds = 0;
    const r = book.Rhythm;
    e.Pomodoro = pomodoro ? {Rhythm:{...r}, Skips:[]} : null;
    return record(e, !pomodoro ? "开始计时" : "开始番茄钟   专注 " + r.Focus +
      " 分钟 · 短休息 " + r.Short + " 分钟 · 每 " + r.Rounds + " 轮长休息 " + r.Long + " 分钟", now);
  }
  function finishTimer(e, now, info) {
    const begin = milliseconds(e.Running);
    e.StartedAt = stamp(begin);
    const due = e.TimerMode === 0 && info.deadline !== null && +now >= info.deadline;
    e.DoneAt = stamp(due ? begin + info.wall * 1000 : Math.max(+now, begin));
    // Sum adjacent cumulative differences at local midnight, including skipped breaks.
    const origin = floor(begin / 1000) * 1000, end = origin + info.wall * 1000;
    let cursor = origin, worked = 0;
    while (cursor < end) {
      const d = new Date(cursor), key = day(d);
      const next = Math.min(end, +new Date(d.getFullYear(), d.getMonth(), d.getDate() + 1));
      const elapsed = (next - origin) / 1000;
      const total = e.Pomodoro ? phaseAt(e.Pomodoro, elapsed).worked : elapsed;
      if (total > worked) e.Seconds[key] = (e.Seconds[key] || 0) + total - worked;
      worked = total;
      cursor = next;
    }
    e.Running = "0";
    e.ExtraSeconds = e.TimerMode = 0;
    e.Pomodoro = null;
  }
  function snapshot(e, now = Date.now()) {
    if (!running(e)) return e;
    const copy = {...e, Seconds:{...e.Seconds}};
    finishTimer(copy, now, timer(e, now));
    return copy;
  }
  const span = s => (s >= 60 ? floor(s / 60) + " 分钟" : "") +
    (s < 60 || s % 60 ? (s < 60 ? "" : " ") + s % 60 + " 秒" : "");
  function status(book, e, state, now = Date.now()) {
    check(Number.isInteger(state) && states[state], "任务状态无效");
    if (state === 1) {
      const current = active(book);
      check(!current || current === e, "已有任务进行中，请先完成当前任务");
    }
    if (state === e.Status) return true;
    if (running(e)) {
      check(state === 2, "正在计时，只能完成任务");
      const info = timer(e, now);
      const summary = e.Pomodoro ? "   专注 " + span(info.elapsed) + "，休息 " + span(info.wall - info.elapsed) : "";
      finishTimer(e, now, info);
      record(e, "计时结束   " + e.StartedAt.replace("T", " ") + " 至 " + e.DoneAt.replace("T", " ") + summary,
        new Date(e.DoneAt));
    } else {
      if (state === 2) e.DoneAt = stamp(now);
      else {
        if (e.StartedAt && e.DoneAt && !e.History.some(x => x.includes(e.StartedAt.replace("T", " ")))) {
          record(e, "原计时   " + e.StartedAt + " 至 " + e.DoneAt, now);
        }
        e.StartedAt = e.DoneAt = null;
      }
      record(e, states[state], now);
    }
    if (state >= 2) e.SnoozeUtc = "0";
    if (state === 3) e.FocusDay = null;
    e.Status = state;
    return true;
  }
  function completeDue(book, now = Date.now()) {
    let changed = false;
    for (const e of book.Items) {
      if (!running(e) || e.TimerMode !== 0 || !e.Estimate) continue;
      if (+now >= timer(e, now).deadline) {
        status(book, e, 2, now);
        changed = true;
      }
    }
    return changed;
  }
  function skip(e, now = Date.now()) {
    const info = timer(e, now);
    check(running(e) && info.phase && info.phase.rest && !(e.TimerMode === 0 &&
      info.deadline !== null && +now >= info.deadline), "当前没有可跳过的休息");
    const run = e.Pomodoro;
    run.Skips.push({Wall:info.wall, Offset:offsetAt(run, info.wall) + info.phase.remaining});
    return record(e, "跳过剩余休息，开始下一轮专注", now);
  }
  function overtime(e, choice, now = Date.now()) {
    const info = timer(e, now);
    check(e.TimerMode === 2 && info.overtime, "当前不需要选择超时操作");
    if (choice === "extend") {
      const extra = info.total - e.Estimate * 60 + 900;
      check(extra <= 36500 * 86400, "已达到延长上限");
      e.ExtraSeconds = extra;
      return record(e, "到点后再计 15 分钟", now);
    }
    check(choice === "continue", "超时操作无效");
    e.TimerMode = 1;
    return record(e, "到点后继续计时", now);
  }
  function needsSettlement(e, minutes, now = Date.now()) {
    return running(e) && e.TimerMode === 0 && minutes > 0 && timer(e, now).total >= minutes * 60;
  }
  function setEstimate(e, minutes, now = Date.now()) {
    check(Number.isInteger(minutes) && minutes >= 0 && minutes <= 1440, "预计用时请填写 0 至 1440 的整数分钟");
    if (running(e) && e.TimerMode === 0 &&
        ((e.Estimate > 0 && +now >= timer(e, now).deadline) || needsSettlement(e, minutes, now))) {
      status(null, e, 2, now);
    }
    if (e.Estimate !== minutes) e.ExtraSeconds = 0;
    e.Estimate = minutes;
    return true;
  }

  function resetReminder(e) {
    e.Notified = false;
    e.SnoozeUtc = e.LastReminderUtc = "0";
    return true;
  }
  function hasReminder(e) {
    return !e.Inbox && e.Status < 2 && e.DeletedAt == null && e.Start >= 0 && e.Remind >= 0;
  }
  function dueReminders(book, now = Date.now()) {
    return book.Items.filter(e => {
      if (!hasReminder(e)) return false;
      if (+e.SnoozeUtc) return milliseconds(e.SnoozeUtc, true) <= +now;
      if (e.Notified) return false;
      const from = local(e.Day), to = local(e.Day);
      from.setMinutes(e.Start - e.Remind);
      to.setMinutes(e.Start + Math.max(e.Estimate, 15));
      return +from <= +now && +now <= +to;
    });
  }
  function notified(e, now = Date.now()) {
    e.Notified = true;
    e.LastReminderUtc = ticks(now);
    e.SnoozeUtc = "0";
    return true;
  }
  function snooze(e, minutes, now = Date.now()) {
    check(hasReminder(e) && e.Notified, "该任务当前没有可延后的提醒");
    check([0, 5, 15].includes(minutes), "请选择 5 分钟或 15 分钟");
    e.SnoozeUtc = minutes ? ticks(+now + minutes * 60000) : "0";
    return record(e, minutes ? minutes + " 分钟后再次提醒" : "取消稍后提醒", now);
  }

  function planFor(e, key) {
    check(validDay(key), "日期请选在 1902 至 2099 年之间");
    const due = e.DueDay && !e.Inbox ? add(key, daysApart(e.DueDay, e.Day)) : e.DueDay;
    return entry(null, {
      Title:e.Title, Cat:e.Cat, Day:key, Start:e.Start, Tags:[...e.Tags],
      Steps:e.Steps.map(s => ({Title:s.Title, Done:false})), DueDay:due,
      Estimate:e.Estimate, Remind:e.Remind, Note:e.Note, Priority:e.Priority
    });
  }
  function repeat(book, e, rule, until) {
    if (!rule) return [];
    check([1, 2, 3, 4].includes(rule) && !e.Inbox && !e.ParentId, "收件箱任务或子任务不支持重复");
    check(validDay(until) && until > e.Day && daysApart(until, e.Day) <= 730,
      "重复截止日需在任务日期之后的两年内");
    const series = id(), copies = [];
    for (let n = 1; ; n++) {
      const date = rule === 4 ? addMonths(e.Day, n) : add(e.Day, rule === 3 ? n * 7 : n);
      if (date > until) break;
      if (rule === 2 && weekday(date) >= 5) continue;
      const copy = planFor(e, date);
      copy.Series = series;
      copies.push(copy);
    }
    e.Series = series;
    book.Items.push(...copies);
    return copies;
  }
  function focus(book, e, today = day()) {
    check(book.Items.includes(e) && e.Status !== 3, "该任务不可加入今日重点");
    const add = e.FocusDay !== today;
    if (add) {
      check(e.Status !== 2, "已完成的任务不能再加入今日重点");
      check(book.Items.filter(t => t.FocusDay === today && t.Status !== 3).length < 3, "今日重点最多 3 项");
    }
    e.FocusDay = add ? today : null;
    return record(e, add ? "加入今日重点" : "移出今日重点");
  }
  function move(e, key, start = e.Start) {
    const inbox = key === null;
    check(inbox || validDay(key), "计划日期请选在 1902 至 2099 年之间");
    check(Number.isInteger(start) && start >= -1 && start < 1440, "开始时间无效");
    if (inbox) start = -1;
    if (inbox === e.Inbox && (inbox || e.Day === key) && e.Start === start) return true;
    const old = e.Inbox ? "收件箱" : e.Day;
    const clock = value => value < 0 ? "" : " " + pad(floor(value / 60)) + ":" + pad(value % 60);
    const from = old + clock(e.Start);
    if (inbox || old !== key) e.Order = 0;
    if (inbox) e.Series = null;
    else {
      e.Day = key;
      if (e.Inbox && !e.Original) e.Original = key;
    }
    e.Inbox = inbox;
    e.Start = start;
    if (start === -1) e.Remind = -1;
    resetReminder(e);
    e.Customized = true;
    return record(e, "改期   " + from + " → " + (inbox ? "收件箱" : key + clock(start)));
  }
  function link(book, child, parent) {
    check(book.Items.includes(child), "子任务不存在");
    if (parent) {
      check(parent !== child && book.Items.includes(parent) && !parent.ParentId &&
        !book.Items.concat(book.Trash).some(t => t.ParentId === child.Id), "只支持一层父子关系");
    }
    child.ParentId = parent ? parent.Id : null;
    child.Customized = true;
    return record(child, parent ? "关联父任务   " + parent.Title : "解除父任务关联");
  }
  function trash(book, e, now = Date.now(), groupId = id()) {
    const i = book.Items.indexOf(e);
    check(i !== -1, "任务不存在");
    if (running(e)) status(book, e, 2, now);
    else if (e.Status === 1) status(book, e, 0, now);
    e.DeletedAt = stamp(now);
    e.DeleteGroup = groupId;
    e.FocusDay = null;
    e.SnoozeUtc = "0";
    book.Items.splice(i, 1);
    book.Trash.push(e);
    return record(e, "移入回收站", now);
  }
  function restore(book, e, now = Date.now()) {
    const i = book.Trash.indexOf(e);
    check(i !== -1, "回收站中没有这项任务");
    if (!book.Categories.some(c => c.Id === e.Cat)) e.Cat = book.Categories[0].Id;
    e.DeletedAt = e.DeleteGroup = null;
    book.Trash.splice(i, 1);
    book.Items.push(e);
    return record(e, "从回收站恢复", now);
  }
  function purge(book, e, now = Date.now()) {
    const i = book.Trash.indexOf(e);
    check(i !== -1, "回收站中没有这项任务");
    book.Trash.splice(i, 1);
    for (const child of book.Items.concat(book.Trash)) {
      if (child.ParentId === e.Id) {
        child.ParentId = null;
        record(child, "父任务已永久删除，保留为独立任务", now);
      }
    }
    return true;
  }

  function habitPlanned(h, key) {
    return h.WeeklyGoal > 0 || !!(h.Weekdays & (1 << weekday(key)));
  }
  function habitToggle(h, key, today = day()) {
    check(validDay(key) && key >= h.Since && key <= today, "只能补录开始日期至今天的打卡");
    const i = h.Days.indexOf(key);
    if (i === -1) {
      check(habitPlanned(h, key), "这一天是休息日");
      h.Days.push(key);
    } else h.Days.splice(i, 1);
    return true;
  }
  function weekStats(h, first, marks) {
    let count = 0, goal = 0;
    for (let i = 0; i < 7; i++) {
      const date = add(first, i);
      if (date < h.Since || !(h.WeeklyGoal || (h.Weekdays & (1 << i)))) continue;
      goal++;
      if (marks.has(date)) count++;
    }
    return {count, goal:h.WeeklyGoal ? Math.min(goal, h.WeeklyGoal) : goal};
  }
  function habitWeek(h, key, today = day()) {
    return weekStats(h, monday(key), new Set(h.Days.filter(d => d <= today)));
  }
  function habitProgress(h, today = day()) {
    const marks = new Set(h.Days.filter(d => d <= today));
    const current = monday(today);
    let periods = 0, met = 0, streak = 0, best = 0;
    function period(done, pending) {
      if (!done && pending) return;
      periods++;
      if (done) {
        met++;
        streak++;
        best = Math.max(best, streak);
      } else streak = 0;
    }
    if (h.WeeklyGoal) {
      for (let d = monday(h.Since); d <= current; d = add(d, 7)) {
        const week = weekStats(h, d, marks);
        period(week.count >= week.goal, d === current);
      }
    } else {
      for (let d = h.Since; d <= today; d = add(d, 1)) {
        if (habitPlanned(h, d)) period(marks.has(d), d === today);
      }
    }
    return {met, periods, streak, best, ...weekStats(h, current, marks)};
  }
  function match(e, list, today = day()) {
    if (list.Category && list.Category !== e.Cat) return false;
    const p = list.Plan || 0;
    if (p && e.Inbox !== (p === 8)) return false;
    if (p === 1 && e.Day !== today) return false;
    if (p === 2 && e.Day !== add(today, 1)) return false;
    if (p === 3 && (e.Day < today || e.Day > add(today, 6))) return false;
    if (p === 4 || p === 5) {
      const first = add(monday(today), p === 4 ? 0 : 7);
      if (e.Day < first || e.Day > add(first, 6)) return false;
    }
    if (p === 6 && e.Day.slice(0, 7) !== today.slice(0, 7)) return false;
    if (p === 7 && (e.Day < list.From || e.Day > list.Until)) return false;
    if (list.State === 5) {
      if (e.Inbox || e.Status >= 2 || running(e) || e.Day >= today) return false;
    } else if (list.State && e.Status !== list.State - 1) return false;
    if (list.Due) {
      if (list.Due <= 3 && e.Status >= 2) return false;
      if (list.Due === 5 ? e.DueDay : !e.DueDay) return false;
      if (list.Due === 1 && e.DueDay !== today) return false;
      if (list.Due === 2 && (e.DueDay < today || e.DueDay > add(today, 2))) return false;
      if (list.Due === 3 && e.DueDay >= today) return false;
    }
    if (list.Query) {
      const term = list.Query.toUpperCase();
      if (!e.Title.toUpperCase().includes(term) && !e.Note.toUpperCase().includes(term)) return false;
    }
    if (!list.Tags || !list.Tags.length) return true;
    const labels = new Set(e.Tags.map(t => t.toUpperCase()));
    const has = t => labels.has(t.toUpperCase());
    return list.AnyTag ? list.Tags.some(has) : list.Tags.every(has);
  }
  function estimate(book, cat, title = "", excludeId) {
    let sum = 0, count = 0, exactSum = 0, exactCount = 0;
    const key = title.trim().toUpperCase();
    for (const e of book.Items) {
      if (e.Status !== 2 || running(e) || e.Id === excludeId || e.Cat !== cat) continue;
      const actual = logged(e);
      if (actual <= 0) continue;
      sum += actual;
      count++;
      if (key && e.Title.trim().toUpperCase() === key) { exactCount++; exactSum += actual; }
    }
    if (!count) return null;
    const average = (exactCount ? exactSum / exactCount : sum / count) / 60;
    return {count:exactCount || count, average, minutes:Math.max(1, Math.min(1440, Math.round(average))), exact:!!exactCount};
  }

  // Only infer an unambiguous leading date/time and a trailing duration.
  // The caller can always choose the literal draft instead.
  const number = "(?:[0-9]{1,4}|[零〇一二两三四五六七八九十]{1,3})";
  const period = "凌晨|早上|上午|中午|下午|晚上";
  const datePattern = new RegExp("^(?:(今天|今日|明天|明日|后天|大后天)|" +
    "(本|这|下|下下)?(?:周|星期)([一二三四五六日天])|" +
    "(?:([0-9]{4})年)?(" + number + ")月(" + number + ")[日号]|" +
    "(?:([0-9]{4})/)?([0-9]{1,2})/([0-9]{1,2})|" +
    "([0-9]{4})-([0-9]{1,2})-([0-9]{1,2}))");
  const clockPattern = new RegExp("^(?:(" + period + ")\\s*)?(?:([0-9]{1,2})[:：]([0-9]{2})|" +
    "(" + number + ")[点时](?:(" + number + ")分?|(半)|整)?)");
  const durationPattern = new RegExp("(?:^|[\\s,，]+)(?:(半)\\s*个?小时|" +
    "(" + number + ")(\\.5|个半)?\\s*个?小时(?:\\s*(?:(半)|(" + number + ")\\s*分钟?))?|" +
    "(" + number + ")\\s*分钟)$");
  const otherTime = new RegExp("^(?:" + period + "|" + number + "[:：点时]|[0-9]+[年月/])");
  const durationHint = /(?:^|[\s,，])[+\-0-9.]+\s*个?(?:分钟|小时)$/;
  function readNumber(token) {
    if (/^[0-9]+$/.test(token)) return Number(token);
    const digits = "零一二三四五六七八九";
    const t = token.replace(/两/g, "二").replace(/〇/g, "零");
    if (t.length === 1) return t === "十" ? 10 : digits.indexOf(t);
    if (t.length === 2 && t[0] === "零") return digits.indexOf(t[1]);
    const split = t.indexOf("十");
    if (split < 0 || split > 1 || t.length > split + 2) return -1;
    const tens = split ? digits.indexOf(t[0]) : 1;
    const units = split === t.length - 1 ? 0 : digits.indexOf(t[split + 1]);
    return tens <= 0 || units < 0 ? -1 : tens * 10 + units;
  }
  function readDate(m, today) {
    if (m[1]) return add(today, m[1] === "大后天" ? 3 : m[1] === "后天" ? 2 : m[1][0] === "明" ? 1 : 0);
    if (m[3]) {
      const dow = "一二三四五六日".indexOf(m[3].replace("天", "日"));
      const date = add(monday(today), dow + (m[2] === "下" ? 7 : m[2] === "下下" ? 14 : 0));
      return !m[2] && date < today ? add(date, 7) : date;
    }
    const y = m[4] || m[7] || m[10];
    const month = readNumber(m[5] || m[8] || m[11]);
    const date = readNumber(m[6] || m[9] || m[12]);
    const monthDay = pad(month) + "-" + pad(date);
    const year = y || +today.slice(0, 4) + (monthDay < today.slice(5) ? 1 : 0);
    return year + "-" + monthDay;
  }
  function readClock(m) {
    const part = m[1], minute = m[3] || m[5] ? readNumber(m[3] || m[5]) : m[6] ? 30 : 0;
    let hour = readNumber(m[2] || m[4]);
    if (hour < 0 || hour > 23 || minute < 0 || minute > 59) return -1;
    if (part) {
      if (hour > 12 || (hour === 0 && part !== "凌晨")) return -1;
      if (part === "中午" && ![11, 12, 1, 2].includes(hour)) return -1;
      if (hour === 12 && ["上午", "早上", "晚上"].includes(part)) return -1;
      if (part === "凌晨" && hour === 12) hour = 0;
      if ((part === "下午" || part === "晚上" || (part === "中午" && hour <= 2)) && hour < 12) hour += 12;
    }
    return hour * 60 + minute;
  }
  function readDuration(m) {
    const hours = m[2] ? readNumber(m[2]) : 0;
    const minutes = m[5] || m[6] ? readNumber(m[5] || m[6]) : 0;
    if (hours < 0 || minutes < 0 || (m[2] && minutes >= 60) || (m[3] && (m[4] || m[5]))) return -1;
    return hours * 60 + minutes + (m[1] || m[3] || m[4] ? 30 : 0);
  }
  const separated = (text, prefix) => /[\s，,]/.test(text.charAt(prefix[0].length));
  const after = (text, prefix) => text.slice(prefix[0].length).trimStart().replace(/^[,，]+/, "").trimStart();
  function parse(input, selectedDay = day(), today = day()) {
    if (!input || input.length > 120) return null;
    let text = input.trim(), estimate = 30, start = -1, key = selectedDay;
    const duration = text.match(durationPattern);
    if (duration) {
      estimate = readDuration(duration);
      text = text.slice(0, duration.index).trimEnd();
      if (estimate < 0 || estimate > 1440 || durationPattern.test(text)) return null;
    }
    if (durationHint.test(text)) return null;
    const date = text.match(datePattern);
    if (date) {
      key = readDate(date, today);
      const split = separated(text, date);
      text = after(text, date);
      if (!validDay(key) || (!split && !clockPattern.test(text))) return null;
    }
    const time = text.match(clockPattern);
    if (time) {
      start = readClock(time);
      if (start < 0 || !separated(text, time)) return null;
      text = after(text, time);
    }
    if ((!duration && !date && !time) || !text || datePattern.test(text) || otherTime.test(text)) return null;
    return {Title:text, Day:key, Original:key, Start:start, Estimate:estimate};
  }

  root.SGLogic = Object.freeze({
    id, newBook, entry, day, add, addMonths, monday, validDay, record, tags, parse,
    active, running, logged, timer, snapshot, start, status, completeDue, skip, overtime,
    needsSettlement, setEstimate, resetReminder, dueReminders, notified, snooze,
    planFor, repeat, focus, move, link, trash, restore, purge,
    habitPlanned, habitToggle, habitWeek, habitProgress, match, estimate
  });
})(globalThis);
