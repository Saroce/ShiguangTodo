"use strict";
// Run with node --test mobile/tests/logic.test.js, no dependencies or user data.
const test = require("node:test");
const assert = require("node:assert/strict");
if (!globalThis.crypto) globalThis.crypto = require("node:crypto").webcrypto;
require("../web/logic.js");
const L = globalThis.SGLogic;
const date = "2026-12-23";
const start = +new Date(date + "T23:34:00");
const after = (min, sec = 0) => start + (min * 60 + sec) * 1000;
const create = (book, patch = {}) => {
  const item = L.entry(book, {Day:date, Title:"阅读", ...patch});
  book.Items.push(item);
  return item;
};
const clone = obj => JSON.parse(JSON.stringify(obj));

test("book and entry contain only synchronized data, including decimal tick strings", () => {
  const b = L.newBook(), e = create(b);
  assert.deepEqual(Object.keys(b).sort(),
    ["Categories", "Habits", "Items", "Rhythm", "SmartLists", "Templates", "TimerMode", "Trash", "UsePomodoro"]);
  assert.equal(b.Categories.length, 3);
  assert.equal(e.Cat, b.Categories[0].Id);
  assert.equal(e.Original, date);
  assert.match(e.Id, /^[0-9a-f]{32}$/);
  assert.equal(e.Running, "0");
  assert.equal(e.LastReminderUtc, "0");
  assert.equal(e.SnoozeUtc, "0");
  assert.deepEqual(e.Seconds, {});
  assert.equal(e.Logged, undefined);
  assert.deepEqual(clone(b), b);
});

test("every lifecycle stage validates against the shared sync contract", () => {
  const {validate} = require("../web/merge.js");
  const b = L.newBook(), e = create(b, {Start:1414, Remind:0, Estimate:55});
  const valid = () => assert.equal(validate(clone(b)), true);
  b.UsePomodoro = true;
  b.Templates.push(L.planFor(e, e.Day));
  L.repeat(b, e, 1, "2026-12-25");
  L.link(b, create(b, {Inbox:true}), e);
  L.focus(b, e, date);
  valid();
  assert.deepEqual(L.dueReminders(b, start), [e]);
  L.notified(e, start);
  L.snooze(e, 5, start);
  L.start(b, e, null, start);
  valid();
  L.skip(e, after(27));
  valid();
  L.trash(b, e, after(29));
  valid();
  L.restore(b, e, after(30));
  valid();
});

test("exact .NET deadline with sub-millisecond start and midnight split", () => {
  const b = L.newBook(), e = create(b, {Estimate:30});
  L.start(b, e, false, start + 999);
  assert.equal(e.Running, String(621355968000000000n + BigInt(start + 999) * 10000n));
  e.Running = String(BigInt(e.Running) + 1n);
  assert.equal(L.timer(e, after(1) + 999).elapsed, 59);
  assert.equal(L.timer(e, after(1) + 1000).elapsed, 60);
  assert.equal(L.completeDue(b, after(30) + 999), false);
  assert.equal(L.completeDue(b, after(30) + 1000), true);
  assert.equal(e.DoneAt, "2026-12-24T00:04:00");
  assert.deepEqual(e.Seconds, {"2026-12-23":1560, "2026-12-24":240});
  assert.equal(e.Status, 2);
  assert.equal(L.completeDue(b, after(40)), false);
});

test("calendar days use local midnights even when daylight saving changes the elapsed seconds", () => {
  for (const key of ["2026-03-08", "2026-11-01"]) {
    const b = L.newBook(), e = create(b, {Day:key, Estimate:0});
    const begin = +new Date(key + "T00:00:00");
    const next = L.add(key, 1), midnight = +new Date(next + "T00:00:00");
    L.start(b, e, false, begin);
    L.status(b, e, 2, midnight + 30000);
    assert.deepEqual(e.Seconds, {[key]:(midnight - begin) / 1000, [next]:30});
  }
});

