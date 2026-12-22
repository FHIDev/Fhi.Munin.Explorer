// Scratch, untracked (8mscz.13): measure «Kolonner» labels against their panel, bare and with candidate CSS.
import { chromium } from 'playwright';
import { launchOptions } from './browser-launch.mjs';
import { states } from './axe-states.mjs';

const [base, out] = process.argv.slice(2);
const widths = [1689, 1440, 1281, 1280, 1024, 843, 320];
const candidates = {
  bare: '',
  wrapAnywhere: '.munin-explorer-list-menu__check { overflow-wrap: anywhere; }',
  rowWidens: `@media (width > 767px) { .munin-explorer-header__actions:has(> .munin-explorer-list-menu > .munin-explorer-list-menu__panel:not([hidden])) {
      justify-content: flex-end; min-width: 16rem; } }`,
};

const measure = () => {
  const panel = document.querySelector('.munin-explorer-list-menu__panel:not([hidden])');
  if (!panel) return { error: 'no open panel' };
  const p = panel.getBoundingClientRect();
  const row = panel.closest('.munin-explorer-header__actions')?.getBoundingClientRect();
  const mount = document.querySelector('.munin-explorer').getBoundingClientRect();
  const button = panel.parentElement.querySelector(':scope > button').getBoundingClientRect();
  const clipped = [];
  const lines = {};
  for (const label of panel.querySelectorAll('.munin-explorer-list-menu__check')) {
    const input = label.querySelector('input');
    const range = document.createRange();
    range.setStartAfter(input);
    range.setEnd(label, label.childNodes.length);
    const rects = [...range.getClientRects()].filter(r => r.width > 0);
    const right = Math.max(...rects.map(r => r.right));
    const text = label.textContent.trim();
    lines[text] = new Set(rects.map(r => Math.round(r.top))).size;
    if (right > p.right - 0.5) clipped.push(`${text} ${Math.round(right - p.right)}px`);
  }
  const r = b => b && `${Math.round(b.left)}..${Math.round(b.right)}`;
  return { panel: r(p), row: r(row), button: r(button), mount: r(mount), clipped, multiLine: Object.entries(lines).filter(([, n]) => n > 1).map(([t, n]) => `${t}:${n}`) };
};

const browser = await chromium.launch(launchOptions());
for (const [name, css] of Object.entries(candidates)) {
  for (const width of widths) {
    const page = await browser.newPage({ viewport: { width, height: 900 } });
    await page.goto(`${base}/kilder`, { waitUntil: 'networkidle' });
    await states['kilder-columns'](page);
    if (css) await page.addStyleTag({ content: css });
    await page.waitForTimeout(400);
    console.log(name, width, JSON.stringify(await page.evaluate(measure)));
    if (width === 1440 || width === 843) {
      const panel = page.locator('.munin-explorer-list-menu__panel:not([hidden])').first();
      await panel.scrollIntoViewIfNeeded();
      // The button and its open panel with a margin, so a reader sees only «Kolonner» and its labels.
      const clip = await page.evaluate(() => {
        const p = document.querySelector('.munin-explorer-list-menu__panel:not([hidden])');
        const b = p.parentElement.querySelector(':scope > button').getBoundingClientRect();
        const r = p.getBoundingClientRect();
        const pad = 32;
        const x = Math.max(0, Math.min(b.left, r.left) - pad * 4);
        const y = Math.max(0, Math.min(b.top, r.top) - pad);
        return { x, y, width: Math.min(innerWidth, Math.max(b.right, r.right) + pad) - x, height: Math.max(b.bottom, r.bottom) + pad - y };
      });
      await page.screenshot({ path: `${out}/probe-${name}-${width}.png`, clip });
    }
    await page.close();
  }
}
await browser.close();
