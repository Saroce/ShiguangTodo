'use strict';
// Headless mobile UI + Android's Java HTTPS implementation + a disposable SQLite service.
const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const { randomBytes } = require('node:crypto');
const { once } = require('node:events');
const fs = require('node:fs');
const { tmpdir } = require('node:os');
const { dirname, join } = require('node:path');
const { execFileSync } = require('node:child_process');
const { createService } = require('../../sync-server/server.js');
const { createAndroidClient } = require('../android/tests/client.js');
require('../web/logic.js');
const L = globalThis.SGLogic;
async function check(service, https, page) {
  const errors = [], host = 'https://appassets.androidplatform.net/';
  const web = join(__dirname, '../web');
  const address = 'https://127.0.0.1:' + service.server.address().port + '#' + service.pin;
  const user = { username:'ui_test', password:randomBytes(16).toString('hex') };
  const registered = await https.send({ address, action:'register', body:{ ...user,invite:service.invite } });
  assert.equal(registered.status, 200);
  const push = async (base, local) => {
    const r = await https.send({address,action:'sync',token:registered.body.token,body:{base,local}});
    assert.equal(r.status,200); return r.body.book;
  };
  const b = L.newBook();
  b.Items.push(L.entry(b,{ Title:'设计评审',Start:540,Estimate:45 }));
  let peer = await push(null,b);
  let offline=false,hold=false,release,probes=0;
  page.on('pageerror', e=>errors.push(e.message));
  page.on('dialog', d=>d.accept());
  await page.route('**/*', r=>{
    const url=r.request().url(), name=url.slice(host.length);
    if(!url.startsWith(host) || !fs.readdirSync(web).includes(name)) return r.abort();
    return r.fulfill({path:join(web,name),headers:{'Content-Security-Policy':
      "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; form-action 'none'; base-uri 'none'"}});
  });
  await page.exposeFunction('callJava', async (url,pin,path,token,body)=>{
    if(offline)return [0,'无法连接电脑'];
    assert.equal(url+'#'+pin,address.replace('127.0.0.1','192.168.44.20'));
    if(JSON.parse(body).probe) probes++;
    const result=await https.send({address,action:path.slice(4),token,body:JSON.parse(body)});
    if(hold) await new Promise(ok=>{release=ok;});
    return [result.status,JSON.stringify(result.body)];
  });
  await page.addInitScript(()=>{
    window.Android={
      readData(){return localStorage.getItem('data')||'';},
      writeData(s){if(window.failSave)return false;localStorage.setItem('data',s);return true;},
      schedule(s){window.alarms=JSON.parse(s);return true;},
      exportText(name,text){window.backup=JSON.parse(text);},
      request(id,...args){callJava(...args).then(result=>window.mobileResponse(id,...result));}
    };
  });
  page.setDefaultTimeout(6000);
  await page.goto(host+'index.html');
  const click=act=>page.locator('[data-act="'+act+'"]').first().click();
  const wait=()=>page.waitForFunction(()=>!SGSync.busy());
  const data=()=>page.evaluate(()=>SGUI.book());
  const shot=async name=>{
    await page.waitForTimeout(245);
    if(process.env.SG_SHOTS) {
      fs.mkdirSync(process.env.SG_SHOTS,{recursive:true});
      await page.screenshot({path:join(process.env.SG_SHOTS,name+'.png')});
    }
    assert.ok(await page.evaluate(()=>document.body.scrollWidth<=innerWidth),name);
  };
  await shot('empty');
  await page.fill('#quick','练习发声');await click('quick');
  await click('sync-open');
  await page.fill('#sg-url',address.replace('127.0.0.1','192.168.44.20'));
  await page.fill('#sg-user',user.username);
  await page.fill('#sg-password',user.password);
  await click('sync-login');await wait();
  assert.equal((await data()).Items.length,2,await page.locator('#sync-state').innerText());
  await click('sync-auto');await click('sync-auto');
  await page.evaluate(()=>SGSync.tick());await wait();
  assert.equal(probes,1);
  await click('sync-auto');await click('close');
  peer=await push(peer,peer);
  assert.equal(peer.Items.length,2);
  await page.evaluate(()=>{
    SGUI.change(b=>{
      const e=b.Items.find(e=>e.Title==='练习发声');e.Start=900;e.Cat=b.Categories[1].Id;
      e.Steps=[{Title:'热身',Done:true},{Title:'练习',Done:false}];SGLogic.focus(b,e);
      const walk=SGLogic.entry(b,{Title:'沿河散步',Start:1140,Estimate:40,Cat:b.Categories[2].Id});
      b.Items.push(walk);SGLogic.status(b,walk,2);
      b.Habits.push({Id:SGLogic.id(),Title:'晨读',Since:SGLogic.add(SGLogic.day(),-10),Weekdays:127,WeeklyGoal:0,Days:[SGLogic.day()]});
    });
  });
  await page.reload();
  await shot('day');
  await click('arrange');
  await page.locator('[data-act=shift][data-dir="1"]').first().click();
  assert.equal((await data()).Items.find(e=>e.Title==='设计评审').Order,2);
  await click('close');
  for(const [name,index] of [['week',1],['month',2],['day-again',0]]){
    await page.locator('[data-act="view"]').nth(index).click();await shot(name);
  }
  for(const p of ['list','habits','stats','settings']){
    await page.locator('[data-page="'+p+'"]').click();await shot(p);
  }
  await click('backup');
  assert.deepEqual(await page.evaluate(()=>Object.keys(backup)),['version','book']);
  await click('categories');await page.locator('[data-act=cat-edit]').last().click();
  await page.fill('#cat-name','运动');await click('cat-save');await click('close');
  await click('rhythm');await page.fill('#Focus','32');await click('rhythm-save');
  assert.equal((await data()).Rhythm.Focus,32);
  await click('theme');await page.locator('[data-id=dark]').click();
  await page.setViewportSize({width:320,height:690});
  await page.locator('[data-page=plan]').click();await shot('dark');
  await page.evaluate(()=>{window.failSave=true;});
  await page.fill('#quick','本条模拟写入失败');await click('quick');
  assert.equal((await data()).Items.length,3);
  await page.evaluate(()=>{window.failSave=false;SGPlanner.clearDraft();});
  offline=true;await click('sync-open');await click('sync-now');await wait();
  assert.match(await page.locator('#sync-state').innerText(),/无法连接/);
  offline=false;
  const changed=structuredClone(peer);
  changed.Items[0].Title='评审 · 电脑版';
  peer=await push(peer,changed);
  await page.evaluate(()=>SGUI.change(b=>{b.Items.find(e=>e.Title==='设计评审').Title='评审 · 手机版';}));
  await click('sync-now');await wait();
  await page.waitForSelector('#resolve');await shot('conflict');
  await page.locator('[name=choice-0][value=local]').check();
  await click('sync-resolve');await wait();
  peer=await push(peer,peer);
  assert.deepEqual(await data(),peer);
  assert.ok(peer.Items.some(e=>e.Title==='评审 · 手机版'));
  assert.equal(peer.Categories.length,4);
  assert.equal(peer.Habits.length,1);
  console.log('PASS  Login, offline retry, conflict selection, backup, layout and local save failure');
  hold=true;
  await page.evaluate(()=>SGUI.change(b=>b.Items.push(SGLogic.entry(b,{Title:'在途删除'}))));
  await click('sync-now');
  for(let i=0;i<100&&!release;i++)await page.waitForTimeout(40);
  assert.ok(release);
  await page.evaluate(()=>SGUI.change(b=>{b.Items=b.Items.filter(e=>e.Title!=='在途删除');}));
  hold=false;release();await wait();await click('sync-now');await wait();
  peer=await push(peer,peer);
  assert.equal(peer.Items.length,3);assert.deepEqual(await data(),peer);
  const later=structuredClone(peer);
  later.Items[0].Note='服务器新增的内容';
  peer=await push(peer,later);
  await click('sync-auto');await page.evaluate(()=>SGSync.tick());await wait();
  assert.equal(probes,2);assert.deepEqual(await data(),peer);
  await click('sync-auto');
  await click('sync-logout');await wait();
  await page.waitForFunction(()=>!SGUI.state().account.token);
  await page.reload();
  assert.deepEqual(await data(),peer);
  assert.deepEqual(errors,[]);
  console.log('PASS  Concurrent local change, logout and persisted restart');
}
async function main(){
  const dir=fs.realpathSync(tmpdir()),folder=fs.mkdtempSync(join(dir,'sg-ui-'));
  const env={...process.env};delete env.SG_KEY;delete env.SG_CERT;
  let service,java,browser;
  try{
    execFileSync('powershell.exe',['-NoProfile','-ExecutionPolicy','Bypass','-File',
      join(__dirname,'../../sync-server/start.ps1'),'-InitOnly','-DataDir',folder],{windowsHide:true,env});
    const pem=fs.readFileSync(join(folder,'local.pem'));
    service=createService({folder,key:pem,cert:pem});
    service.server.listen(0,'127.0.0.1');await once(service.server,'listening');
    java=await createAndroidClient(folder);
    browser=await chromium.launch({headless:true,executablePath:process.env.CHROME_PATH});
    const page=await browser.newPage({viewport:{width:390,height:844},isMobile:true,hasTouch:true,locale:'zh-CN'});
    await check(service,java,page);
  }finally{
    if(browser)await browser.close();
    if(java)await java.close();
    if(service)await new Promise(resolve=>service.server.close(resolve));
    assert.equal(dirname(fs.realpathSync(folder)),dir);
    fs.rmSync(folder,{recursive:true,force:true,maxRetries:3});
  }
}
main().catch(error=>{console.error(error);process.exitCode=1;});