test("manual state and live timer share the single active slot", () => {
  const b = L.newBook(), a = create(b), c = create(b);
  L.status(b, a, 1, start);
  assert.equal(L.active(b), a);
  assert.throws(() => L.start(b, c, false, start), /先完成/);
  assert.throws(() => L.status(b, c, 1, start), /进行中/);
  L.start(b, a, false, start);
  assert.throws(() => L.status(b, a, 0, after(1)), /计时/);
  assert.throws(() => L.status(b, a, 3, after(1)), /计时/);
  L.status(b, a, 2, after(2));
  L.status(b, a, 0, after(2));
  assert.equal(a.DoneAt, null);
  assert.equal(L.logged(a), 120);
  L.start(b, a, false, after(2));
  assert.equal(L.timer(a, after(2)).deadline, after(30));
  L.completeDue(b, after(31));
  L.status(b, a, 0, after(31));
  assert.throws(() => L.start(b, a, false, after(31)), /已用完/);
  L.setEstimate(a, 0, after(31));
  L.start(b, a, false, after(31));
  assert.equal(L.timer(a, after(2000)).deadline, null);
  assert.equal(L.timer(a, after(2000)).left, null);
  assert.equal(L.completeDue(b, after(2000)), false);
  L.status(b, a, 2, after(2000));
  assert.equal(L.logged(a), (2000 - 1) * 60);
  assert.equal(L.active(b), null);
});

test("frozen Pomodoro schedule, break skip, offline restart, exact focus-only report", () => {
  const b = L.newBook(), e = create(b, {Estimate:50});
  L.start(b, e, true, start);
  b.Rhythm.Focus = 2;
  b.UsePomodoro = true;
  assert.equal(e.Pomodoro.Rhythm.Focus, 25);
  const at = after(27);
  const info = L.timer(e, at);
  assert.deepEqual(info.phase, {rest:true, label:"短休息", round:1, duration:300, remaining:180, worked:1500});
  assert.equal(info.deadline, after(55));
  assert.deepEqual(L.snapshot(e, at).Seconds, {[date]:1500});
  assert.equal(L.logged(e), 0);
  L.skip(e, at);
  assert.throws(() => L.skip(e, at), /休息/);
  assert.deepEqual(e.Pomodoro.Skips, [{Wall:1620, Offset:180}]);
  assert.equal(L.timer(e, at).phase.round, 2);
  assert.equal(L.timer(e, after(28)).elapsed, 1560);
  assert.equal(L.timer(e, at).deadline, after(52));
  const restored = clone(b);
  assert.equal(L.completeDue(restored, after(52) - 1), false);
  assert.equal(L.completeDue(restored, after(52) + 86400000), true);
  const item = restored.Items[0];
  assert.equal(item.DoneAt, "2026-12-24T00:26:00");
  assert.deepEqual(item.Seconds, {[date]:1500, "2026-12-24":1500});
  assert.equal(item.Pomodoro, null);
  assert.match(item.History.at(-1), /专注 50 分钟，休息 2 分钟/);
});

test("phase and focus forecast agree with independent second-wise simulations across skips", () => {
  const b = L.newBook();
  for (let seed = 1; seed <= 8; seed++) {
    b.Rhythm = {Focus:1 + seed % 3, Short:1 + seed % 2, Long:3 + seed % 2, Rounds:1 + seed % 5};
    const r = b.Rhythm, e = create(b, {Estimate:80});
    L.start(b, e, true, start);
    let round = 1, left = r.Focus * 60, rest = false, worked = 0;
    for (let wall = 0; ; wall++) {
      const now = after(0, wall), info = L.timer(e, now);
      assert.equal(info.elapsed, worked);
      if (worked === 80 * 60) {
        assert.equal(info.deadline, now);
        assert.equal(L.completeDue(b, now), true);
        break;
      }
      assert.equal(info.phase.round, round);
      assert.equal(info.phase.rest, rest);
      assert.equal(info.phase.remaining, rest ? left : Math.min(left, 80 * 60 - worked));
      if (rest && (wall + round * 7) % (13 * seed + 53) === 0) {
        L.skip(e, now);
        round++;
        left = r.Focus * 60;
        rest = false;
      }
      if (!rest) worked++;
      if (!--left) {
        rest = !rest;
        if (!rest) round++;
        left = (!rest ? r.Focus : (round % r.Rounds ? r.Short : r.Long)) * 60;
      }
    }
  }
});

