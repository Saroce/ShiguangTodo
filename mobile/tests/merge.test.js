'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const { merge, validate } = require('../web/merge');
require('../web/logic');
const L = globalThis.SGLogic;
const clone = x => JSON.parse(JSON.stringify(x));
const day = '2026-07-14', next = '2026-07-15', now = new Date(day + 'T11:59:30');

function add(b, title = '练声', patch = {}) {
  const item = L.entry(b, { Title: title, Day: day, ...patch });
  b.Items.push(item);
  return item;
}
function sample() {
  const b = L.newBook();
  const e = add(b, '练声', { Tags: ['发声'], Steps: [{ Title: '哼鸣', Done: false }, { Title: '滑音', Done: false }] });
  e.History.push('创建');
  add(b, '练习曲', { ParentId: e.Id, Inbox: true });
  b.Templates.push(L.planFor(e, day));
  L.trash(b, add(b, '回收条目'), now);
  b.Habits.push({ Id: 'walk', Title: '散步', Since: day, Weekdays: 127, WeeklyGoal: 0, Days: [day] });
  b.SmartLists.push({ Name: '今日', Query: '', State: 0, Plan: 1, Due: 0, Tags: [], AnyTag: false,
    Category: e.Cat, From: null, Until: null });
  return b;
}
function split(b = sample()) { return [b, clone(b), clone(b)]; }
function ok(...args) {
  const result = merge(...args);
  assert.deepEqual(result.conflicts, []);
  assert.equal(validate(result.book), true);
  return result.book;
}
function conflict(key, ...args) {
  const result = merge(...args);
  assert.equal(result.book, null);
  const item = result.conflicts.find(c => c.key === key);
  assert.ok(item, JSON.stringify(result));
  for (const label of ['key', 'title', 'detail', 'local', 'remote']) assert.equal(typeof item[label], 'string');
}

test('first sync unifies generated category IDs and references without mutating inputs', () => {
  const here = sample(), there = L.newBook();
  add(there, '课前准备');
  there.TimerMode = 2;
  there.Categories[0].Goal = 180;
  const before = clone([here, there]), result = ok(null, here, there);
  assert.deepEqual(result.Categories, there.Categories);
  assert.equal(result.Items.length, 3);
  assert.equal(result.TimerMode, 2);
  for (const g of ['Items', 'Trash', 'Templates']) {
    assert.ok(result[g].every(e => e.Cat === there.Categories[0].Id));
  }
  assert.equal(result.SmartLists[0].Category, there.Categories[0].Id);
  result.Items[0].Title = '已改';
  assert.deepEqual([here, there], before);
});

test('empty fresh phone does not recreate removed default categories or reset desktop preferences', () => {
  const there = L.newBook();
  there.Categories = [{ Id: 'custom', Name: '自定义', Color: '#abc456', Goal: 0 }];
  there.Rhythm.Focus = 45;
  there.UsePomodoro = true;
  assert.deepEqual(ok(null, L.newBook(), there), there);
  const phone = L.newBook();
  const task = add(phone);
  const result = ok(null, phone, there);
  assert.equal(result.Categories.length, 2);
  assert.equal(result.Items[0].Cat, task.Cat);
});

test('one-sided changes, reordered keys and ticks preserve exact values and independent snapshots', () => {
  const [b, l, r] = split();
  L.start(l, l.Items[0], true, now);
  const tick = l.Items[0].Running = '638562341234567891';
  r.Items[0] = Object.fromEntries(Object.entries(r.Items[0]).reverse());
  const copy = ok(b, l, r);
  assert.deepEqual(copy, l);
  assert.equal(copy.Items[0].Running, tick);
  copy.Items[0].Steps[0].Title = '新';
  assert.equal(l.Items[0].Steps[0].Title, '哼鸣');
  assert.deepEqual(ok(b, r, l), l);
});

test('distinct records and safe independent edits to one task both survive', () => {
  const [b, l, r] = split();
  l.Items[0].Title = '本机标题';
  l.Items[0].History.push('本机操作');
  l.Items[0].Steps[0].Done = true;
  r.Items[0].Note = '账号备注';
  r.Items[0].History.push('账号操作');
  r.Items[0].Steps[1].Done = true;
  l.Templates[0].Note = '模板备注';
  r.Categories[2].Name = '个人';
  l.SmartLists[0].Query = '练';
  r.SmartLists[0].State = 1;
  l.UsePomodoro = true;
  r.TimerMode = 2;
  const m = ok(b, l, r);
  assert.equal(m.Items[0].Title, '本机标题');
  assert.equal(m.Items[0].Note, '账号备注');
  assert.deepEqual(m.Items[0].History, ['创建', '账号操作', '本机操作']);
  assert.ok(m.Items[0].Steps.every(s => s.Done));
  assert.equal(m.Templates[0].Note, '模板备注');
  assert.equal(m.Categories[2].Name, '个人');
  assert.equal(m.SmartLists[0].Query, '练');
  assert.equal(m.SmartLists[0].State, 1);
  assert.equal(m.UsePomodoro, true);
  assert.equal(m.TimerMode, 2);
});

