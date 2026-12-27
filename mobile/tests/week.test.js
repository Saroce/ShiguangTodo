'use strict';
const test = require('node:test');
const assert = require('node:assert/strict');
if (!globalThis.crypto) globalThis.crypto = require('node:crypto').webcrypto;
require('../web/logic.js');
const L = globalThis.SGLogic, book = L.newBook(), handlers = {};
const doc = { querySelector: () => null };
globalThis.document = doc;
globalThis.SGUI = {
  esc:x => String(x).replaceAll('<','&lt;').replaceAll('>','&gt;'),
  book:() => book, on:(key, fn) => {handlers[key] = fn;}, icon:() => '', toast() {}, close() {},
  change(fn) { fn(book); }
};
require('../web/week.js');
const W = globalThis.SGWeek;
const key = '2026-12-21';
const task = patch => L.entry(book, {Title:'校对', Day:key, Start:600, Estimate:60, ...patch});

test('captions match the Windows calendar samples, including leap month and special days', () => {
  const samples = {
    '2026-12-07':'大雪','2026-12-09':'冬月','2026-12-20':'十二','2026-12-22':'冬至',
    '2026-12-25':'圣诞节','2027-01-01':'元旦','2027-01-05':'小寒','2027-01-15':'腊八',
    '2025-07-25':'闰六月','2026-02-16':'除夕','2026-02-17':'春节',
    '2026-06-19':'端午节','2026-09-25':'中秋节','2020-10-01':'中秋节'
  };
  for (const [day, text] of Object.entries(samples)) assert.equal(W.lunar(day), text, day);
  assert.equal(W.lunar('2027-02-29'), '');
  for (let day = '2026-01-01'; day < '2027-01-01'; day = L.add(day,1)) {
    assert.match(W.lunar(day), /^[\u4e00-\u9fff]{1,3}$/);
  }
});

test('weekday columns, untimed entries, red line and escaped labels', () => {
  const html = W.render(L.day(), [
    task({Title:'<测试>', Start:-1, Day:L.day()}), task({Inbox:true, Title:'未排期'}),
    task({Title:'取消计划', Status:3, Day:L.day()})
  ]);
  assert.equal(html.match(/<section /g).length, 7);
  assert.equal(html.match(/class="sg-now"/g).length, 1);
  assert.equal(html.match(/data-act="wk-add"/g).length, 7);
  assert.match(html, /1 · &lt;测试&gt;/);
  assert.doesNotMatch(html, /未排期|取消计划|<测试>/);
});

test('cross-week clipping, zero-minute tasks, exact midnight and historical actual sessions', () => {
  const prior = task({Day:'2026-12-20', Start:1410, Estimate:60});
  const overnight = task({Start:1410, Estimate:90});
  const instant = task({Start:1439, Estimate:0});
  const edge = task({Start:1380, Estimate:60});
  const actual = task({Day:'2026-11-08', Start:-1, Status:2, StartedAt:'2026-12-22T13:15:00', DoneAt:'2026-12-22T14:00:00'});
  const html = W.render(key, [prior, overnight, instant, edge, actual]);
  const count = e => html.split('data-id="' + e.Id + '"').length - 1;
  assert.equal(count(prior), 1);
  assert.equal(count(overnight), 2);
  assert.equal(count(instant), 1);
  assert.equal(count(edge), 1);
  assert.equal(count(actual), 1);
  assert.match(html, /13:15–14:00/);
  assert.match(html, /top:1414px;height:26px/);
});

test('overlapping entries reuse lanes and the next separate block regains full width', () => {
  const items = [task({Estimate:90}), task({Start:615,Estimate:30}),
    task({Start:645,Estimate:30}), task({Start:690,Estimate:45})];
  const html = W.render(key,items);
  assert.equal(html.match(/width:50%;border-color/g).length,3);
  assert.equal(html.match(/width:100%;border-color/g).length,1);
  const many = W.render(key, Array.from({length:5}, () => task({})));
  assert.match(many, /5 项重叠/);
  assert.match(many, /data-act="wk-list"/);
});

test('running Pomodoro uses the actual start and spans a rest across midnight', () => {
  const e = task({Start:-1, Day:'2026-11-01', Estimate:50});
  book.Items = [e];
  L.start(book, e, true, new Date('2026-12-21T23:34:00'));
  const html = W.render(key,[e]);
  assert.match(html, /23:34–次日/);
  assert.match(html, /前日–00:29/);
  assert.equal(html.split('data-id="' + e.Id + '"').length - 1, 2);
  assert.equal(e.Day, '2026-11-01');
  book.Items = [];
});

test('touch coordinates snap to quarters, headers jump to day, and moving preserves the deadline', () => {
  const e = task({DueDay:'2026-12-25'});
  book.Items = [e];
  const destination = '2026-12-23';
  W.render(key, book.Items);
  let capture, picked, opened, details;
  const monthButton = {setAttribute() {}};
  const board = {
    querySelector:selector => selector === 'header' ? {offsetHeight:68} : selector === '.times' ? {offsetWidth:43} : null,
    addEventListener(type, fn) { capture = fn; }, clientHeight:430,
    querySelectorAll:() => []
  };
  doc.querySelector = s => s === '.sg-week' ? board : monthButton;
  globalThis.SGPlanner = {pick:day => {picked = day;}};
  globalThis.SGTasks = {edit:(_, patch) => {opened = patch;}, detail:id => {details = id;}};
  W.afterRender(key);
  handlers['wk-day']({day:destination});
  assert.equal(picked, destination);
  handlers['wk-task']({id:e.Id});
  assert.equal(details,e.Id);
  const tap = y => {
    const el = {dataset:{day:destination},getBoundingClientRect:() => ({top:-100,height:1440})};
    capture({target:{closest:() => el}, detail:1, clientY:y - 100});
    handlers['wk-add'](el.dataset);
  };
  tap(539);
  assert.deepEqual(opened, {Day:destination, Start:540});
  tap(1439);
  assert.equal(opened.Start, 1425);
  handlers['wk-mode']();
  handlers['wk-task']({id:e.Id});
  tap(565);
  assert.equal(e.Day,destination);
  assert.equal(e.Start,570);
  assert.equal(e.Original,key);
  assert.equal(e.DueDay,'2026-12-25');
});