test("ask at zero counts the wait, extend from response, and continue indefinitely", () => {
  const b = L.newBook(), e = create(b, {Estimate:10});
  b.TimerMode = 2;
  L.start(b, e, false, start);
  b.TimerMode = 0;
  assert.equal(L.timer(e, after(10) - 1).overtime, false);
  assert.equal(L.timer(e, after(10)).overtime, true);
  assert.equal(L.completeDue(b, after(10)), false);
  L.overtime(e, "extend", after(10, 77));
  assert.equal(e.ExtraSeconds, 977);
  assert.equal(L.timer(e, after(11, 17)).deadline, after(25, 77));
  assert.equal(L.timer(e, after(25, 77)).overtime, true);
  L.overtime(e, "continue", after(25, 77));
  assert.equal(e.TimerMode, 1);
  assert.equal(L.timer(e, after(25, 85)).left, -8);
  assert.equal(L.needsSettlement(e, 3, after(35)), false);
  L.setEstimate(e, 3, after(35));
  assert.equal(e.ExtraSeconds, 0);
  L.status(b, e, 2, after(36, 17));
  assert.equal(L.logged(e), 2177);
});

test("shorter estimate settles the original timer without retroactive loss", () => {
  const b = L.newBook(), e = create(b, {Estimate:10});
  L.start(b, e, false, start);
  assert.equal(L.needsSettlement(e, 4, after(6)), true);
  L.setEstimate(e, 4, after(6));
  assert.equal(e.Status, 2);
  assert.equal(L.logged(e), 360);
  const late = create(b, {Estimate:5});
  L.start(b, late, false, start);
  L.setEstimate(late, 30, after(7));
  assert.equal(late.Status, 2);
  assert.equal(L.logged(late), 300);
});

test("scheduled reminders, snooze across midnight, completion and reschedule", () => {
  const b = L.newBook(), e = create(b, {Start:23 * 60 + 58, Remind:5});
  const other = create(b, {Inbox:true, Start:23 * 60 + 58, Remind:5});
  assert.equal(other.Remind, -1);
  assert.deepEqual(L.dueReminders(b, after(19) - 1), []);
  assert.deepEqual(L.dueReminders(b, after(19)), [e]);
  assert.deepEqual(L.dueReminders(b, after(55)), []);
  L.notified(e, after(24));
  assert.deepEqual(L.dueReminders(b, after(24)), []);
  L.snooze(e, 15, after(24));
  assert.deepEqual(L.dueReminders(b, after(39) - 1), []);
  assert.deepEqual(L.dueReminders(b, after(39)), [e]);
  L.notified(e, after(39));
  L.snooze(e, 5, after(39));
  L.status(b, e, 2, after(39));
  assert.equal(e.SnoozeUtc, "0");
  L.move(e, "2026-12-25");
  assert.equal(e.Notified, false);
  assert.equal(e.LastReminderUtc, "0");
  assert.equal(e.Start, 1438);
  assert.deepEqual(L.dueReminders(b, after(2 * 1440 + 19)), []);
});

test("inbox first assignment retains original plan, independent due date and history", () => {
  const b = L.newBook(), e = create(b, {Inbox:true, DueDay:"2026-12-29"});
  assert.equal(e.Original, null);
  L.move(e, "2026-12-24", 510);
  assert.equal(e.Original, "2026-12-24");
  L.move(e, "2026-12-25");
  assert.equal(e.Start, 510);
  e.Remind = 5;
  L.move(e, null);
  assert.equal(e.Remind, -1);
  assert.equal(e.Start, -1);
  assert.equal(e.Inbox, true);
  L.move(e, "2026-12-27");
  assert.equal(e.Original, "2026-12-24");
  assert.equal(e.DueDay, "2026-12-29");
  assert.equal(e.Customized, true);
});

test("repeat clamps month boundaries and resets child links, focus and steps", () => {
  const b = L.newBook(), e = create(b, {
    Day:"2028-01-31", FocusDay:date, DueDay:"2028-02-01", Status:2, Seconds:{[date]:45},
    Tags:["work"], Steps:[{Title:"确认", Done:true}]
  });
  const copies = L.repeat(b, e, 4, "2028-04-30");
  assert.deepEqual(copies.map(t => t.Day), ["2028-02-29", "2028-03-31", "2028-04-30"]);
  assert.equal(copies[0].DueDay, "2028-03-01");
  for (const t of copies) {
    assert.equal(t.Series, e.Series);
    assert.notEqual(t.Id, e.Id);
    assert.equal(t.Status, 0);
    assert.equal(t.FocusDay, null);
    assert.equal(t.ParentId, null);
    assert.equal(t.Original, t.Day);
    assert.equal(t.Steps[0].Done, false);
    assert.notEqual(t.Steps[0], e.Steps[0]);
    assert.notEqual(t.Tags, e.Tags);
    assert.equal(L.logged(t), 0);
  }
  const second = create(b);
  assert.deepEqual(L.repeat(b, second, 2, "2026-12-28").map(t => t.Day),
    ["2026-12-24", "2026-12-25", "2026-12-28"]);
  assert.throws(() => L.repeat(b, second, 1, "2030-01-01"), /两年/);
});

