// Test-only driver. Read the result of the actual wasm program in headless Chrome.
const { chromium } = require('playwright-core');
(async () => {
  const browser = await chromium.launch({ executablePath: process.env.CHROME_BIN, args: ['--no-sandbox'] });
  try {
    const page = await browser.newPage();
    let identified = false;
    page.on('console', msg => {
      console.log(msg.text());
      if (msg.text().includes('package-smoke: image/gif')) identified = true;
    });
    page.on('response', r => { if (r.status() >= 400) console.error(r.status(), r.url()); });
    page.on('pageerror', console.error);
    await page.goto(process.argv[2]);
    await page.waitForFunction(() => {
      const out = document.querySelector('#result');
      return out && out.textContent !== 'starting';
    }, null, { timeout: 60000 });
    const status = await page.locator('#result').textContent();
    if (status !== 'exit 0' || !identified) throw new Error(`Browser identification failed: ${status}, output seen: ${identified}`);
  } finally { await browser.close(); }
})().catch(e => { console.error(e); process.exitCode = 1; });
