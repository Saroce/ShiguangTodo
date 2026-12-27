'use strict';
// node --test sync-server/server.test.js
const { before, after, test } = require('node:test');
const assert = require('node:assert/strict');
const { mkdtempSync, rmSync, readFileSync, realpathSync, writeFileSync } = require('node:fs');
const { createHash, X509Certificate } = require('node:crypto');
const { join, dirname, basename } = require('node:path');
const { tmpdir } = require('node:os');
const { execFileSync, spawn } = require('node:child_process');
const { connect } = require('node:net');
const { DatabaseSync } = require('node:sqlite');
const https = require('node:https');
const { once } = require('node:events');
const { createService } = require('./server');
const { isLan, connection, writeConnection, qrPng } = require('./connect');
require('../mobile/web/logic.js');
const L = globalThis.SGLogic;
const users = { username: 'test_local', password: '拾光测试aB123456' };
const testEnv = { ...process.env };
delete testEnv.SG_CERT;
delete testEnv.SG_KEY;
let folder, pem;

before(() => {
  folder = mkdtempSync(join(tmpdir(), 'shiguang-隔离测试-'));
  const generate = () => execFileSync('powershell.exe', [
    '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', join(__dirname, 'start.ps1'),
    '-InitOnly', '-DataDir', folder
  ], { windowsHide: true, env: testEnv });
  generate();
  pem = readFileSync(join(folder, 'local.pem'));
  generate();
  assert.deepEqual(readFileSync(join(folder, 'local.pem')), pem);
});

after(() => {
  if (!folder) return;
  const target = realpathSync(folder);
  assert.equal(dirname(target), realpathSync(tmpdir()));
  assert.match(basename(target), /^shiguang-隔离测试-\w{6}$/);
  rmSync(target, { recursive: true, force: true });
});

function verifyPin(pin) {
  return (_, cert) => {
    const got = createHash('sha256').update(cert.raw).digest('hex').slice(0, 32);
    return got === pin ? undefined : new Error('证书不匹配');
  };
}

async function start(key) {
  const dir = mkdtempSync(join(folder, key));
  const reopen = async () => {
    const service = createService({ folder: dir, key: pem, cert: pem });
    service.server.listen(0, '127.0.0.1');
    await once(service.server, 'listening');
    const port = service.server.address().port;
    function request(path, body, token, headers = {}, pin = service.pin) {
      return new Promise((resolve, reject) => {
        const data = typeof body === 'string' ? body : JSON.stringify(body);
        const req = https.request({
          host: '127.0.0.1', port, path: '/v1/' + path, method: 'POST', agent: false,
          ca: new X509Certificate(pem).toString(),
          checkServerIdentity: verifyPin(pin),
          headers: {
            'Content-Type': 'application/json; charset=UTF-8',
            'Content-Length': Buffer.byteLength(data),
            ...(token ? { Authorization: 'Bearer ' + token } : {}), ...headers
          },
          timeout: 10000
        }, res => {
          const chunks = [];
          res.on('data', chunk => chunks.push(chunk));
          res.on('end', () => {
            try {
              assert.equal(res.headers['cache-control'], 'no-store');
              resolve({ status: res.statusCode, ...JSON.parse(Buffer.concat(chunks).toString('utf8')) });
            } catch (err) { reject(err); }
          });
        });
        req.on('error', reject);
        req.on('timeout', () => req.destroy(new Error('超时')));
        req.end(data);
      });
    }
    const close = () => new Promise(resolve => service.server.close(resolve));
    const register = () => request('register', { ...users, invite: service.invite });
    const sql = () => new DatabaseSync(join(dir, 'sync.db'));
    return { dir, port, service, request, close, register, reopen, sql };
  };
  return reopen();
}