test('a lost response retried after more account edits does not duplicate history or tasks', () => {
  const [b, l, r] = split();
  l.Items[0].Title = '新标题';
  l.Items[0].History.push('操作', '操作');
  add(l, '新增');
  r.Items[0].Note = '账号备注';
  r.Items[0].History.push('编辑备注');
  const first = ok(b, l, r);
  assert.deepEqual(first.Items[0].History, ['创建', '编辑备注', '操作', '操作']);
  first.Items[0].Priority = 1;
  first.Items[0].History.push('置顶');
  assert.deepEqual(ok(b, l, first), first);
});

test('task moves, restoration and permanent deletion use one identity', () => {
  const [b, l, r] = split();
  L.trash(l, l.Items[0], now);
  L.restore(r, r.Trash[0], now);
  const m = ok(b, l, r);
  assert.equal(m.Trash.length, 1);
  assert.equal(m.Trash[0].Id, b.Items[0].Id);
  assert.equal(m.Items.length, 2);
  assert.ok(m.Items.find(e => e.ParentId === m.Trash[0].Id));
  const fresh = clone(m);
  L.purge(fresh, fresh.Trash[0], now);
  assert.deepEqual(ok(m, fresh, m), fresh);
  assert.equal(fresh.Items.find(e => e.Id === b.Items[1].Id).ParentId, null);
});

test('moving or permanently deleting an independently edited task requires an explicit choice', () => {
  const [b, l, r] = split();
  L.trash(l, l.Items[0], now);
  r.Items[0].Title = '保留修改';
  const key = 'entry:' + b.Items[0].Id;
  conflict(key, b, l, r);
  assert.deepEqual(ok(b, l, r, { [key]: 'remote' }), r);
  assert.deepEqual(ok(b, l, r, 'local'), l);
  L.purge(l, l.Trash[1], now);
  conflict(key, b, l, r);
  assert.equal(ok(b, l, r, 'local').Items.length, 1);
});

test('same field and timer settings need choices, inherited properties cannot make them', () => {
  const [b, l, r] = split();
  l.Items[0].Title = '版本一';
  r.Items[0].Title = '版本二';
  l.Rhythm.Short = 7;
  r.Rhythm.Long = 8;
  const key = 'entry:' + b.Items[0].Id;
  const choices = Object.create({ [key]: 'local' });
  choices['setting:Rhythm'] = 'remote';
  conflict(key, b, l, r, choices);
  choices[key] = 'local';
  const result = ok(b, l, r, choices);
  assert.equal(result.Items[0].Title, '版本一');
  assert.deepEqual(result.Rhythm, r.Rhythm);
  conflict('setting:Rhythm', b, l, r, { [key]: 'remote' });
});

test('distinct days, changed rules, removed marks and incompatible start dates', () => {
  const [b, l, r] = split();
  l.Habits[0].Days = [next];
  r.Habits[0].Days.push('2026-07-16');
  r.Habits[0].WeeklyGoal = 4;
  const result = ok(b, l, r);
  assert.deepEqual(result.Habits[0].Days, [next, '2026-07-16']);
  assert.equal(result.Habits[0].WeeklyGoal, 4);
  r.Habits[0].Since = '2026-07-16';
  r.Habits[0].Days = ['2026-07-16'];
  conflict('habit:walk', b, l, r);
});

test('same reminder delivered on two devices merges but different snooze choices do not', () => {
  const source = sample();
  source.Items[0].Start = 720;
  source.Items[0].Remind = 5;
  const [b, l, r] = split(source);
  L.notified(l.Items[0], now);
  L.notified(r.Items[0], +now + 850);
  assert.deepEqual(ok(b, l, r), r);
  L.snooze(l.Items[0], 15, now);
  assert.deepEqual(ok(b, l, r), l);
  L.snooze(r.Items[0], 5, now);
  conflict('entry:' + b.Items[0].Id, b, l, r);
});

test('running different tasks can never silently discard an active session', () => {
  const [b, l, r] = split();
  L.start(l, l.Items[0], true, now);
  L.start(r, r.Items[1], false, now);
  conflict('constraint:active', b, l, r);
  for (const side of ['local', 'remote']) {
    const m = ok(b, l, r, side);
    assert.equal(L.active(m).Id, L.active(side === 'local' ? l : r).Id);
    assert.equal(m.Items.filter(e => e.Status === 1).length, 1);
    assert.equal(m.Items.find(e => !e.Status).Running, '0');
  }
  const one = L.newBook(), two = L.newBook();
  L.start(one, add(one), true, now);
  L.start(two, add(two, '运动'), false, now);
  conflict('constraint:active', null, one, two);
  assert.equal(ok(null, one, two, 'remote').Items.length, 2);
});