test("focus limit counts completed tasks and releasing a cancelled slot allows a replacement", () => {
  const b = L.newBook(), list = Array.from({length:4}, () => create(b));
  list.slice(0, 3).forEach(t => L.focus(b, t, date));
  L.status(b, list[0], 2, start);
  assert.throws(() => L.focus(b, list[3], date), /3/);
  L.status(b, list[1], 3, start);
  assert.equal(list[1].FocusDay, null);
  assert.equal(L.focus(b, list[3], date), true);
  L.focus(b, list[0], date);
  assert.equal(list[0].FocusDay, null);
});

test("subtask links survive recycle and parent purge detaches even recycled children", () => {
  const b = L.newBook(), p = create(b), c = create(b), d = create(b);
  L.link(b, c, p);
  assert.throws(() => L.link(b, p, d), /一层/);
  assert.throws(() => L.link(b, d, c), /一层/);
  assert.throws(() => L.repeat(b, c, 1, "2026-12-24"), /子任务/);
  L.start(b, p, false, start);
  L.trash(b, p, after(4));
  assert.equal(p.Status, 2);
  assert.equal(L.logged(p), 240);
  assert.equal(c.ParentId, p.Id);
  L.restore(b, p, after(5));
  assert.equal(p.DeleteGroup, null);
  assert.equal(p.DeletedAt, null);
  assert.equal(c.ParentId, p.Id);
  L.trash(b, c, after(7));
  L.trash(b, p, after(7), c.DeleteGroup);
  L.purge(b, p, after(8));
  assert.equal(c.ParentId, null);
  assert.equal(b.Trash.length, 1);
  L.restore(b, c, after(9));
  assert.equal(L.logged(c), 0);
});

test("planned-day and weekly habits preserve open streaks and support backfilling", () => {
  const mon = "2026-12-28", wed = "2026-12-30", next = "2027-01-06";
  const h = {Title:"晨读", Since:mon, Weekdays:5, WeeklyGoal:0, Days:[]};
  assert.throws(() => L.habitToggle(h, "2026-12-27", wed), /补录/);
  assert.throws(() => L.habitToggle(h, "2026-12-29", wed), /休息/);
  assert.throws(() => L.habitToggle(h, wed, mon), /补录/);
  L.habitToggle(h, mon, wed);
  assert.deepEqual(L.habitProgress(h, wed), {met:1, periods:1, streak:1, best:1, count:1, goal:2});
  L.habitToggle(h, wed, next);
  L.habitToggle(h, next, next);
  assert.deepEqual(L.habitProgress(h, next), {met:3, periods:4, streak:1, best:2, count:1, goal:2});
  L.habitToggle(h, "2027-01-04", next);
  assert.equal(L.habitProgress(h, next).streak, 4);
  h.Weekdays = 1;
  L.habitToggle(h, wed, next);
  assert.equal(h.Days.includes(wed), false);
  const weekly = {
    Title:"散步", Since:"2026-12-26", Weekdays:127, WeeklyGoal:3,
    Days:["2026-12-26", "2026-12-27", mon, wed, "2026-12-31"]
  };
  assert.deepEqual(L.habitWeek(weekly, "2026-12-26", next), {count:2, goal:2});
  assert.deepEqual(L.habitProgress(weekly, next), {met:2, periods:2, streak:2, best:2, count:0, goal:3});
  assert.equal(L.habitProgress(weekly, "2027-01-11").streak, 0);
});