function launchManaged(t, s) {
  const child = spawn(process.execPath, ['--no-warnings', join(__dirname, 'server.js'),
    s.dir, '127.0.0.1', String(s.port), '--managed'], { env: testEnv, windowsHide: true, timeout: 10000 });
  const closed = once(child, 'close');
  let out = '', err = '';
  child.stdout.setEncoding('utf8').on('data', text => { out += text; });
  child.stderr.setEncoding('utf8').on('data', text => { err += text; });
  t.after(async () => {
    if (child.exitCode === null && !child.signalCode) child.kill();
    await closed;
  });
  async function ready() {
    while (!out.includes('\n') && child.exitCode === null && !child.signalCode)
      await Promise.race([once(child.stdout, 'data'), closed]);
    assert.equal(out, 'SHIGUANG_READY\n', err);
    return JSON.parse(readFileSync(join(s.dir, 'connect.json')));
  }
  async function exited(code) {
    const [actual] = await closed;
    assert.equal(actual, code, err);
    assert.equal(out, code === 0 ? 'SHIGUANG_READY\n' : '');
    if (code === 0) assert.equal(err, '');
    return err;
  }
  return { child, ready, exited };
}

test('后台启动先更新连接文件，退出后重启沿用证书、账号和已提交数据', async t => {
  const s = await start('托管 启动');
  await s.close();
  writeFileSync(join(s.dir, 'local.pem'), pem);
  writeFileSync(join(s.dir, 'connect.json'), '{}');
  const first = launchManaged(t, s);
  const info = await first.ready();
  assert.equal(info.url, 'https://127.0.0.1:' + s.port + '#' + s.service.pin);
  assert.match(info.invite, /^[0-9A-F]{8}$/);
  const { token } = await s.request('register', { ...users, invite: info.invite });
  assert.ok(token);
  const body = JSON.stringify({base:null, local:L.newBook()});
  // A desktop exit must not cut off a phone's already accepted final write.
  const req = https.request({
    host: '127.0.0.1', port: s.port, method: 'POST', path: '/v1/sync', agent: false,
    ca: new X509Certificate(pem).toString(), checkServerIdentity: verifyPin(s.service.pin),
    headers: {
      'Content-Type': 'application/json', 'Content-Length': Buffer.byteLength(body),
      Authorization: 'Bearer ' + token
    }
  });
  const response = once(req, 'response');
  await new Promise((resolve, reject) => req.write(body.slice(0, -1), err => err ? reject(err) : resolve()));
  first.child.stdin.end();
  await new Promise(resolve => setTimeout(resolve, 60));
  req.end('}');
  const [reply] = await response;
  assert.equal(reply.statusCode, 200);
  reply.resume();
  await first.exited(0);

  const second = launchManaged(t, s);
  const next = await second.ready();
  assert.equal(next.url, info.url);
  assert.equal(next.invite, '');
  assert.equal((await s.request('sync', { probe: '1' }, token)).unchanged, true);
  second.child.stdin.destroy();
  await second.exited(0);
});

test('端口被占用时通知桌面并退出，不影响已运行的服务或邀请码', async t => {
  const s = await start('existing');
  try {
    writeFileSync(join(s.dir, 'local.pem'), pem);
    const info = connection('127.0.0.1', s.port, s.service.pin, s.service.invite);
    writeConnection(s.dir, info);
    const duplicate = launchManaged(t, s);
    assert.equal(await duplicate.exited(1), 'SHIGUANG_ERROR EADDRINUSE\n');
    assert.deepEqual(JSON.parse(readFileSync(join(s.dir, 'connect.json'))), info);
    assert.equal((await s.register()).status, 200);
  } finally { await s.close(); }
});

test('父进程管道意外关闭时，停滞的 TLS 握手不能使服务残留', async t => {
  const s = await start('stalled');
  await s.close();
  writeFileSync(join(s.dir, 'local.pem'), pem);
  const active = launchManaged(t, s);
  await active.ready();
  const stalled = connect(s.port, '127.0.0.1');
  try {
    await once(stalled, 'connect');
    stalled.on('error', () => {});
    active.child.stdin.destroy();
    await active.exited(0);
    const again = launchManaged(t, s);
    await again.ready();
    again.child.stdin.end();
    await again.exited(0);
  } finally { stalled.destroy(); }
});

