// Run with Playwright and Chromium after pushing the commit to GitHub.
const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const { execFileSync } = require('node:child_process');
const fs = require('node:fs');

const ref = execFileSync('git', ['rev-parse', 'HEAD'], { encoding: 'utf8' }).trim();
const repo = 'https://github.com/' + (process.env.GITHUB_REPOSITORY || 'gonglei007/GGFramework-Demo');
const version = fs.readFileSync('unity_project/ProjectSettings/ProjectVersion.txt', 'utf8')
  .match(/^m_EditorVersion: (\S+)/m)[1];
const core = require('../unity_project/Packages/manifest.json').dependencies['com.gonglei.ggframework.core'].split('#')[1];
const nav = [['运行', '快速开始'], ['模块', '体验模块'], ['实拍', '功能截图'], ['验收', '验证记录'], ['源码', '项目导航']];
const shots = ['lobby', 'released', 'rollback', 'reconnect', 'effect'];

async function audit(page, url) {
  await page.goto(url, { waitUntil: 'domcontentloaded' });
  const article = page.getByRole('article');
  const heading = name => article.getByRole('heading', { name, exact: true });
  const link = name => article.getByRole('link', { name, exact: true });
  await heading('GGFramework-Demo').waitFor({ timeout: 45000 });
  const body = await article.innerText();
  const recovery = await link('弱网与恢复对照').getAttribute('href');
  assert.ok(decodeURIComponent(recovery).endsWith('/documents/cross-module-regression.md#弱网与恢复对照'));
  const boot = await link('启动失败后，旧请求还能进大厅吗').getAttribute('href');
  assert.ok(decodeURIComponent(boot).endsWith('/documents/player-boot.md'));
  const bootGuide = fs.readFileSync('documents/player-boot.md', 'utf8');
  assert.ok(bootGuide.includes('## 复现') && bootGuide.includes('tools/ci/boot.py'));
  const candidate = await link('图没变，换了来源还要重审吗').getAttribute('href');
  assert.ok(decodeURIComponent(candidate).endsWith('/documents/editor-candidate.md'));
  const review = fs.readFileSync('documents/editor-candidate.md', 'utf8');
  assert.ok(review.includes('## 复现') && review.includes('tools/ci/candidate_probe.py'));
  const delivery = await link('改一张共享贴图，哪些预制体需要重验').getAttribute('href');
  assert.ok(decodeURIComponent(delivery).endsWith('/documents/editor-delivery.md'));
  const instructions = fs.readFileSync('documents/editor-delivery.md', 'utf8');
  assert.ok(instructions.includes('## 复现') && instructions.includes('tools/ci/delivery_probe.py'));
  const guide = fs.readFileSync('documents/cross-module-regression.md', 'utf8');
  assert.ok(guide.includes('## 弱网与恢复对照') && guide.includes('https://github.com/gonglei007/GameDevMind/blob/main/docs/工程专题/多人游戏弱网、预测与状态恢复.md'));
  const controls = await link('五组失败对照').getAttribute('href');
  assert.ok(decodeURIComponent(controls).endsWith('/documents/cross-module-regression.md#先证明错误能被发现'));
  assert.ok(guide.includes('## 先证明错误能被发现') && guide.includes('https://github.com/gonglei007/GameDevMind/blob/main/docs/工程专题/失败案例与反向验证.md'));
  const settlement = await link('结算结果未知时').getAttribute('href');
  assert.ok(decodeURIComponent(settlement).endsWith('/documents/cross-module-regression.md#结算结果未知时'));
  assert.ok(guide.includes('## 结算结果未知时') && guide.includes('https://github.com/gonglei007/GameDevMind/blob/main/docs/工程专题/服务端多进程与故障恢复实测.md'));
  const journey = await link('从登录到连续重玩').getAttribute('href');
  assert.ok(decodeURIComponent(journey).endsWith('/documents/cross-module-regression.md#从登录到连续重玩'));
  assert.ok(guide.includes('## 从登录到连续重玩') && guide.includes('https://github.com/gonglei007/GameDevMind/blob/main/docs/工程专题/GGFramework完整业务流程与真机验证.md'));
  const stages = require('../ci/unity-regression.json').stages;
  for (const id of ['editor-startup', 'player-startup']) {
    const checks = stages.find(s => s.name === id).reports[0].required;
    assert.equal(checks.filter(s => s.startsWith('Journey ')).length, 8);
    assert.ok(guide.includes('各要求 ' + checks.length + ' 条完整启动断言'));
    for (const prefix of ['Online recovery uses a snapshot', 'Recovery faults One live push',
      'Recovery faults Payment 401 and 503 each reach the server once without refresh or replay']) {
      const witness = checks.find(text => text.startsWith(prefix));
      assert.ok(witness && guide.includes(witness), id + ' missing ' + prefix);
    }
  }
  let offset = 0;
  for (const text of ['Unity ' + version, 'Core ' + core, 'git clone https://github.com/gonglei007/GGFramework-Demo.git',
    'GGFramework-Demo/unity_project', 'Play Showcase', 'Start offline · activate v2',
    '加载 / 获取引用', '释放一个引用', '1 → 2 → 1 → 0']) {
    const index = body.indexOf(text, offset);
    assert.ok(index >= 0, 'Missing or out of order: ' + text);
    offset = index + text.length;
  }
  for (const text of ['资源预算 / 队列', 'GGClient 的运行、切场与恢复', '渲染 / 特效', 'e2a7586', '6000.3.13f1']) {
    assert.ok(body.includes(text), 'Missing ' + text);
  }
  // Source integrations use a full commit until the next release. Never accept a branch.
  const lock = require('../unity_project/Packages/packages-lock.json').dependencies;
  const deps = require('../unity_project/Packages/manifest.json').dependencies;
  for (const pkg of ['gghotupdate', 'gghotupdate.editor', 'gghotupdate.tolua']) {
    const pin = deps['com.gonglei.ggframework.' + pkg].split('#')[1];
    const entry = lock['com.gonglei.ggframework.' + pkg];
    assert.equal(entry.version, deps['com.gonglei.ggframework.' + pkg]);
    assert.equal(entry.hash, lock['com.gonglei.ggframework.gghotupdate'].hash);
    if (/^[a-f0-9]{40}$/.test(pin)) {
      assert.equal(entry.hash, pin);
      const commit = 'https://github.com/gonglei007/GGFramework-GGResource/commit/' + pin;
      assert.ok(await article.locator('a[href="' + commit + '"]').count(), 'Missing source link: ' + pin);
      continue;
    }
    assert.match(pin, /^hotupdate(?:-editor|-tolua)?-v[0-9]/);
    const href = 'https://github.com/gonglei007/GGFramework-GGResource/releases/tag/' + pin;
    assert.ok(await article.locator('a[href="' + href + '"]').count(), 'Missing release link: ' + pin);
  }
  const lobby = article.locator('details').filter({ hasText: '旧版开发者大厅实拍' });
  if (!await lobby.evaluate(el => el.open)) await lobby.locator('summary').click();
  const gallery = article.locator('img[src*="/demo-6000.7/"]');
  assert.equal(await gallery.count(), shots.length);
  for (const file of shots) {
    const img = gallery.and(article.locator('img[src*="/' + file + '.png"]'));
    await img.scrollIntoViewIfNeeded();
    await page.waitForFunction(el => el.complete && el.naturalWidth > 0, await img.elementHandle());
    assert.ok(await img.evaluate(el => el.alt && el.naturalWidth >= 1200 && el.naturalHeight >= 720), file);
  }
  for (const name of ['Core', 'GGResource', 'GGNetwork', 'GGUI', 'GGUser', 'GGRendering', 'GGAudio', 'GGClient']) {
    const dest = new URL(await link(name).getAttribute('href'), repo);
    assert.equal(dest.origin + dest.pathname, 'https://github.com/gonglei007/GGFramework-' + name);
    assert.ok(dest.hash);
  }
  for (const [name, path] of [['GGFramework-Docs', 'GGFramework-Docs#readme'], ['GameDevMind', 'GameDevMind#readme'],
    ['六篇实践导读', 'GameDevMind/blob/main/docs/工程实践/GGFramework.md']]) {
    assert.equal(decodeURIComponent(await link(name).getAttribute('href')), 'https://github.com/gonglei007/' + path);
  }
  const history = article.locator('details').filter({ hasText: '历史验证与旧版截图' });
  for (const [width, height] of [[1440, 900], [390, 844], [320, 740]]) {
    await page.setViewportSize({ width, height });
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
    assert.ok(await gallery.evaluateAll(images => images.every(img => {
      const r = img.getBoundingClientRect();
      return r.width > 0 && r.left >= 0 && r.right <= innerWidth;
    })));
    for (const [name, section] of nav) {
      assert.ok(await link(name).evaluate(a => {
        const rects = a.getClientRects();
        return rects.length === 1 && rects[0].left >= 0 && rects[0].right <= innerWidth;
      }), name + ' split or clipped at ' + width + 'px');
      await link(name).click();
      await page.waitForFunction(el => {
        const r = el.getBoundingClientRect();
        return r.top >= 0 && r.bottom <= innerHeight;
      }, await heading(section).elementHandle());
      assert.equal(decodeURIComponent(new URL(page.url()).hash), '#' + section);
    }
    for (const open of [true, false]) {
      await history.locator('summary').click();
      assert.equal(await history.evaluate(el => el.open), open);
      assert.equal(await link('运行证据').isVisible(), open);
    }
    console.log(url, width, 'OK');
  }
  await link('GGFramework-Docs').click();
  await heading('GGFramework').waitFor();
  await page.goto(url, { waitUntil: 'domcontentloaded' });
  await link('六篇实践导读').click();
  await heading('从知识点到 Unity 工程：GGFramework 实践导读').waitFor();
}

(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    await audit(page, repo + '/blob/' + ref + '/README.md');
    if (process.env.GITHUB_EVENT_NAME === 'push') await audit(page, repo + '#readme');
  } finally {
    await browser.close();
  }
})().catch(error => { console.error(error); process.exitCode = 1; });
