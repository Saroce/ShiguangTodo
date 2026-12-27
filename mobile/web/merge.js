// Shared by the mobile client and the sync service. No reliance on device clocks.
(function (root) {
  'use strict';

  const groups = ['Items', 'Trash', 'Templates'];
  const has = (o, k) => Object.prototype.hasOwnProperty.call(o, k);
  const copy = value => JSON.parse(JSON.stringify(value));
  const words = s => s ? s.split(' ') : [];
  const isInt = (v, min, max) => Number.isSafeInteger(v) && v >= min && v <= max;
  const text = (v, max = Infinity) => typeof v === 'string' && v.length <= max && !v.includes('\0');
  const named = (v, max) => text(v, max) && !!v.trim();
  const validId = v => text(v, 128) && /^[a-zA-Z0-9_-]+$/.test(v)
    && !['__proto__', 'constructor', 'prototype'].includes(v);
  function object(v) {
    if (!v || typeof v !== 'object' || Array.isArray(v)) return false;
    const proto = Object.getPrototypeOf(v);
    return !proto || Object.getPrototypeOf(proto) === null;
  }
  // A partial object could turn an omitted collection into a mass deletion.
  function shape(required, nullable) {
    const keys = words(required), allowed = new Set(keys.concat(words(nullable)));
    return v => object(v) && keys.every(k => has(v, k)) && Object.keys(v).every(k => allowed.has(k));
  }
  const isBook = shape('Items Trash Templates Categories SmartLists Habits TimerMode UsePomodoro Rhythm');
  const isCategory = shape('Id Name Color Goal');
  const isSmart = shape('Name Query State Plan Due AnyTag Tags', 'Category From Until');
  const isHabit = shape('Id Title Since Weekdays WeeklyGoal Days');
  const isEntry = shape(
    'Id Title Cat Day Note Start Estimate Status Priority Remind Notified Customized Inbox Tags Steps SnoozeUtc LastReminderUtc TimerMode ExtraSeconds Order History Running Seconds',
    'Original Series StartedAt DoneAt FocusDay DueDay ParentId DeletedAt DeleteGroup Pomodoro'
  );
  const isStep = shape('Title Done'), isRhythm = shape('Focus Short Long Rounds');
  const isPomodoro = shape('Rhythm Skips'), isSkip = shape('Wall Offset');
  const check = (ok, label) => { if (!ok) throw new Error('无法同步，' + label + '无效。'); };
  const unique = (set, key) => !set.has(key) && !!set.add(key);
  function day(v, min = 1800, max = 2300) {
    if (!text(v, 10) || !/^\d{4}-\d\d-\d\d$/.test(v)) return false;
    const [y, m, d] = v.split('-').map(Number);
    return isInt(y, min, max) && isInt(m, 1, 12) && isInt(d, 1, new Date(Date.UTC(y, m, 0)).getUTCDate());
  }
  const calendarDay = v => day(v, 1902, 2099);
  const timestamp = v => text(v, 19) && day(v.slice(0, 10)) && /^T([01]\d|2[0-3]):[0-5]\d:[0-5]\d$/.test(v.slice(10));
  function ticks(v, running) {
    if (!text(v, 19) || !/^(0|[1-9]\d*)$/.test(v)) return false;
    // Decimal strings preserve 100 ns ticks in engines without BigInt.
    const n = v.padStart(19, '0');
    return running && v !== '0'
      ? n >= '0599266080000000000' && n <= '3155377247999999999'
      : n <= '3155378975999999999';
  }
  function tags(v) {
    const seen = new Set();
    return Array.isArray(v) && v.length <= 20 && v.every(t =>
      named(t, 24) && !/[\s#＃,，;；\x00-\x1f\x7f-\x9f]/.test(t) && unique(seen, t.toUpperCase()));
  }
  function rhythm(r) {
    return isRhythm(r) && isInt(r.Focus, 1, 180) && isInt(r.Short, 1, 60) &&
      isInt(r.Long, r.Short, 120) && isInt(r.Rounds, 1, 12);
  }
  function pomodoro(run) {
    if (!isPomodoro(run) || !rhythm(run.Rhythm) || !Array.isArray(run.Skips)) return false;
    const { Focus, Short, Long, Rounds } = run.Rhythm;
    const period = (Focus + Short) * 60, cycle = period * Rounds + (Long - Short) * 60;
    let wall = 0, offset = 0;
    for (const s of run.Skips) {
      if (!isSkip(s) || !isInt(s.Wall, wall + 1, 315537897599)) return false;
      const within = (s.Wall + offset) % cycle;
      const round = Math.min(Rounds - 1, Math.floor(within / period));
      const pos = within - round * period;
      if (pos < Focus * 60) return false;
      offset += (Focus + (round === Rounds - 1 ? Long : Short)) * 60 - pos;
      if (s.Offset !== offset) return false;
      wall = s.Wall;
    }
    return true;
  }

  function validate(b) {
    check(isBook(b) && [...groups, 'Categories', 'Habits', 'SmartLists'].every(k => Array.isArray(b[k])), '数据结构');
    check(isInt(b.TimerMode, 0, 2) && typeof b.UsePomodoro === 'boolean' && rhythm(b.Rhythm), '计时设置');
    const cats = new Set(), names = new Set(), lists = new Set(), habits = new Set();
    check(b.Categories.length, '分类数量');
    for (const c of b.Categories) {
      check(isCategory(c) && validId(c.Id) && !['todo', 'calendar', 'mini-focus'].includes(c.Id) &&
        unique(cats, c.Id) && named(c.Name, 10) && unique(names, c.Name) && isInt(c.Goal, 0, 10080) &&
        text(c.Color, 7) && /^#[\da-fA-F]{6}$/.test(c.Color), '分类');
    }
    for (const s of b.SmartLists) {
      check(isSmart(s) && named(s.Name, 40) && !/[\x00-\x1f\x7f-\x9f]/.test(s.Name) &&
        s.Name === s.Name.trim() && unique(lists, s.Name.toUpperCase()) &&
        text(s.Query, 300) && (s.Category == null || cats.has(s.Category)) && tags(s.Tags) &&
        typeof s.AnyTag === 'boolean' && isInt(s.State, 0, 5) && isInt(s.Plan, 0, 9) && isInt(s.Due, 0, 5) &&
        (s.Plan === 7 ? calendarDay(s.From) && calendarDay(s.Until) && s.From <= s.Until
          : s.From == null && s.Until == null), '智能清单');
    }
    for (const h of b.Habits) {
      check(isHabit(h) && validId(h.Id) && unique(habits, h.Id) && named(h.Title, 50) && calendarDay(h.Since) &&
        isInt(h.Weekdays, 1, 127) && isInt(h.WeeklyGoal, 0, 7) && Array.isArray(h.Days) &&
        h.Days.every(d => calendarDay(d) && d >= h.Since) && new Set(h.Days).size === h.Days.length, '习惯或打卡记录');
    }
    const ids = new Set(), parents = new Set(), refs = [], focused = new Map();
    let active = 0;
    for (const g of groups) for (const e of b[g]) {
      check(isEntry(e) && validId(e.Id) && unique(ids, e.Id) && cats.has(e.Cat) &&
        named(e.Title, 120) && text(e.Note, 3000) && day(e.Day) &&
        ['Original', 'DueDay', 'FocusDay'].every(k => e[k] == null || day(e[k])) &&
        ['Series', 'DeleteGroup', 'ParentId'].every(k => e[k] == null || validId(e[k])) &&
        ['DoneAt', 'StartedAt'].every(k => e[k] == null || timestamp(e[k])) &&
        (g === 'Trash' ? timestamp(e.DeletedAt) : e.DeletedAt == null), '任务或回收站记录');
      check(isInt(e.Start, -1, 1439) && isInt(e.Estimate, 0, 1440) && isInt(e.Status, 0, 3) &&
        isInt(e.Priority, 0, 1) && isInt(e.Order, 0, 2147483647) &&
        [-1, 0, 5, 10, 15, 30, 60].includes(e.Remind) && ticks(e.SnoozeUtc) && ticks(e.LastReminderUtc) &&
        ['Inbox', 'Notified', 'Customized'].every(k => typeof e[k] === 'boolean') &&
        (!e.Inbox || (e.Start === -1 && e.Remind === -1 && e.Series == null)), '任务计划或提醒');
      check(tags(e.Tags) && Array.isArray(e.History) && e.History.every(k => text(k)) &&
        Array.isArray(e.Steps) && e.Steps.length <= 200 &&
        e.Steps.every(s => isStep(s) && named(s.Title, 120) && typeof s.Done === 'boolean'), '标签、历史或检查步骤');
      check(ticks(e.Running, true) && (e.Running === '0' || e.Status === 1) &&
        isInt(e.TimerMode, 0, 2) && isInt(e.ExtraSeconds, 0, 3153600000) &&
        (e.Pomodoro == null || (e.Running !== '0' && pomodoro(e.Pomodoro))) &&
        object(e.Seconds) && Object.keys(e.Seconds).every(d => day(d) && isInt(e.Seconds[d], 0, 922337203685)), '计时记录');
      if (e.Status === 1) check(g === 'Items' && ++active <= 1, '进行中任务数量');
      if (g === 'Items' && e.FocusDay && e.Status !== 3) {
        const n = (focused.get(e.FocusDay) || 0) + 1;
        check(n <= 3, '每日重点数量');
        focused.set(e.FocusDay, n);
      }
      if (g === 'Templates') check(e.ParentId == null, '模板的父任务');
      else if (e.ParentId) refs.push(e.ParentId);
      else parents.add(e.Id);
    }
    check(refs.every(k => parents.has(k)), '父子任务关联');
    return true;
  }

  function same(a, b) {
    if (a === b) return true;
    if (!a || !b || typeof a !== 'object' || typeof b !== 'object' || Array.isArray(a) !== Array.isArray(b)) return false;
    const keys = Object.keys(a);
    return keys.length === Object.keys(b).length && keys.every(k => has(b, k) && same(a[k], b[k]));
  }
  function byId(rows) {
    return new Map(rows.map(r => [r.Id, r]));
  }
  function entries(b) {
    const result = new Map();
    if (b) for (const group of groups) for (const item of b[group]) result.set(item.Id, { group, item });
    return result;
  }
  const defaults = {
    TimerMode: 0, UsePomodoro: false, Rhythm: { Focus: 25, Short: 5, Long: 15, Rounds: 4 }
  };
  const standard = new Map([
    ['工作', ['#398FE6', 1080]], ['学习', ['#35B98B', 480]], ['生活', ['#F5994D', 240]]
  ]);
  function isDefault(c) {
    return same(standard.get(c.Name), [c.Color.toUpperCase(), c.Goal]);
  }
  // Each installation generates new category IDs. Reconcile only genuinely new
  // categories, never an existing category that happened to have been renamed.
  function alignCategories(base, local, remote) {
    const known = byId(base ? base.Categories : []);
    const here = byId(local.Categories), there = byId(remote.Categories);
    const names = new Map(remote.Categories.map(c => [c.Name, c]));
    const links = new Map(), refs = new Set();
    for (const g of groups) for (const t of local[g]) refs.add(t.Cat);
    for (const s of local.SmartLists) if (s.Category) refs.add(s.Category);
    local.Categories = local.Categories.filter(c => {
      if (known.has(c.Id) || there.has(c.Id)) return true;
      const peer = names.get(c.Name);
      if (!peer) return !!base || !isDefault(c) || refs.has(c.Id);
      if (known.has(peer.Id) || here.has(peer.Id)) return true;
      links.set(c.Id, peer.Id);
      c.Id = peer.Id;
      if (!base && isDefault(c)) Object.assign(c, peer);
      return true;
    });
    for (const g of groups) for (const t of local[g]) if (links.has(t.Cat)) t.Cat = links.get(t.Cat);
    for (const s of local.SmartLists) if (links.has(s.Category)) s.Category = links.get(s.Category);
  }

  // Only genuine concurrent changes reach the conflict UI. Both a deletion and
  // moving a task to the trash count as changes to the original identity.
  const CONFLICT = Symbol('conflict');
  function decide(base, local, remote) {
    if (same(local, remote) || same(base, local)) return remote;
    if (same(base, remote)) return local;
    return CONFLICT;
  }
  function history(base, local, remote) {
    if (!base.every((value, i) => local[i] === value && remote[i] === value)) return CONFLICT;
    // If the response was lost, the account may already contain our appended
    // log records. Count occurrences so repeated actions on one device survive.
    const counts = new Map(), result = remote.slice();
    for (const event of remote.slice(base.length)) counts.set(event, (counts.get(event) || 0) + 1);
    for (const event of local.slice(base.length)) {
      const n = counts.get(event) || 0;
      if (n) counts.set(event, n - 1);
      else result.push(event);
    }
    return result;
  }
  function checkIns(base, local, remote) {
    const before = new Set(base), left = new Set(local), right = new Set(remote);
    return [...new Set(remote.concat(local))].filter(d => !before.has(d) || (left.has(d) && right.has(d))).sort();
  }
  function steps(base, local, remote) {
    if (base.length !== local.length || base.length !== remote.length ||
        base.some((s, i) => s.Title !== local[i].Title || s.Title !== remote[i].Title)) return CONFLICT;
    return base.map((s, i) => local[i].Done !== s.Done ? local[i] : remote[i]);
  }
  // Timer state and reminder state must each come from one coherent snapshot.
  const timerFields = words('Status Running StartedAt DoneAt Seconds Pomodoro ExtraSeconds TimerMode Estimate');
  const schedule = words('Inbox Day Original Series Start Remind Order');
  const reminderFields = schedule.concat(['Notified', 'SnoozeUtc', 'LastReminderUtc']);
  const bundles = {
    entry: [timerFields, reminderFields],
    list: [words('Plan From Until')],
    habit: [words('Weekdays WeeklyGoal')]
  };
  function independent(kind, base, local, remote) {
    if (!base || !local || !remote) return CONFLICT;
    if (kind === 'entry') {
      if (base.group !== local.group || base.group !== remote.group) return CONFLICT;
      const item = fields(kind, base.item, local.item, remote.item);
      if (item === CONFLICT || (item.Status === 3 && item.FocusDay) ||
          (item.Status >= 2 && item.SnoozeUtc !== '0')) return CONFLICT;
      return { group: base.group, item };
    }
    const result = fields(kind, base, local, remote);
    if (kind === 'habit' && result !== CONFLICT && result.Days.some(d => d < result.Since)) return CONFLICT;
    return result;
  }
  function fields(kind, base, local, remote) {
    const result = {}, keys = new Set([...Object.keys(local), ...Object.keys(remote), ...Object.keys(base)]);
    for (const group of bundles[kind] || []) {
      const project = r => group.map(k => r[k] == null ? null : r[k]);
      let chosen = decide(project(base), project(local), project(remote));
      // Both devices can independently deliver the very same alarm. The exact
      // receipt ticks need not match. Conflicting manual snoozes still need a choice.
      if (chosen === CONFLICT && group === reminderFields && local.Notified && remote.Notified &&
          local.LastReminderUtc !== base.LastReminderUtc && remote.LastReminderUtc !== base.LastReminderUtc &&
          schedule.every(k => local[k] === remote[k])) {
        if (local.SnoozeUtc === remote.SnoozeUtc) chosen = project(remote);
        else if (base.SnoozeUtc === '0' && (local.SnoozeUtc === '0' || remote.SnoozeUtc === '0')) {
          chosen = project(local.SnoozeUtc === '0' ? remote : local);
        }
      }
      if (chosen === CONFLICT) return CONFLICT;
      group.forEach((k, i) => { result[k] = chosen[i]; keys.delete(k); });
    }
    for (const k of keys) {
      const a = base[k] == null ? null : base[k], l = local[k] == null ? null : local[k], r = remote[k] == null ? null : remote[k];
      let value = decide(a, l, r);
      if (value === CONFLICT) {
        if (k === 'Days') value = checkIns(a, l, r);
        if (k === 'History') value = history(a, l, r);
        if (k === 'Steps') value = steps(a, l, r);
      }
      if (value === CONFLICT) return CONFLICT;
      result[k] = value;
    }
    return result;
  }

  const short = s => s.length <= 70 ? s : s.slice(0, 69).replace(/[\uD800-\uDBFF]$/, '') + '…';
  const titleOf = row => row.item ? row.item.Title : row.Name || row.Title;
  const settingNames = { TimerMode: '到点处理', UsePomodoro: '默认计时方式', Rhythm: '番茄钟节奏' };
  function setting(key, v) {
    if (key === 'TimerMode') return ['自动完成', '继续计时', '到点询问'][v];
    if (key === 'UsePomodoro') return v ? '番茄钟' : '连续计时';
    return '专注 ' + v.Focus + '，短休 ' + v.Short + '，长休 ' + v.Long + '，每 ' + v.Rounds + ' 轮';
  }
  function describe(row, peer) {
    if (!row) return '已删除';
    if (!row.item) {
      if (row.Color) return short(row.Name + ' · ' + row.Color + ' · 每周 ' + row.Goal + ' 分钟');
      if (row.Days) {
        const weekdays = [...'一二三四五六日'].filter((_, i) => row.Weekdays & (1 << i)).join('');
        const rule = row.WeeklyGoal ? '每周 ' + row.WeeklyGoal + ' 天' : '周' + weekdays;
        return short(row.Title + ' · ' + rule + ' · ' + row.Days.length + ' 次打卡 · ' + row.Since + ' 起');
      }
      const plan = ['全部日期', '今天', '明天', '未来 7 天', '本周', '下周', '本月', row.From + ' 至 ' + row.Until, '收件箱', '已排期'];
      const status = ['全部状态', '未开始', '进行中', '已完成', '已取消', '计划已过期'];
      return short([plan[row.Plan], status[row.State], row.Query, ...row.Tags].filter(Boolean).join(' · '));
    }
    const e = row.item, other = peer && peer.item;
    const location = row.group === 'Trash' ? '回收站' : row.group === 'Templates' ? '模板' : e.Inbox ? '收件箱' : e.Day;
    const parts = [];
    if (!other || other.Title !== e.Title) parts.push(e.Title);
    if (other && other.Note !== e.Note) parts.push('备注 ' + (e.Note || '空'));
    if (other && other.Start !== e.Start) parts.push(e.Start < 0 ? '全天' : Math.floor(e.Start / 60) + ':' + String(e.Start % 60).padStart(2, '0'));
    if (other && other.DueDay !== e.DueDay) parts.push(e.DueDay ? e.DueDay + ' 截止' : '无截止日期');
    if (other && !same(other.Tags, e.Tags)) parts.push(e.Tags.join('、') || '无标签');
    if (other && !same(other.Steps, e.Steps)) {
      const i = e.Steps.findIndex((s, j) => !same(s, other.Steps[j]));
      parts.push(i < 0 ? '移除步骤' : (e.Steps[i].Done ? '☑ ' : '☐ ') + e.Steps[i].Title);
    }
    parts.push(location, ['未开始', '进行中', '已完成', '已取消'][e.Status], e.Estimate + ' 分钟');
    return short(parts.join(' · '));
  }
  const types = { entry: '任务', list: '智能清单', habit: '习惯', category: '分类' };
  function combine(kind, before, here, there, choose) {
    const result = new Map();
    for (const key of new Set([...there.keys(), ...here.keys()])) {
      const a = before.get(key), l = here.get(key), r = there.get(key);
      let value = decide(a, l, r);
      if (value === CONFLICT) value = independent(kind, a, l, r);
      if (value === CONFLICT) {
        const side = choose(kind + ':' + key, types[kind] + ' · ' + short(titleOf(a || l || r)),
          '两边修改了同一条记录。请选择要保留的完整版本。', describe(l, r), describe(r, l));
        value = side === 'local' ? l : r;
      }
      if (value !== undefined) result.set(key, value);
    }
    return result;
  }

  function resolveParents(rows, devices, choose) {
    // Reapply the selected links only in connected components that cannot be
    // represented as one parent level. A soft-deleted parent is still valid.
    const affected = new Set();
    for (const { item } of rows.values()) {
      if (!item.ParentId) continue;
      const parent = rows.get(item.ParentId);
      if (!parent || parent.group === 'Templates' || parent.item.ParentId) affected.add(item.Id);
    }
    if (!affected.size) return;
    const side = choose('constraint:parent', '父子任务关联冲突',
      '一边删除了父任务或改变了层级。按所选版本恢复受影响的关联及缺失的父任务，其余相关子项会成为独立任务。',
      '使用本机的关联', '使用账号的关联');
    if (!side) return;
    const source = devices[side], links = new Map();
    function link(a, b) {
      if (!links.has(a)) links.set(a, []);
      links.get(a).push(b);
    }
    for (const map of [rows, source]) for (const { item } of map.values()) if (item.ParentId) {
      link(item.Id, item.ParentId);
      link(item.ParentId, item.Id);
    }
    for (const id of affected) for (const k of links.get(id) || []) affected.add(k);
    for (const id of affected) {
      const current = rows.get(id), preferred = source.get(id);
      if (!current || current.group === 'Templates') continue;
      const parent = preferred && preferred.item.ParentId;
      current.item.ParentId = parent || null;
      if (parent && (!rows.has(parent) || rows.get(parent).group === 'Templates')) {
        rows.set(parent, copy(source.get(parent)));
      }
    }
  }

  function resolveCategories(book, books, choose) {
    const existing = byId(book.Categories), missing = new Set();
    for (const g of groups) for (const t of book[g]) if (!existing.has(t.Cat)) missing.add(t.Cat);
    for (const s of book.SmartLists) if (s.Category && !existing.has(s.Category)) missing.add(s.Category);
    if (missing.size || !existing.size) {
      const side = choose('constraint:category', '仍在使用的分类被删除',
        '以所选版本恢复相关分类。如果该版本也已删除分类，保留任务并移至首个分类，清空失效的清单分类条件。',
        '按本机分类处理', '按账号分类处理');
      if (!side) return;
      for (const c of books[side].Categories) if (!existing.size || missing.has(c.Id)) {
        const row = copy(c);
        book.Categories.push(row);
        existing.set(c.Id, row);
      }
      for (const g of groups) for (const t of book[g]) if (!existing.has(t.Cat)) t.Cat = book.Categories[0].Id;
      for (const s of book.SmartLists) if (!existing.has(s.Category)) s.Category = null;
    }
    const names = new Set(book.Categories.map(c => c.Name));
    if (names.size === existing.size) return;
    const side = choose('constraint:category-name', '分类重名',
      '保留所选版本的名称，给同名分类添加序号。任务与原分类的关联保持不变。', '保留本机名称', '保留账号名称');
    if (!side) return;
    const owners = new Map(books[side].Categories.map(c => [c.Name, c.Id]));
    const used = new Set();
    let n = 2;
    for (const c of book.Categories) {
      const owner = existing.get(owners.get(c.Name));
      if ((owner && owner.Name === c.Name && owner !== c) || used.has(c.Name)) {
        let candidate;
        do {
          const suffix = '-' + n++;
          candidate = c.Name.slice(0, 10 - suffix.length).replace(/[\uD800-\uDBFF]$/, '') + suffix;
        } while (names.has(candidate));
        c.Name = candidate;
        names.add(candidate);
      }
      used.add(c.Name);
    }
  }

  function resolveActive(items, devices, choose) {
    const active = items.filter(e => e.Status === 1);
    if (active.length <= 1) return;
    const pick = side => active.find(e => devices[side].has(e.Id) && devices[side].get(e.Id).item.Status === 1);
    const side = choose('constraint:active', '同时有两项进行中',
      '只能保留一项。另一项本轮尚未结算的计时将丢弃，任务仍保留。若要记录两段用时，请先在任一设备完成任务再同步。',
      short(pick('local').Title), short(pick('remote').Title));
    if (!side) return;
    for (const e of active) if (e !== pick(side)) {
      const prior = devices[side].get(e.Id);
      if (prior) {
        const source = copy(prior.item);
        for (const k of timerFields) e[k] = source[k] == null ? null : source[k];
      } else {
        Object.assign(e, { Status: 0, Running: '0', TimerMode: 0, ExtraSeconds: 0, Pomodoro: null, StartedAt: null, DoneAt: null });
      }
      e.History.push('同步时选择了另一项进行中任务，未结算本轮计时');
    }
  }

  function resolveFocus(items, devices, choose) {
    const dates = new Map();
    for (const e of items) if (e.FocusDay && e.Status !== 3) {
      if (!dates.has(e.FocusDay)) dates.set(e.FocusDay, []);
      dates.get(e.FocusDay).push(e);
    }
    for (const [date, list] of dates) {
      if (list.length <= 3) continue;
      const keep = side => list.filter(e => {
        const row = devices[side].get(e.Id);
        return row && row.group === 'Items' && row.item.FocusDay === date && row.item.Status !== 3;
      });
      const label = side => short(keep(side).map(t => t.Title).join('、') || '不设重点');
      const side = choose('constraint:focus:' + date, date + ' 重点超出 3 项',
        '按所选版本保留当天重点，未入选的任务仍然保留。', label('local'), label('remote'));
      if (!side) continue;
      const retained = new Set(keep(side));
      for (const e of list) if (!retained.has(e)) e.FocusDay = null;
    }
  }

  function merge(base, local, remote, choices = {}) {
    if (base !== null) validate(base);
    validate(local);
    validate(remote);
    const done = book => ({ book: copy(book), conflicts: [] });
    if (same(local, remote) || same(base, local)) return done(remote);
    if (same(base, remote)) return done(local);
    const conflicts = [];
    const choose = (key, title, detail, local, remote) => {
      const choice = typeof choices === 'string' ? choices : choices && has(choices, key) && choices[key];
      if (choice === 'local' || choice === 'remote') return choice;
      conflicts.push({ key, title, detail, local, remote });
      return null;
    };
    const pending = () => ({ book: null, conflicts });
    local = copy(local);
    alignCategories(base, local, remote);
    const merged = {};
    for (const key of Object.keys(defaults)) {
      let value = decide((base || defaults)[key], local[key], remote[key]);
      if (value === CONFLICT) {
        const side = choose('setting:' + key, settingNames[key], '两边使用了不同的设置。',
          setting(key, local[key]), setting(key, remote[key]));
        value = side === 'local' ? local[key] : remote[key];
      }
      merged[key] = value;
    }
    for (const [kind, property] of [['category', 'Categories'], ['habit', 'Habits'], ['list', 'SmartLists']]) {
      const map = b => !b ? new Map() : kind === 'list'
        ? new Map(b[property].map(s => [s.Name.toUpperCase(), s])) : byId(b[property]);
      merged[property] = [...combine(kind, map(base), map(local), map(remote), choose).values()];
    }
    const devices = { local: entries(local), remote: entries(remote) };
    const rows = combine('entry', entries(base), devices.local, devices.remote, choose);
    if (conflicts.length) return pending();
    const result = copy(merged);
    // Cross-record repairs apply only to private copies of the chosen records.
    const tasks = new Map();
    for (const [id, row] of rows) tasks.set(id, copy(row));
    resolveParents(tasks, devices, choose);
    if (conflicts.length) return pending();
    // Keep existing order in each destination, then append new or moved rows
    // in device order. An item's old index must not reorder the recycle bin.
    for (const g of groups) {
      const ids = new Set(remote[g].concat(local[g]).map(e => e.Id));
      result[g] = [];
      for (const id of ids) {
        const row = tasks.get(id);
        if (row && row.group === g) result[g].push(row.item);
      }
    }
    resolveCategories(result, { local, remote }, choose);
    resolveActive(result.Items, devices, choose);
    resolveFocus(result.Items, devices, choose);
    if (conflicts.length) return pending();
    validate(result);
    return { book: result, conflicts };
  }

  const api = Object.freeze({ merge, validate });
  root.SGMerge = api;
  if (typeof module !== 'undefined' && module.exports) module.exports = api;
})(globalThis);
