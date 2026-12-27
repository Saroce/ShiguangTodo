'use strict';

const { readFileSync, mkdirSync, existsSync } = require('node:fs');
const { join, resolve } = require('node:path');
const { createServer } = require('node:https');
const { X509Certificate, createHash, randomBytes, randomUUID, scrypt, timingSafeEqual } = require('node:crypto');
const { promisify, isDeepStrictEqual } = require('node:util');
const { DatabaseSync } = require('node:sqlite');
const { isLan, connection, showConnection, writeConnection } = require('./connect');
const { validate, merge } = require(existsSync(join(__dirname, 'merge.js')) ? './merge.js' : '../mobile/web/merge.js');

const MAX_BOOK = 8 * 1024 * 1024;
const MAX_MESSAGE = 3 * MAX_BOOK;
const LIFE = 90 * 86400000;
const RETAIN = 10;
const derive = promisify(scrypt);
const digest = value => createHash('sha256').update(value).digest('hex');
const randomHex = bytes => randomBytes(bytes).toString('hex');
const object = value => value !== null && typeof value === 'object' && !Array.isArray(value);

class ApiError extends Error {
  constructor(status, message) {
    super(message);
    this.status = status;
  }
}

function bad(message) { throw new ApiError(400, message); }
function expired() { throw new ApiError(401, '登录已失效，请重新登录。'); }
function tooLarge() { throw new ApiError(413, '同步数据过大，单份数据最多 8 MiB。'); }
function busy() { throw new ApiError(429, '请求过于频繁，请稍后重试。'); }

function openDatabase(file) {
  const db = new DatabaseSync(file, { allowExtension: false });
  try {
    db.exec([
      'PRAGMA busy_timeout=3000;',
      'PRAGMA foreign_keys=ON;',
      'PRAGMA synchronous=FULL;',
      'CREATE TABLE IF NOT EXISTS accounts(',
      '  id TEXT PRIMARY KEY, name TEXT UNIQUE COLLATE NOCASE NOT NULL, salt BLOB NOT NULL, verifier BLOB NOT NULL,',
      '  revision INTEGER NOT NULL DEFAULT 0, book TEXT);',
      'CREATE TABLE IF NOT EXISTS sessions(',
      '  digest TEXT PRIMARY KEY, account TEXT NOT NULL REFERENCES accounts(id), expires INTEGER NOT NULL);',
      'CREATE TABLE IF NOT EXISTS snapshots(',
      '  account TEXT NOT NULL REFERENCES accounts(id), revision INTEGER NOT NULL, saved INTEGER NOT NULL,',
      '  book TEXT NOT NULL, PRIMARY KEY(account, revision));'
    ].join('\n'));
    return db;
  } catch (err) {
    db.close();
    throw err;
  }
}

// Keep each read / merge / snapshot / update in a single transaction, including
// across a second process. No promises or network operations inside this block.
function transaction(db, action) {
  db.exec('BEGIN IMMEDIATE');
  try {
    const result = action();
    db.exec('COMMIT');
    return result;
  } catch (err) {
    db.exec('ROLLBACK');
    throw err;
  }
}

function checkBook(value) {
  if (!object(value)) bad('缺少有效的同步数据。');
  let text;
  try {
    text = JSON.stringify(value);
    validate(value);
  } catch (err) {
    bad(err instanceof RangeError ? '同步数据嵌套过深。' : err.message);
  }
  if (Buffer.byteLength(text) > MAX_BOOK) tooLarge();
  return text;
}

function checkChoices(value) {
  if (value === undefined || value === 'local' || value === 'remote') return;
  if (!object(value) || Object.entries(value).some(([key,v]) =>
    ['__proto__', 'prototype', 'constructor'].includes(key) || (v !== 'local' && v !== 'remote'))) {
    bad('请重新选择要保留的版本。');
  }
}

