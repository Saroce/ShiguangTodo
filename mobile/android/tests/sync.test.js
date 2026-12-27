'use strict';
// node --test mobile/android/tests/sync.test.js
const test = require('node:test');
const assert = require('node:assert/strict');
const { mkdtempSync, rmSync, readFileSync, realpathSync } = require('node:fs');
const { join, dirname, basename } = require('node:path');
const { tmpdir } = require('node:os');
const { once } = require('node:events');
const { execFileSync } = require('node:child_process');
const { createAndroidClient } = require('./client');
const { createService } = require('../../../sync-server/server');
require('../../web/logic');

test('Android Java 传输层对接隔离服务：证书、账号、两端修改、冲突和退出', async () => {
  const dir = mkdtempSync(join(tmpdir(), 'shiguang-android-'));
  let android, service;
  try {
    execFileSync('powershell.exe', ['-ExecutionPolicy', 'Bypass', '-NoProfile', '-File',
      join(__dirname, '../../../sync-server/start.ps1'), '-InitOnly', '-DataDir', dir], { windowsHide:true });
    const pem = readFileSync(join(dir, 'local.pem'));
    service = createService({folder:dir, key:pem, cert:pem});
    service.server.listen(0, '127.0.0.1');
    await once(service.server, 'listening');
    android = await createAndroidClient(dir);
    const address = 'https://127.0.0.1:' + service.server.address().port + '#' + service.pin;
    const request = async (action, body, token, expected = 200) => {
      const result = await android.send({ address, action, body, token });
      assert.equal(result.status, expected, result.body.error || action);
      return result.body;
    };
    const credentials = { username:'phone', password:'测试号码-test123' };
    const mismatch = await android.send({ address:address.slice(0,-1) + (address.endsWith('0') ? '1' : '0'),
      action:'register', body:{...credentials, invite:service.invite} });
    assert.equal(mismatch.status, 0);
    assert.match(mismatch.body.error, /证书/);
    const a = await request('register', {...credentials, invite:service.invite});
    const b = await request('login', credentials);
    assert.equal(a.userId, b.userId);
    const local = SGLogic.newBook();
    const task = SGLogic.entry(local, { Title:'🌱 练习中文与 emoji', Tags:['日期'], Steps:[{ Title:'检查', Done:false }] });
    local.Items.push(task);
    SGLogic.start(local, task, true);
    const initial = await request('sync', {base:null, local}, a.token);
    assert.deepEqual(initial.book, local);
    const peer = await request('sync', {base:null, local:SGLogic.newBook()}, b.token);
    assert.equal(peer.book.Items[0].Running, task.Running);
    const offline = structuredClone(peer.book);
    offline.Items.push(SGLogic.entry(offline, {Title:'来自另一端'}));
    await request('sync', {base:peer.book, local:offline}, b.token);
    task.Note = '手机端备注';
    const { book:combined } = await request('sync', {base:initial.book, local}, a.token);
    assert.ok(combined.Items.some(entry => entry.Title === '来自另一端'));
    assert.ok(combined.Items.some(entry => entry.Note === task.Note));
    const changed = structuredClone(combined);
    changed.Items[0].Title = '对端版本';
    await request('sync', {base:combined, local:changed}, b.token);
    changed.Items[0].Title = '本机版本';
    const asked = await request('sync', {base:combined, local:changed}, a.token, 409);
    assert.ok(asked.conflicts.length);
    const settled = await request('sync', {base:combined, local:changed, choices:'local', revision:asked.revision}, a.token);
    assert.equal(settled.book.Items[0].Title, '本机版本');
    await request('logout', {}, a.token);
    await request('sync', {base:null, local}, a.token, 401);
    const large = SGLogic.newBook();
    for (let i=0; i<160; i++) large.Items.push(SGLogic.entry(large, {Title:'测试' + i, Note:'一'.repeat(180)}));
    await request('sync', {base:null, local:large}, a.token, 401);
  } finally {
    if (android) await android.close();
    if (service) await new Promise(resolve => service.server.close(resolve));
    if (dirname(realpathSync(dir)) === realpathSync(tmpdir()) && /^shiguang-android-\w+$/.test(basename(dir))) {
      rmSync(dir, { recursive:true, force:true });
    }
  }
});
