// node --test scripts/test-list-picker-sheet-name.heldout.mjs: the list picker's panel, as a phone's sheet, is still
// named by the picker's label, not by the shown list's name (Fhi.Metadata-9huq2.52). Needs PLAYWRIGHT_BROWSERS_PATH.
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { test } from 'node:test';
import { chromium } from 'playwright';
import { launchOptions } from './browser-launch.mjs';

const MODULE = new URL('../src/Fhi.Munin.Explorer/wwwroot/explorer-interop.js', import.meta.url);

test('a list picker panel shown as a sheet is named «Velg liste»', async () => {
  const source = await readFile(MODULE, 'utf8');
  // A browser that will not start says nothing about the module: the gate reads «TOOLING:» as its own failure.
  const browser = await chromium.launch(launchOptions()).catch(error => { throw new Error(`TOOLING: could not start a browser: ${error.message}`); });
  try {
    const page = await browser.newPage({ viewport: { width: 375, height: 700 } });
    await page.setContent(`<!doctype html><body>
      <div class="munin-explorer-list-picker" id="p-root">
        <span id="p-label">Velg liste</span>
        <button class="munin-explorer-list-picker__button" type="button" id="p-button" aria-haspopup="dialog"
                aria-expanded="true" aria-controls="p-panel" aria-labelledby="p-label p-button"><span>Astma, barn <span>(12 variabler)</span></span></button>
      </div></body>`);
    await page.addScriptTag({ type: 'module', content: `${source}\nwatchFolds();\nwindow.__watching = true;` });
    await page.waitForFunction(() => window.__watching === true);

    await page.evaluate(() => {
      const panel = document.createElement('div');
      panel.className = 'munin-explorer-list-picker__panel';
      panel.setAttribute('role', 'dialog');
      panel.id = 'p-panel';
      panel.setAttribute('aria-labelledby', 'p-label');
      panel.tabIndex = -1;
      panel.innerHTML = '<div class="munin-explorer-list-picker__sheet-head" hidden style="display: none"><button type="button" aria-label="Lukk">x</button></div>'
        + '<label>Søk <input type="search" role="combobox"></label>';
      document.getElementById('p-root').appendChild(panel);
    });
    await page.waitForTimeout(300);

    const opened = await page.evaluate(() => {
      const panel = document.getElementById('p-panel');
      return panel.matches(':popover-open') || panel.classList.contains('munin-explorer-list-picker__panel--sheet');
    });
    assert.ok(opened, 'setup: the panel never became a sheet at 375px, so the name was not measured');

    const name = await page.evaluate(() => {
      const panel = document.getElementById('p-panel');
      const ids = panel.getAttribute('aria-labelledby');
      return ids ? ids.split(/\s+/).map(id => document.getElementById(id)?.textContent.trim()).join(' ') : panel.getAttribute('aria-label');
    });
    assert.equal(name, 'Velg liste');
    // The same name as a screen reader computes it.
    const dialog = page.getByRole('dialog', { name: 'Velg liste', exact: true });
    assert.equal(await dialog.count(), 1, 'no dialog is named «Velg liste»');
  } finally {
    await browser.close();
  }
});
