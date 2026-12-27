'use strict';
// Optional browser test. Provide Playwright and, if needed, set CHROME_PATH.
const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const { join } = require('node:path');
const { readdirSync } = require('node:fs');

async function test(page) {
  const base = 'https://appassets.androidplatform.net/';
  const web = join(__dirname, '../web');
  const assets = new Set(readdirSync(web));
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  await page.route('**/*', route => {
    const url = route.request().url();
    const name = url.slice(base.length);
    if (!url.startsWith(base) || !assets.has(name)) return route.abort();
    return route.fulfill({path:join(web, name)});
  });
  page.setDefaultTimeout(4000);
  await page.clock.setFixedTime(new Date('2026-12-23T09:30:00+08:00'));
  await page.goto(base + 'index.html');
  await page.evaluate(() => SGUI.change(b => {
    for (const [Start,Title] of [[540,'校对'],[555,'学习'],[-1,'步行'],[610,'复盘']]) {
      b.Items.push(SGLogic.entry(b,{Title,Start,Estimate:60}));
    }
  }));
  await page.locator('[data-act=view][data-id="1"]').click();
  await page.waitForTimeout(100);
  const layout = await page.evaluate(() => {
    const rect = sel => document.querySelector(sel).getBoundingClientRect();
    const header = rect('.wk-today header'), now = rect('.wk-today .sg-now'), board = rect('.sg-week');
    const column = rect('.times header');
    return { overflow:document.documentElement.scrollWidth - innerWidth,
      inside:header.left >= column.right && header.right <= board.right + 1,
      sticky:Math.abs(column.top - header.top) < 1 && Math.abs(header.top - board.top) < 1,
      red: Math.abs(now.top - (header.bottom + board.bottom)/2) < 2 };
  });
  assert.deepEqual(layout,{overflow:0, inside:true, sticky:true, red:true});
  await page.locator('.wk-today .sg-slot').first().tap();
  assert.match(await page.locator('#sheetBody').innerText(),/校对/);
  await page.locator('#close').tap();
  const blank = await page.locator('.wk-today .wk-add').boundingBox();
  const tap = async y => page.touchscreen.tap(blank.x + blank.width / 2, blank.y + y);
  await tap(508);
  assert.equal(await page.locator('[name=Start]').inputValue(),'08:30');
  await page.locator('#close').tap();
  await page.locator('[data-act=wk-mode]').tap();
  await page.locator('.wk-today .sg-slot').first().tap();
  await tap(505);
  assert.equal(await page.evaluate(() => SGUI.book().Items[0].Start),510);
  await page.locator('.wk-today [data-act=wk-all]').tap();
  assert.match(await page.locator('#sheetBody').innerText(),/步行/);
  await page.locator('#close').tap();
  await page.locator('.wk-today [data-act=wk-day]').tap();
  assert.equal(await page.locator('.sg-week').count(),0);
  assert.deepEqual(errors, []);
}

(async () => {
  const browser = await chromium.launch({headless:true, executablePath:process.env.CHROME_PATH});
  try {
    for (const width of [320,390,600]) {
      const page = await browser.newPage({viewport:{width,height:800}, hasTouch:true,
        isMobile:true, locale:'zh-CN', timezoneId:'Asia/Shanghai'});
      await test(page);
      await page.close();
      console.log('Week touch UI passed at ' + width + ' px');
    }
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
