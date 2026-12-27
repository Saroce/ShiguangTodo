'use strict';

const { join, dirname } = require('node:path');
const { networkInterfaces } = require('node:os');
const { isIPv4 } = require('node:net');
const { crc32, deflateSync } = require('node:zlib');
const { writeFileSync, renameSync, rmSync } = require('node:fs');

function isLan(address) {
  if (!isIPv4(address)) return false;
  const [a,b] = address.split('.').map(Number);
  return a === 127 || a === 10 || (a === 172 && b >= 16 && b <= 31) || (a === 192 && b === 168);
}

// qrcode-terminal is optional, either bundled with the release or included in npm.
const qr = (() => {
  const locations = [
    join(__dirname, 'qrcode-terminal'),
    join(dirname(process.execPath), 'node_modules/npm/node_modules/qrcode-terminal')
  ];
  for (const folder of locations) {
    try {
      return {
        Matrix: require(join(folder, 'vendor/QRCode')),
        M: require(join(folder, 'vendor/QRCode/QRErrorCorrectLevel')).M,
        terminal: require(join(folder, 'lib/main'))
      };
    } catch { /* Windows can always show the connection text. */ }
  }
})();

function number32(n) {
  const out = Buffer.alloc(4);
  out.writeUInt32BE(n);
  return out;
}

function pngChunk(tag, data) {
  const body = Buffer.concat([Buffer.from(tag), data]);
  return Buffer.concat([number32(data.length), body, number32(crc32(body))]);
}

// A grayscale PNG with 4 modules of quiet space. Never include the invite or session in a QR.
function qrPng(text) {
  if (!qr) return '';
  const code = new qr.Matrix(-1, qr.M);
  code.addData(text);
  code.make();
  const scale = 6;
  const size = (code.getModuleCount() + 8) * scale;
  const raw = Buffer.alloc(size * (size + 1), 255);
  for (let y = 0; y < size; y++) {
    const row = y * (size + 1);
    raw[row] = 0;
    for (const [col, black] of (code.modules[Math.floor(y / scale) - 4] || []).entries()) {
      const start = row + 1 + (col + 4) * scale;
      if (black) raw.fill(0, start, start + scale);
    }
  }
  return Buffer.concat([
    Buffer.from('89504e470d0a1a0a', 'hex'),
    pngChunk('IHDR', Buffer.concat([number32(size), number32(size), Buffer.from([8,0,0,0,0])])),
    pngChunk('IDAT', deflateSync(raw)),
    pngChunk('IEND', Buffer.alloc(0))
  ]).toString('base64');
}

function connection(host, port, pin, invite) {
  const format = ip => 'https://' + ip + ':' + port + '#' + pin;
  let ips;
  if (host === '0.0.0.0') {
    // Show physical adapters before Docker/VM/VPN addresses, which are often unreachable by phone.
    const entries = Object.entries(networkInterfaces()).sort(([a],[b]) => {
      const virtual = /Docker|WSL|Tailscale|Virtual|vEthernet|VMware|VPN|ZeroTier|Hyper-V|蓝牙/i;
      return Number(virtual.test(a)) - Number(virtual.test(b));
    });
    ips = entries.flatMap(([,addrs]) => addrs.filter(a => !a.internal && isLan(a.address)).map(a => a.address));
  } else {
    ips = host.startsWith('127.') ? [] : [host];
  }
  const addresses = Array.from(new Set(ips), format);
  return {
    url: format(host === '0.0.0.0' ? '127.0.0.1' : host), invite, addresses,
    qrs: addresses.map(qrPng)
  };
}

function writeConnection(folder, info) {
  const file = join(folder, 'connect.json');
  const tmp = file + '.' + process.pid + '.tmp';
  try {
    writeFileSync(tmp, JSON.stringify(info), { mode: 0o600, flag: 'wx' });
    renameSync(tmp, file);
  } finally { rmSync(tmp, { force: true }); }
}

function showConnection(info) {
  console.log('拾光 Todo · 同步服务已启动。同步时请保持此窗口运行。');
  console.log('电脑连接地址  ' + info.url);
  if (info.invite) console.log('首次注册邀请码  ' + info.invite + '（仅在本机注册时使用）');
  else console.log('已有账号，请在两端使用同一账号登录。');
  if (info.addresses.length) {
    console.log('\n手机和电脑接入同一局域网，在手机上复制含 # 指纹的完整地址。');
    for (const address of info.addresses) console.log('手机连接地址  ' + address);
    if (qr && process.stdout.isTTY) {
      console.log('\n扫码复制上方第一个手机地址，再粘贴到拾光 Todo。');
      qr.terminal.generate(info.addresses[0], { small: true });
    }
  } else {
    console.log('未检测到可用的内网 IPv4 地址。连接 Wi-Fi 后请重启此服务。');
  }
  console.log('\n按 Ctrl+C 停止同步服务。');
}

module.exports = { isLan, connection, writeConnection, showConnection, qrPng };
