'use strict';
// Run with Playwright and Chromium: node mobile/tests/tasks-ui.js
// Set CHROME_PATH to use a locally installed Chrome executable.
const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const { join } = require('node:path');
const { readdirSync } = require('node:fs');

async function run(page) {
  const base = 'https://appassets.androidplatform.net/';
  const web = join(__dirname, '../web');
  const assets = new Set(readdirSync(web));
  const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  page.on('dialog', async d => {
    if (d.type() === 'prompt') return d.accept('专注');
    if (d.message().startsWith('按识别结果')) return d.dismiss();
    if (d.type() !== 'confirm') errors.push('Unexpected dialog: ' + d.message());
    await d.accept();
  });
  // Load the same scripts and styles as the APK. No real connections, account or user data.
  await page.route('**/*', route => {
    const url = route.request().url();
    const name = url.slice(base.length);
    if (!url.startsWith(base) || !assets.has(name)) return route.abort();
    return route.fulfill({path:join(web, name)});
  });
  page.setDefaultTimeout(5000);
  await page.clock.setFixedTime(new Date('2026-03-24T09:00:00+08:00'));
  await page.goto(base + 'index.html');

  const first = sel => page.locator(sel).first();
  const click = name => first('[data-act="tasks-' + name + '"]').click();
  const field = name => first('#sheetBody [name=' + name + ']');
  const fill = (name, value) => field(name).fill(value);
  const tab = name => first('[data-act=tasks-tab][data-id="' + name + '"]').click();
  const get = () => page.evaluate(() => SGUI.book());
  const one = async () => (await get()).Items[0];
  const detail = async () => first('.sg-card .body[data-id="' + (await one()).Id + '"]').click();
  async function checkLayout(name) {
    const ok = await page.evaluate(() => [document.documentElement, document.getElementById('sheetBody')]
      .every(el => el.scrollWidth <= el.clientWidth));
    assert(ok, name + ' has horizontal overflow');
    if (process.env.SG_TASK_SCREENSHOTS) {
      await page.screenshot({path:join(process.env.SG_TASK_SCREENSHOTS, name + '.png'), animations:'disabled'});
    }
  }

  await first('[data-page=list]').click();
  await click('new');
  await fill('Title', '明天下午三点 阅读 30 分钟');
  await click('parse');
  assert.equal(await field('Title').inputValue(), '阅读');
  assert.equal(await field('Start').inputValue(), '15:00');
  await click('parse');
  assert.equal(await field('Title').inputValue(), '明天下午三点 阅读 30 分钟');
  await click('parse');
  await fill('DueDay', '2026-04-02');
  await first('[data-act=tasks-clear-field][data-id=DueDay]').click();
  assert.equal(await field('DueDay').inputValue(), '');
  await fill('Tags', '阅读 #名著');
  await field('Priority').check();
  await first('#tk-edit .tk-details summary').click();
  await click('add-step');
  await first('#tk-steps input[type=text]').fill('章节一');
  await checkLayout('editor');
  await page.locator('#tk-edit .tk-details summary').last().click();
  await field('Remind').selectOption('10');
  await field('Repeat').selectOption('1');
  await field('Template').check();
  const note = '读完第一章 <script>alert(1)</script>';
  await fill('Note', note);
  await click('save');
  let b = await get();
  assert.equal(b.Items.length, 29);
  assert.equal(b.Templates.length, 1);
  assert.equal(b.Items[0].Start, 900);
  assert.equal(b.Items[0].Remind, 10);
  await checkLayout('list');
  await detail();
  assert.equal(await first('.tk-note').innerText(), note);
  await first('[data-tk-step]').check();
  assert.equal((await one()).Steps[0].Done, true);
  await click('focus');
  assert.equal((await one()).FocusDay, '2026-03-24');
  await checkLayout('detail');

  await page.evaluate(() => SGUI.change(b => { b.TimerMode = 2; }));
  await click('pomo');
  assert((await one()).Pomodoro);
  await checkLayout('timer');
  async function advance(time) {
    await page.clock.setFixedTime(new Date('2026-03-24T' + time + '+08:00'));
    await page.evaluate(() => SGTasks.tick());
  }
  await advance('09:25:05');
  await click('skip');
  assert.equal((await one()).Pomodoro.Skips.length, 1);
  await advance('09:30:35');
  await click('extend');
  assert((await one()).ExtraSeconds > 0);
  await click('done');
  assert.equal((await one()).Seconds['2026-03-24'], 1830);

  await detail();
  await click('child');
  await fill('Title', '小任务');
  await click('save');
  b = await get();
  assert.equal(b.Items[29].ParentId, b.Items[0].Id);
  await click('unlink');
  assert.equal((await get()).Items[29].ParentId, null);
  await click('link');
  await fill('Query', '小任务');
  await click('attach');
  assert.equal((await get()).Items[29].ParentId, b.Items[0].Id);
  await click('edit');
  await fill('Title', '阅读 2');
  await field('Series').check();
  await click('save');
  assert.equal((await get()).Items[3].Title, '阅读 2');
  await detail();
  await field('DeleteSeries').check();
  await click('delete');
  assert.equal((await get()).Trash.length, 29);
  await tab('trash');
  await click('restore-group');
  assert.equal((await get()).Trash.length, 0);
  await tab('templates');
  await click('use');
  await click('save');
  assert.equal((await get()).Items[30].Steps[0].Done, false);

  await tab('inbox');
  for (const title of ['输入测试', '输入测试 2']) {
    await first('#tk-inbox').fill(title);
    await click('capture');
  }
  await click('batch');
  await click('select-all');
  await field('Cat').selectOption({index:2});
  await checkLayout('batch');
  await click('batch-day');
  b = await get();
  assert(!b.Items.some(e => e.Inbox));
  assert.equal(b.Items[31].Cat, b.Categories[1].Id);
  await tab('all');
  await click('filter');
  await fill('Name', '智能阅读');
  await fill('Tags', '名著');
  await checkLayout('filter');
  await click('save-smart');
  assert.equal((await get()).SmartLists.length, 1);
  await click('tags');
  await click('rename');
  assert((await get()).Items.some(t => t.Tags.includes('专注')));
  await first('#close').click();
  await click('smart');
  await click('open-smart');
  await click('smart');
  await click('edit-smart');
  await click('delete-smart');
  assert.equal((await get()).SmartLists.length, 0);
  await first('#close').click();

  await page.setViewportSize({width:320, height:640});
  await page.evaluate(() => { SGUI.config({theme:'dark'}); SGUI.render(); });
  await checkLayout('narrow-list');
  await click('new');
  await checkLayout('narrow-edit');
  await field('Inbox').check();
  await fill('Title', '测试收件箱');
  await click('save');
  await page.reload();
  assert((await get()).Items.some(t => t.Inbox && t.Title === '测试收件箱'));

  await first('#quick').fill('明天 9点 晨读 15分钟');
  await first('[data-act=quick]').click();
  await click('parse');
  await click('save');
  assert.equal(await first('#quick').inputValue(), '');
  assert.equal(await page.evaluate(() => SGUI.selected()), '2026-03-25');
  assert.deepEqual(errors, []);
}

(async () => {
  const browser = await chromium.launch({headless:true, executablePath:process.env.CHROME_PATH});
  try {
    const page = await browser.newPage({viewport:{width:375, height:770}, hasTouch:true,
      isMobile:true, locale:'zh-CN', timezoneId:'Asia/Shanghai'});
    await run(page);
    console.log('Mobile task UI checks passed.');
  } finally {
    await browser.close();
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