function sync(db, account, input) {
  // A device with no pending local changes only needs to read the current
  // revision. A probe can never replace or initialize a shared book.
  if (Object.keys(input).length === 1 && typeof input.probe === 'string' && /^\d{1,16}$/.test(input.probe)) {
    const row = db.prepare('SELECT revision,book FROM accounts WHERE id=?').get(account);
    if (!row.book) bad('还没有同步数据，请重新登录。');
    const revision = String(row.revision);
    return [200, revision === input.probe ? { revision, unchanged:true } : { revision, book:JSON.parse(row.book) }];
  }
  const { base, local, choices, revision } = input;
  checkChoices(choices);
  const localText = checkBook(local);
  if (base !== null) checkBook(base);
  return transaction(db, () => {
    const row = db.prepare('SELECT revision, book FROM accounts WHERE id=?').get(account);
    const version = String(row.revision);
    let book = local;
    let text = localText;
    if (row.book !== null) {
      const remote = JSON.parse(row.book);
      // Never apply previously chosen resolutions to another device's newer changes.
      const result = merge(base, local, remote, revision === version ? choices : undefined);
      if (!result.book) return [409, { revision: version, conflicts: result.conflicts }];
      book = result.book;
      text = checkBook(book);
      if (isDeepStrictEqual(book, remote)) return [200, { revision: version, book }];
      db.prepare('INSERT INTO snapshots VALUES(?,?,?,?)').run(account, row.revision, Date.now(), row.book);
      db.prepare('DELETE FROM snapshots WHERE account=? AND revision<=?').run(account, row.revision - RETAIN);
    }
    db.prepare('UPDATE accounts SET book=?, revision=revision+1 WHERE id=?').run(text, account);
    return [200, { book, revision: String(row.revision + 1) }];
  });
}

function session(db, header) {
  if (!/^Bearer [0-9a-f]{64}$/.test(header || '')) expired();
  const key = digest(header.slice(7));
  const user = db.prepare('SELECT account FROM sessions WHERE digest=? AND expires>?').get(key, Date.now());
  if (!user) expired();
  return { account: user.account, key };
}

// One personal account per service. A fresh invite is available on the host until
// that first account exists. Successful registration consumes it atomically.
function credentials(db, firstAccountCreated) {
  const empty = () => !db.prepare('SELECT 1 FROM accounts LIMIT 1').get();
  let invite = empty() ? randomHex(4).toUpperCase() : '';
  const limiter = new Map();
  let inFlight = 0;
  async function login(ip, registering, { username, password, invite: code }) {
    const now = Date.now();
    for (const [addr, state] of limiter) if (state.reset <= now) limiter.delete(addr);
    const window = limiter.get(ip) || { count: 0, reset: now + 60000 };
    if (window.count >= 12 || inFlight >= 3 || (!limiter.has(ip) && limiter.size >= 512)) busy();
    window.count++;
    limiter.set(ip, window);
    if (typeof username !== 'string' || !/^[a-zA-Z0-9_-]{3,32}$/.test(username)) bad('账号需要 3–32 位英文字母、数字、下划线或短横线。');
    if (typeof password !== 'string' || password.length < 8 || password.length > 128 ||
        !password.trim() || !password.isWellFormed()) bad('密码长度应为 8–128 个字符。');
    const taken = () => { throw new ApiError(403, '这台电脑已有账号，请直接登录。'); };
    if (registering) {
      if (!invite) taken();
      if (typeof code !== 'string' || !timingSafeEqual(Buffer.from(digest(code.toUpperCase())), Buffer.from(digest(invite)))) {
        throw new ApiError(403, managed ? '邀请码不正确，请重新打开电脑端的「手机同步」。' : '邀请码不正确，请查看电脑上的同步服务窗口。');
      }
    }
    const user = db.prepare('SELECT id, name, salt, verifier FROM accounts WHERE name=?').get(username);
    const salt = user ? user.salt : randomBytes(16);
    let hash;
    inFlight++;
    try {
      hash = await derive(password, salt, 32, { N: 32768, r: 8, p: 3, maxmem: 64 * 1024 * 1024 });
    } finally { inFlight--; }
    if (!registering && (!user || !timingSafeEqual(hash, user.verifier))) {
      throw new ApiError(401, '账号或密码错误。');
    }
    const id = user ? user.id : randomUUID();
    const token = randomHex(32);
    transaction(db, () => {
      if (registering) {
        if (!empty()) taken();
        db.prepare('INSERT INTO accounts(id,name,salt,verifier) VALUES(?,?,?,?)').run(id, username, salt, hash);
      }
      db.prepare('DELETE FROM sessions WHERE expires<=?').run(Date.now());
      db.prepare('INSERT INTO sessions VALUES(?,?,?)').run(digest(token), id, Date.now() + LIFE);
    });
    if (registering) {
      invite = '';
      firstAccountCreated();
    }
    limiter.delete(ip);
    return { token, userId: id, username: user ? user.name : username };
  }
  return { login, get invite() { return invite; } };
}