test("smart lists combine status, categories, date windows, tags and independent due days", () => {
  const b = L.newBook(), e = create(b, {
    Tags:L.tags(" #learn,＃Learn  英语；英语 "), DueDay:"2026-12-27", Note:"Hello!"
  });
  assert.deepEqual(e.Tags, ["learn", "英语"]);
  assert.throws(() => L.tags("a".repeat(25)), /24/);
  assert.throws(() => L.tags(Array.from({length:21}, (_, i) => String(i)).join(",")), /20/);
  const matches = (filter, now = "2026-12-25") => L.match(e, filter, now);
  assert.equal(matches({State:5, Category:e.Cat, Query:"hello", Plan:4, Due:2, Tags:["LEARN", "英语"]}), true);
  assert.equal(matches({Plan:7, From:date, Until:date}), true);
  assert.equal(matches({Plan:3}), false);
  assert.equal(matches({Plan:9, Tags:["learn", "旅行"]}), false);
  assert.equal(matches({Plan:9, Tags:["learn", "旅行"], AnyTag:true}), true);
  assert.equal(matches({Category:b.Categories[1].Id}), false);
  assert.equal(matches({Due:1}, "2026-12-27"), true);
  assert.equal(matches({Due:3}, "2026-12-28"), true);
  L.start(b, e, false, start);
  assert.equal(matches({State:5}), false);
  L.status(b, e, 2, after(5));
  assert.equal(matches({Due:1}, "2026-12-27"), false);
  assert.equal(matches({State:3, Due:4}), true);
  L.move(e, null);
  assert.equal(matches({Plan:8}), true);
  assert.equal(matches({Plan:9}), false);
});

test("estimate averages completed tasks once across dates and excludes the current task", () => {
  const b = L.newBook(), cat = b.Categories[0].Id;
  const first = create(b, {Title:" ABC ", Status:2, Seconds:{[date]:30, "2026-12-24":60}});
  create(b, {Title:"其他", Status:2, Seconds:{[date]:30}});
  create(b, {Title:"ABC", Status:0, Seconds:{[date]:600}});
  assert.deepEqual(L.estimate(b, cat, "abc"), {count:1, average:1.5, minutes:2, exact:true});
  assert.deepEqual(L.estimate(b, cat, "未命名"), {count:2, average:1, minutes:1, exact:false});
  assert.deepEqual(L.estimate(b, cat, "abc", first.Id), {count:1, average:0.5, minutes:1, exact:false});
  assert.equal(L.estimate(b, b.Categories[1].Id, "abc"), null);
});

test("quick input matches Windows date, period, duration and leap-year cases", () => {
  const parse = text => L.parse(text, "2026-12-17", "2026-12-26");
  const samples = [
    ["明天下午三点 阅读 30 分钟", "阅读", "2026-12-27", 900, 30],
    ["下周一 09:30 准备周会 1 小时 15 分钟", "准备周会", "2026-12-28", 570, 75],
    ["今天中午十二点 午餐", "午餐", "2026-12-26", 720, 30],
    ["后天晚上八点半 观影 1.5小时", "观影", "2026-12-28", 1230, 90],
    ["下周日 预约", "预约", "2027-01-03", -1, 30],
    ["1月5日 阅读", "阅读", "2027-01-05", -1, 30],
    ["十二月三十一号 结算", "结算", "2026-12-31", -1, 30],
    ["2028-02-29 00:01 提交", "提交", "2028-02-29", 1, 30],
    ["2026/3/5 备忘", "备忘", "2026-03-05", -1, 30],
    ["09：05 核对表格 半小时", "核对表格", "2026-12-17", 545, 30],
    ["写作 两个小时", "写作", "2026-12-17", -1, 120],
    ["休息 0分钟", "休息", "2026-12-17", -1, 0],
    ["阅读 45分钟", "阅读", "2026-12-17", -1, 45],
    ["凌晨十二点零五分，写日记 一个半小时", "写日记", "2026-12-17", 5, 90]
  ];
  for (const [raw, Title, Day, Start, Estimate] of samples) {
    assert.deepEqual(parse(raw), {Title, Day, Original:Day, Start, Estimate}, raw);
  }
  const ambiguous = ["明天会更好", "3.5 版本", "整理 2026 年报告", "三点一线", "明天", "今天 11:30",
    "12月32日 开会 10分钟", "2027-02-29 研究", "明天 25:99 测试 5分钟", "明天 10:30 11:30 例会",
    "明天 后天 准备", "明天上午 讨论", "09:30-10:30 交流", "08:00 看书 1441分钟", "练习 30分钟 20分钟",
    "下午三点 阅读 25小时", "报告 2026年12月26日", "明天 09:30 30分钟", "明天 阅读 -15分钟",
    "后天 打扫 1.25小时", "10:00 会议 99999分钟"];
  for (const raw of ambiguous) assert.equal(parse(raw), null, raw);
});
