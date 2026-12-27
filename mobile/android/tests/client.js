'use strict';
const { join } = require('node:path');
const { mkdirSync, existsSync, readdirSync } = require('node:fs');
const { createServer } = require('node:http');
const { connect } = require('node:net');
const { once } = require('node:events');
const { createInterface } = require('node:readline');
const { spawn, execFileSync } = require('node:child_process');

function javaTool(name) {
  const candidates = [process.env.JAVA_HOME];
  for (const drive of ['C', 'D', 'E']) {
    const dir = drive + ':\\Program Files\\Unity Hub\\Installs';
    if (existsSync(dir)) {
      for (const version of readdirSync(dir)) {
        candidates.push(join(dir, version, 'Editor/Data/PlaybackEngines/AndroidPlayer/OpenJDK'));
      }
    }
  }
  const home = candidates.find(p => p && existsSync(join(p, 'bin/javac.exe')));
  return home ? join(home, 'bin', name + '.exe') : name;
}

async function createAndroidClient(folder) {
  const classes = join(folder, 'classes');
  mkdirSync(classes, { recursive:true });
  execFileSync(javaTool('javac'), ['-encoding', 'UTF-8', '-d', classes, join(__dirname, '../src/SyncClient.java'),
    join(__dirname, 'LoopbackClient.java')], { windowsHide:true });
  // Only a test endpoint is permitted. Route the fixture's private IPv4 to the
  // loopback server without changing the APK's host validation or TLS handshake.
  let target = null;
  const listener = createServer();
  listener.on('connect', (req, client, head) => {
    if (!target || req.url !== '192.168.44.20:' + target) { client.destroy(); return; }
    const local = connect(Number(target), '127.0.0.1', () => {
      client.write('HTTP/1.1 200 Connection Established\r\n\r\n');
      if (head.length) local.write(head);
      client.pipe(local).pipe(client);
    });
    client.on('error', () => local.destroy());
    local.on('error', () => client.destroy());
    client.on('close', () => local.destroy());
    local.on('close', () => client.destroy());
  });
  listener.listen(0, '127.0.0.1');
  await once(listener, 'listening');
  const child = spawn(javaTool('java'), ['-cp', classes, 'io.github.saroce.shiguangtodo.LoopbackClient',
    String(listener.address().port)], { windowsHide:true, stdio:['pipe','pipe','inherit'] });
  const lines = createInterface({ input:child.stdout, crlfDelay:Infinity })[Symbol.asyncIterator]();
  const done = once(child, 'exit');
  let pending = false;
  async function send({ address, action, token = '', body = {} }) {
    if (pending) throw Error('Use one request at a time.');
    const parts = /^https:\/\/127\.0\.0\.1:(\d{1,5})#([a-f0-9]{32})$/.exec(address);
    if (!parts || /[\t\r\n]/.test(action + token)) throw Error('Expected a loopback test address and simple headers.');
    target = parts[1];
    pending = true;
    try {
      child.stdin.write(['https://192.168.44.20:' + target, parts[2], '/v1/' + action,
        token || '', JSON.stringify(body)].join('\t') + '\n');
      const { value, done } = await lines.next();
      if (done) throw Error('Java client exited before responding.');
      const [status, text] = value.split('\t', 2);
      return { status:Number(status), body:status === '0' ? {error:text} : JSON.parse(text || '{}') };
    } finally { pending = false; target = null; }
  }
  async function close() {
    child.stdin.end();
    const [status] = await done;
    await new Promise(resolve => listener.close(resolve));
    if (status !== 0) throw Error('Java test client failed.');
  }
  return { send, close };
}
module.exports = { createAndroidClient };
