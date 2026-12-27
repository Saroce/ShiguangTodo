'use strict';
// Windows, Node 22.13+ and a JDK. Run: node mobile/tests/win-e2e.js
// The real C# and Android HTTPS clients share a disposable service on loopback.
const assert = require('node:assert/strict');
const { randomBytes } = require('node:crypto');
const { once } = require('node:events');
const { mkdtempSync, readdirSync, readFileSync, realpathSync, rmSync } = require('node:fs');
const { tmpdir } = require('node:os');
const { dirname, join } = require('node:path');
const { execFileSync, spawn } = require('node:child_process');
const { createInterface } = require('node:readline');
const { createService } = require('../../sync-server/server.js');
const { createAndroidClient } = require('../android/tests/client.js');
const { validate } = require('../web/merge.js');
require('../web/logic.js');
const L = globalThis.SGLogic;

function windowsClient(folder) {
  const src = join(__dirname, '../../src');
  const fx = join(process.env.SystemRoot, 'Microsoft.NET/Framework64/v4.0.30319');
  const exe = join(folder, 'win-test.exe');
  const refs = ['System', 'System.Core', 'System.Security', 'System.Xaml', 'System.Drawing',
    'System.Windows.Forms', 'System.Web.Extensions', 'WPF/WindowsBase', 'WPF/PresentationCore',
    'WPF/PresentationFramework', 'System.Runtime', 'System.Runtime.InteropServices.WindowsRuntime',
    'System.Runtime.WindowsRuntime'].map(name => '/r:' + join(fx, name + '.dll'));
  for (const name of ['Foundation', 'Globalization'])
    refs.push('/r:' + join(process.env.SystemRoot, 'System32/WinMetadata/Windows.' + name + '.winmd'));
  execFileSync(join(fx, 'csc.exe'), ['/nologo', '/codepage:65001', '/platform:x64', '/target:exe',
    '/out:' + exe, '/main:Shiguang.WinE2E', ...refs, join(__dirname, 'win-e2e.cs'),
    ...readdirSync(src).filter(f => f.endsWith('.cs')).map(f => join(src, f))
  ], { windowsHide: true, stdio: 'inherit' });
  const child = spawn(exe, [], { windowsHide: true, cwd: folder, stdio: ['pipe', 'pipe', 'inherit'] });
  const exited = once(child, 'exit');
  const lines = createInterface({ input: child.stdout, crlfDelay: Infinity })[Symbol.asyncIterator]();
  async function next(message) {
    child.stdin.write(message + '\n');
    const { value, done } = await lines.next();
    assert.equal(done, false, 'Windows client exited before returning a book');
    const book = JSON.parse(value);
    assert.ok(validate(book));
    return book;
  }
  return { next, close: async () => { child.stdin.end(); return (await exited)[0]; } };
}

function phoneBook() {
  const book = L.newBook(), Day = '2026-07-15';
  const task = L.entry(book, { Title: '手机任务 🌙', Day, Start: 600, Remind: 5, Tags: ['复习'], DueDay: Day });
  const child = L.entry(book, { Title: '稍后再做', Day, Inbox: true });
  const old = L.entry(book, { Title: '已删除的任务', Day });
  book.Items.push(task, child, old);
  L.link(book, child, task);
  L.focus(book, task, Day);
  L.trash(book, old, new Date(Day + 'T15:00:00'));
  book.Templates.push(L.planFor(task, Day));
  book.Habits.push({ Id: L.id(), Title: '阅读', Since: Day, Weekdays: 127, WeeklyGoal: 0, Days: [] });
  L.habitToggle(book.Habits[0], Day, Day);
  book.SmartLists.push({ Name: '复习', Query: '', Category: task.Cat, State: 0, Plan: 0,
    Due: 0, AnyTag: false, Tags: ['复习'], From: null, Until: null });
  assert.ok(validate(book));
  return { book, id: task.Id };
}