async function readBody(req, limit, discard = false) {
  if (!discard && !/^application\/json(?:\s*;|$)/i.test(req.headers['content-type'] || '')) {
    throw new ApiError(415, '请使用 JSON 格式。');
  }
  if (Number(req.headers['content-length']) > limit) tooLarge();
  const chunks = [];
  let size = 0;
  for await (const chunk of req.iterator({ destroyOnReturn: false })) {
    size += chunk.length;
    if (size > limit) tooLarge();
    if (!discard) chunks.push(chunk);
  }
  if (discard) return;
  let value;
  try {
    value = JSON.parse(new TextDecoder('utf-8', { fatal: true }).decode(Buffer.concat(chunks)));
  } catch { bad('无法解析请求内容。'); }
  if (!object(value)) bad('请求内容须为对象。');
  return value;
}

function send(res, status, payload) {
  const text = JSON.stringify(payload);
  if (Buffer.byteLength(text) > MAX_MESSAGE) tooLarge();
  res.writeHead(status, {
    'Content-Type': 'application/json; charset=utf-8',
    'Cache-Control': 'no-store',
    'X-Content-Type-Options': 'nosniff',
    'Connection': 'close'
  });
  res.end(text);
}

function createService({ folder, key, cert, registered = () => {} }) {
  const leaf = new X509Certificate(cert);
  if (Date.now() < Date.parse(leaf.validFrom) || Date.now() >= Date.parse(leaf.validTo)) {
    throw new Error('证书已过期或尚未生效，请检查系统日期和证书。');
  }
  const db = openDatabase(join(folder, 'sync.db'));
  const auth = credentials(db, registered);
  const server = createServer({ key, cert, minVersion: 'TLSv1.2', requestTimeout: 30000, headersTimeout: 10000 },
    async (req, res) => {
      try {
        const ip = req.socket.remoteAddress;
        if (!isLan(ip) || !isLan(req.socket.localAddress) || req.headers.origin) {
          throw new ApiError(403, '仅允许局域网客户端连接。');
        }
        if (req.method !== 'POST' || !['/v1/login','/v1/register','/v1/sync','/v1/logout'].includes(req.url)) {
          throw new ApiError(404, '同步服务接口不存在。');
        }
        if (req.url === '/v1/login' || req.url === '/v1/register') {
          const body = await readBody(req, 8192);
          send(res, 200, await auth.login(ip, req.url === '/v1/register', body));
        } else {
          let user;
          try { user = session(db, req.headers.authorization); }
          catch (err) {
            // Sending 401 while a streaming client is still writing can instead
            // produce a reset. Drain within the same timeout and byte limits,
            // without storing or parsing unauthenticated input.
            if (err instanceof ApiError && err.status === 401) await readBody(req, MAX_MESSAGE, true);
            throw err;
          }
          const body = await readBody(req, MAX_MESSAGE);
          if (req.url === '/v1/logout') {
            db.prepare('DELETE FROM sessions WHERE digest=?').run(user.key);
            send(res, 200, {});
          } else {
            session(db, req.headers.authorization);
            send(res, ...sync(db, user.account, body));
          }
        }
      } catch (err) {
        if (!res.headersSent && !res.destroyed) {
          if (err instanceof ApiError) send(res, err.status, { error: err.message });
          else send(res, 500, { error: '同步未完成，请检查电脑上的同步服务和剩余磁盘空间。' });
        }
      }
    });
  server.maxConnections = 24;
  server.setTimeout(35000);
  server.once('close', () => db.close());
  return {
    server, get invite() { return auth.invite; },
    pin: digest(leaf.raw).slice(0, 32)
  };
}