test('仅本机与私有 IPv4；连接串含固定指纹，二维码不含邀请码', async () => {
  for (const addr of ['127.0.0.1','10.0.1.2','192.168.0.10','172.16.0.1','172.31.255.255']) assert.ok(isLan(addr));
  for (const addr of ['172.15.0.1','172.32.0.1','192.169.1.1','0.0.0.0','127.0.0.1.attacker.invalid','::1']) assert.ok(!isLan(addr));
  const s = await start('connect');
  try {
    const info = connection('192.168.1.50', s.port, s.service.pin, s.service.invite);
    assert.match(info.url, /^https:\/\/192\.168\.1\.50:\d+#[a-f0-9]{32}$/);
    assert.deepEqual(info.addresses, [info.url]);
    assert.equal(info.qrs[0], qrPng(info.url));
    if (info.qrs[0]) assert.equal(Buffer.from(info.qrs[0], 'base64').subarray(0, 8).toString('hex'), '89504e470d0a1a0a');
    writeConnection(s.dir, info);
    writeConnection(s.dir, { ...info, invite: '' });
    assert.equal(JSON.parse(readFileSync(join(s.dir, 'connect.json'))).invite, '');
    await assert.rejects(s.request('login', users, null, {}, 'f'.repeat(32)), /证书不匹配/);
  } finally { await s.close(); }
});

test('注册、登录、令牌散列、过期、注销与重启', async () => {
  let s = await start('auth');
  try {
    const invite = s.service.invite;
    assert.equal((await s.request('register', users)).status, 403);
    assert.equal((await s.request('register', { ...users, username:'不合法', invite })).status, 400);
    const win = await s.register();
    assert.equal(win.status, 200);
    assert.match(win.token, /^[a-f0-9]{64}$/);
    assert.equal(s.service.invite, '');
    assert.equal((await s.request('register', { ...users, invite })).status, 403);
    assert.equal((await s.request('login', { ...users, password:'wrong-password' })).status, 401);
    const android = await s.request('login', { ...users, username:users.username.toUpperCase() });
    assert.equal(android.userId, win.userId);
    assert.equal(android.username, win.username);
    assert.notEqual(android.token, win.token);
    assert.equal((await s.request('logout', {}, android.token)).status, 200);
    assert.equal((await s.request('sync', {}, android.token)).status, 401);
    assert.equal((await s.request('sync', { base: null, local: L.newBook() }, win.token)).status, 200);
    await s.close();
    s = await s.reopen();
    assert.equal(s.service.invite, '');
    assert.equal((await s.request('sync', { base: null, local: L.newBook() }, win.token)).revision, '1');
    const db = s.sql();
    try {
      const { salt, verifier } = db.prepare('SELECT salt, verifier FROM accounts').get();
      assert.equal(salt.length, 16);
      assert.equal(verifier.length, 32);
      const session = db.prepare('SELECT * FROM sessions').get();
      assert.equal(session.digest, createHash('sha256').update(win.token).digest('hex'));
      assert.ok(Math.abs(session.expires - Date.now() - 90 * 86400000) < 60000);
      db.exec('UPDATE sessions SET expires=0');
    } finally { db.close(); }
    assert.equal((await s.request('sync', {}, win.token)).status, 401);
  } finally { await s.close(); }
});

test('并发注册只产生一个账户，错误邀请码受限', async () => {
  const s = await start('race');
  try {
    const responses = await Promise.all([s.register(), s.register()]);
    assert.deepEqual(responses.map(r => r.status).sort(), [200,403]);
    for (let i = 0; i < 12; i++) await s.request('register', users);
    assert.equal((await s.request('register', users)).status, 429);
  } finally { await s.close(); }
});

test('两个客户端独立修改、双向合并、版本过期、手动解决冲突', async () => {
  const s = await start('merge');
  try {
    const win = await s.register(), mobile = await s.request('login', users);
    const sync = (who, base, local, extra) => s.request('sync', { base, local, ...extra }, who.token);
    const initial = L.newBook();
    initial.Items.push(L.entry(initial, { Title:'电脑的日程', Steps:[{ Title:'步骤', Done:false }] }));
    const first = await sync(win, null, initial);
    assert.equal(first.revision, '1');
    const idle = await s.request('sync', { probe:'1' }, win.token);
    assert.equal(idle.unchanged, true);
    assert.equal(idle.book, undefined);
    assert.equal((await s.request('sync', { probe:'1' })).status, 401);
    const fromPhone = L.newBook();
    fromPhone.Items.push(L.entry(fromPhone, { Title:'手机的日程' }));
    const second = await sync(mobile, null, fromPhone);
    assert.equal(second.book.Items.length, 2);
    assert.equal(second.book.Categories.length, 3);
    assert.deepEqual((await s.request('sync',{ probe:'1' },win.token)).book,second.book);
    const p = structuredClone(second.book), w = structuredClone(first.book);
    w.Items[0].Title = '电脑改过';
    p.Items[0].Steps[0].Done = true;
    const [wResult,pResult] = await Promise.all([sync(win, first.book, w), sync(mobile, second.book, p)]);
    const merged = await sync(win, wResult.book, wResult.book);
    assert.deepEqual([wResult.revision, pResult.revision].sort(), ['3','4']);
    assert.equal(merged.book.Items[0].Title, '电脑改过');
    assert.equal(merged.book.Items[0].Steps[0].Done, true);
    const changed = structuredClone(merged.book), edited = structuredClone(merged.book);
    changed.Items[0].Title = '电脑标题';
    edited.Items[0].Title = '手机标题';
    const updated = await sync(win, merged.book, changed);
    const conflict = await sync(mobile, merged.book, edited);
    assert.equal(conflict.status, 409);
    assert.equal(conflict.revision, updated.revision);
    assert.equal(conflict.conflicts.length, 1);
    changed.Items[0].Title = '再次编辑';
    const next = await sync(win, updated.book, changed);
    const stale = await sync(mobile, merged.book, edited, { choices: 'local', revision:conflict.revision });
    assert.equal(stale.status, 409);
    assert.equal(stale.revision, next.revision);
    const chosen = await sync(mobile, merged.book, edited, { choices: { [stale.conflicts[0].key]:'local' }, revision:stale.revision });
    assert.equal(chosen.book.Items[0].Title, '手机标题');
    const final = await sync(win, next.book, next.book);
    assert.deepEqual(final.book, chosen.book);
    assert.equal(final.revision, chosen.revision);
  } finally { await s.close(); }
});

test('拒绝不完整或超限数据，回滚失败写入，保留最近十份完整历史', async () => {
  const s = await start('check');
  try {
    const { token } = await s.register();
    const sync = body => s.request('sync', body, token);
    assert.equal((await s.request('sync', {})).status, 401);
    assert.equal((await s.request('sync', {}, token, { Origin:'https://example.com' })).status, 403);
    assert.equal((await s.request('sync', {}, token, { 'Content-Type':'text/plain' })).status, 415);
    assert.equal((await sync('bad')).status, 400);
    const local = L.newBook();
    local.Items.push(L.entry(local, { Title:'测试' }));
    assert.equal((await sync({ local })).status, 400);
    assert.equal((await sync({ base:null, local:{ ...local, Items:null } })).status, 400);
    assert.equal((await sync({ base:null, local, choices:true })).status, 400);
    local.Items[0].History.push('a'.repeat(8388608));
    assert.equal((await sync({ base:null, local })).status, 413);
    local.Items[0].History = [];
    let base = null;
    for (let i = 1; i <= 13; i++) {
      local.Items[0].Title = '任务' + i;
      const current = await sync({ base, local });
      assert.equal(current.revision, String(i));
      base = current.book;
    }
    const db = s.sql();
    try {
      db.exec("CREATE TRIGGER fault BEFORE UPDATE ON accounts BEGIN SELECT RAISE(ABORT, 'test'); END");
      local.Items[0].Title = '应回滚';
      assert.equal((await sync({ base, local })).status, 500);
      assert.deepEqual((await sync({ base, local:base })).book, base);
      const saved = db.prepare('SELECT * FROM snapshots ORDER BY revision').all();
      assert.equal(saved.length, 10);
      assert.equal(JSON.parse(saved[0].book).Items[0].Title, '任务3');
      assert.equal(JSON.parse(saved[9].book).Items[0].Title, '任务12');
    } finally { db.close(); }
  } finally { await s.close(); }
});