test('preserve selected focus set even after picking a separate record conflict', () => {
  const [b, l, r] = split();
  for (const side of [l, r]) {
    for (const e of side.Items) L.focus(side, e, day);
    L.focus(side, add(side, side === l ? '本机项' : '账号项'), day);
  }
  l.Items[0].Title = '本机';
  r.Items[0].Title = '账号';
  const entry = 'entry:' + b.Items[0].Id, focus = 'constraint:focus:' + day;
  conflict(entry, b, l, r);
  conflict(focus, b, l, r, { [entry]: 'remote' });
  const m = ok(b, l, r, { [entry]: 'remote', [focus]: 'local' });
  assert.equal(m.Items.length, 4);
  assert.deepEqual(m.Items.filter(t => t.FocusDay).map(e => e.Title).sort(), ['账号', '练习曲', '本机项'].sort());
});

test('categorization after an independent category deletion and rename collision', () => {
  const [b, l, r] = split();
  l.Categories.pop();
  add(r, '新增', { Cat: b.Categories[2].Id });
  conflict('constraint:category', b, l, r);
  const left = ok(b, l, r, 'local');
  assert.equal(left.Items[2].Cat, b.Categories[0].Id);
  assert.deepEqual(ok(b, l, r, 'remote'), r);
  const [base, a, c] = split();
  a.Categories[0].Name = c.Categories[1].Name = '同一个';
  conflict('constraint:category-name', base, a, c);
  const result = ok(base, a, c, 'remote');
  assert.equal(result.Categories[1].Name, '同一个');
  assert.equal(result.Categories[0].Name, '同一个-2');
});

test('one-level parent links after independent additions, deletion and cycle creation', () => {
  const source = L.newBook();
  add(source, '父任务');
  add(source, '另一个');
  const [b, l, r] = split(source);
  L.link(l, l.Items[1], l.Items[0]);
  L.link(r, r.Items[0], r.Items[1]);
  conflict('constraint:parent', b, l, r);
  assert.equal(ok(b, l, r, 'local').Items[0].ParentId, null);
  assert.equal(ok(b, l, r, 'remote').Items[1].ParentId, null);
  const deleted = clone(b);
  deleted.Items.shift();
  conflict('constraint:parent', b, l, deleted);
  const m = ok(b, l, deleted, 'local');
  assert.equal(m.Items.length, 2);
  assert.equal(m.Items.find(t => t.Id === l.Items[1].Id).ParentId, l.Items[0].Id);
  assert.equal(ok(b, l, deleted, 'remote').Items[0].ParentId, null);
});

test('pomodoro skip offsets, string ticks and calendar boundary validation', () => {
  const b = sample();
  b.Rhythm = { Focus: 1, Short: 1, Long: 3, Rounds: 2 };
  L.start(b, b.Items[0], true, now);
  L.skip(b.Items[0], +now + 65000);
  L.skip(b.Items[0], +now + 125000);
  b.Items[0].SnoozeUtc = '3155378975999999999';
  b.Items[0].Running = '599266080000000000';
  b.Items[0].Seconds['2000-02-29'] = 5;
  assert.equal(validate(b), true);
  for (const change of [
    e => e.Pomodoro.Skips[0].Offset++,
    e => e.Pomodoro.Skips[0].Wall = 0,
    e => e.Running = '599266079999999999',
    e => e.Running = 0,
    e => e.Running = '012',
    e => e.SnoozeUtc = '3155378976000000000',
    e => e.Seconds['1900-02-29'] = 1
  ]) {
    const bad = clone(b);
    change(bad.Items[0]);
    assert.throws(() => validate(bad), /无效/);
  }
});

test('reject incomplete, ambiguous or malformed wire data before any merge', () => {
  const b = sample();
  const changes = [
    x => delete x.Items, x => x.TimerMode = '1', x => x.Windows = {},
    x => delete x.Items[0].Steps, x => x.Items[0].Id = '__proto__',
    x => x.Items[0].Id = 'constructor', x => x.Items[0].Logged = 1,
    x => x.Items[0].Cat = 'absent', x => x.Items[0].ParentId = x.Items[1].Id,
    x => x.Items[0].Note = 'a\0b', x => x.Items[0].Title = 'a'.repeat(121),
    x => x.Items[0].Tags = ['same', 'Same'], x => x.Items[0].Steps[0].Done = 0,
    x => x.Items[0].Seconds = JSON.parse('{"__proto__":{"unsafe":true}}'),
    x => x.Items[0].Steps[0] = JSON.parse('{"Title":"a","Done":false,"__proto__":"bad"}'),
    x => x.Templates[0].Id = x.Items[0].Id, x => x.Templates[0].Status = 1,
    x => x.Trash[0].DeletedAt = null, x => x.Habits[0].Days.push(day),
    x => x.Categories[0].Goal = 10081, x => x.Categories[0].Id = 'mini-focus',
    x => x.SmartLists[0].Plan = 7, x => x.SmartLists.push(clone(x.SmartLists[0])),
    x => x.Items.forEach(e => e.Status = 1)
  ];
  for (const change of changes) {
    const bad = clone(b);
    change(bad);
    assert.throws(() => merge(b, bad, b), /无效/, String(change));
  }
  assert.equal({}.unsafe, undefined);
});