// Windows holds the write end of this pipe only while it owns this server.
// Closing it (including on a desktop crash) releases the listener. Give active
// HTTPS requests time to finish, then discard stalled clients and TLS handshakes.
function supervise(server) {
  const sockets = new Set();
  server.on('connection', socket => {
    sockets.add(socket);
    socket.once('close', () => sockets.delete(socket));
  });
  let closing = false;
  function shutdown() {
    if (closing) return;
    closing = true;
    process.stdin.destroy();
    server.close();
    if (sockets.size) {
      setTimeout(() => {
        for (const socket of sockets) socket.destroy();
      }, 2000).unref();
    }
  }
  process.stdin.once('end', shutdown).once('close', shutdown).once('error', shutdown);
  process.stdout.once('error', shutdown);
  process.stdin.resume();
  process.stdout.write('SHIGUANG_READY\n');
}

const managed = process.argv[5] === '--managed';
function startupError(err, fallback, message) {
  const code = /^[A-Z][A-Z0-9_]{0,63}$/.test(err.code) ? err.code : fallback;
  if (managed) console.error('SHIGUANG_ERROR ' + code);
  else console.error(message);
  process.exitCode = 1;
}

function main() {
  const folder = resolve(process.argv[2] || join(process.env.LOCALAPPDATA || '.', 'ShiguangSync'));
  const host = process.argv[3] || '0.0.0.0';
  const port = Number(process.argv[4] || 43861);
  if (host !== '0.0.0.0' && !isLan(host)) throw new Error('请选择内网 IPv4 地址。');
  if (!Number.isInteger(port) || port < 1 || port > 65535) throw new Error('端口应为 1 到 65535。');
  mkdirSync(folder, { recursive: true, mode: 0o700 });
  const local = join(folder, 'local.pem');
  if (!!process.env.SG_CERT !== !!process.env.SG_KEY) throw new Error('必须同时设置 SG_CERT 和 SG_KEY。');
  const key = readFileSync(process.env.SG_KEY || local);
  const cert = readFileSync(process.env.SG_CERT || local);
  const info = () => connection(host, port, service.pin, service.invite);
  const service = createService({ folder, key, cert, registered() {
    try { writeConnection(folder, info()); }
    catch { console.error(managed ? 'SHIGUANG_ERROR CONFIG' : '无法更新本机连接信息，请重启同步服务。'); }
  } });
  service.server.once('error', err => {
    startupError(err, 'LISTEN', err.code === 'EADDRINUSE' ? '同步端口已被占用，请确认是否已经启动。' : '无法监听所选地址或端口。');
  });
  service.server.listen(port, host, () => {
    try {
      const current = info();
      writeConnection(folder, current);
      if (managed) supervise(service.server);
      else showConnection(current);
    } catch (err) {
      startupError(err, 'CONFIG', '无法写入本机连接信息，请检查同步目录的权限。');
      service.server.close();
    }
  });
}

if (require.main === module) {
  try { main(); }
  catch (err) {
    startupError(err, 'STARTUP', '无法启动拾光同步服务。请检查证书、数据库及启动参数。 ' + (err.code || err.message));
  }
}
module.exports = { createService };
