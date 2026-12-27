'use strict';
// node mobile/tests/managed-e2e.js [path/to/packaged.exe]
// Test the standalone Windows binary without opening its UI or using the user's profile.
const assert = require('node:assert/strict');
const { copyFileSync, mkdirSync, mkdtempSync, realpathSync, rmSync } = require('node:fs');
const { dirname, join } = require('node:path');
const { execFileSync } = require('node:child_process');

// Some Windows sandbox TEMP paths include "#", which .NET Framework interprets
// as a URI fragment when loading an assembly. Use the project's local build dir.
const bin = join(__dirname, '../../bin');
mkdirSync(bin, { recursive:true });
const root = realpathSync(bin);
const work = mkdtempSync(join(root, 'SG-managed-'));
const app = join(work, '拾光 Todo.exe');
const harness = join(work, 'managed-test.exe');
const fx = join(process.env.SystemRoot, 'Microsoft.NET/Framework64/v4.0.30319');
const env = { ...process.env };
delete env.SG_CERT;
delete env.SG_KEY;
const opts = { cwd:work, windowsHide:true, stdio:'inherit', env, timeout:90000 };
try {
  if (process.argv[2]) copyFileSync(process.argv[2], app);
  else execFileSync('powershell.exe', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File',
    join(__dirname, '../../build.ps1'), '-Output', app], opts);
  execFileSync(join(fx, 'csc.exe'), ['/nologo', '/codepage:65001', '/platform:x64', '/target:exe',
    '/out:' + harness, '/r:' + join(fx, 'System.Web.Extensions.dll'), join(__dirname, 'managed-e2e.cs')], opts);
  execFileSync(harness, [app], opts);
} finally {
  assert.equal(dirname(realpathSync(work)), root);
  rmSync(work, { recursive:true, force:true, maxRetries:8, retryDelay:150 });
}