async function exercise(service, win, android) {
  const address = 'https://127.0.0.1:' + service.server.address().port + '#' + service.pin;
  const user = { username: 'local_test', password: '临时' + randomBytes(16).toString('hex') };
  const initial = await win.next(JSON.stringify({ ...user, address, invite: service.invite }));
  const desktop = initial.Items[0];
  assert.ok(desktop.Running.endsWith('0127'));
  assert.deepEqual(desktop.Pomodoro.Skips, [{ Wall: 65, Offset: 55 }]);
  const wrong = address.slice(0, -1) + (address.endsWith('f') ? '0' : 'f');
  const bad = await android.send({ address: wrong, action: 'login', body: user });
  assert.equal(bad.status, 0, 'Android accepted the incorrect pin');
  const login = await android.send({ address, action: 'login', body: user });
  assert.equal(login.status, 200);
  const token = login.body.token;
  const sync = async (base, local) => {
    const reply = await android.send({ address, action: 'sync', token, body: { base, local } });
    assert.equal(reply.status, 200, reply.body.error);
    assert.ok(validate(reply.body.book));
    return reply.body.book;
  };
  const phone = phoneBook();
  const first = await sync(null, phone.book);
  assert.equal(first.Categories.length, 3);
  assert.deepEqual(first.Items.find(e => e.Id === desktop.Id), desktop);
  console.log('PASS  Windows registration, Android login, certificate pinning, initial merge');

  const edit = structuredClone(first);
  const start = +new Date('2026-07-14T23:59:30');
  assert.equal(L.completeDue(edit, start + 125000), false);
  assert.equal(L.completeDue(edit, start + 125001), true);
  edit.Items.find(e => e.Id === desktop.Id).Steps[0].Done = true;
  const mobile = edit.Items.find(e => e.Id === phone.id);
  const at = +new Date('2026-07-15T10:00:00.123');
  L.notified(mobile, at);
  L.snooze(mobile, 5, at);
  L.start(edit, mobile, true, at);
  L.skip(mobile, at + 65000);
  const updated = await sync(first, edit);
  const merged = await win.next('merge');
  const received = await sync(updated, updated);
  assert.deepEqual(received, merged);
  assert.deepEqual(merged.Items.find(e => e.Id === phone.id), mobile);
  assert.equal(merged.Items.find(e => e.Id === desktop.Id).Note, '电脑离线备注');
  console.log('PASS  Android settlement across midnight, skipped breaks, offline edits, SQLite reload');

  const rename = structuredClone(received);
  rename.Items.find(e => e.Id === desktop.Id).Title = '手机改名';
  const chosen = await sync(received, rename);
  assert.deepEqual(await win.next('conflict'), chosen);
  assert.equal((await android.send({ address, action: 'logout', token })).status, 200);
  assert.equal((await android.send({ address, action: 'sync', token })).status, 401);
  console.log('PASS  Explicit conflict choice, no-op revision, independent logout on both clients');
}

async function main() {
  const root = realpathSync(tmpdir());
  const folder = mkdtempSync(join(root, 'ShiguangE2E-'));
  let service, win, android, status;
  try {
    const env = { ...process.env };
    delete env.SG_CERT;
    delete env.SG_KEY;
    execFileSync('powershell.exe', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File',
      join(__dirname, '../../sync-server/start.ps1'), '-InitOnly', '-DataDir', folder],
    { windowsHide: true, env });
    const pem = readFileSync(join(folder, 'local.pem'));
    service = createService({ folder, key: pem, cert: pem });
    service.server.listen(0, '127.0.0.1');
    await once(service.server, 'listening');
    win = windowsClient(folder);
    android = await createAndroidClient(folder);
    await exercise(service, win, android);
  } finally {
    try {
      if (win) status = await win.close();
      if (android) await android.close();
    } finally {
      if (service) await new Promise(resolve => service.server.close(resolve));
      assert.equal(dirname(realpathSync(folder)), root);
      rmSync(folder, { recursive: true, force: true, maxRetries: 3 });
    }
  }
  assert.equal(status, 0, 'Windows client failed');
}
main().catch(error => { console.error(error); process.exitCode = 1; });
