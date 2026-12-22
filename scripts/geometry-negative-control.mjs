// Breaks the hostile host on purpose and insists the matching geometry assertion says so: one that
// has quietly stopped measuring anything reports success forever. Each case measures twice at one
// width - unbroken, where it must hold, and broken, where it must not. (Fhi.Metadata-fih3y)
//
// Usage:  node geometry-negative-control.mjs <base-url>
// GEOMETRY_CONTROL_AUTOFIT=off runs the cases marked `autofit: 'off'` or `'both'`, on a host with AutofitColumns off.
// `planted`: the defect is put in before the state runs, on a page of its own, so what the state does (a focus that
// scrolls) happens to the broken page too. (Fhi.Metadata-8mscz.8)
// `says`: text the finding must hold, for an assertion with several legs; the left and right edge of one pin share theirs.
// Exits 1 when an assertion stayed quiet, 2 when it could not run. Called by
// check-hostile-host.sh, which owns starting the host.
import { chromium } from 'playwright';

import { launchOptions } from './browser-launch.mjs';
import { states } from './axe-states.mjs';
import { assertions, selectors } from './geometry-assertions.mjs';
import { installUnhiddenOnPurpose } from './hidden-on-purpose.mjs';
import { scrollPast, scrollToTop } from './reader-scroll.mjs';

const base = process.argv[2];
const settleMs = Number(process.env.ACCESSIBILITY_SETTLE_MS ?? 4000);

if (!base) {
  console.error('usage: node geometry-negative-control.mjs <base-url>');
  process.exit(2);
}

const css = content => page => page.addStyleTag({ content });

// Deletes every @media block of the page's own stylesheets that holds `selector`: the Stiler rule
// going missing, rather than a stand-in written to look like its absence.
const dropMediaRules = selector => page => page.evaluate(sel => {
  for (const sheet of document.styleSheets) {
    let rules;
    try { rules = sheet.cssRules; } catch { continue; } // cross-origin: not ours to break
    for (let i = rules.length - 1; i >= 0; i--) {
      if (rules[i] instanceof CSSMediaRule && rules[i].cssText.includes(sel)) sheet.deleteRule(i);
    }
  }
}, selector);

// The two defects the shared-name pin exists for, planted on both layouts (Fhi.Metadata-l9l2n.161, Fhi.Metadata-8mscz.3).
const noMinWidthZero = page => page.evaluate(() => document.querySelectorAll('[role=rowheader] button > span[style]')
  .forEach(span => { span.style.minWidth = 'auto'; }));
const codeOnOneLine = css(`.munin-explorer-dataitem-main__name .munin-explorer-list-code
                           { white-space: nowrap !important; overflow-wrap: normal !important; }`);

const noBreak = css(`.munin-explorer-page__fields dd, .munin-explorer-meta__grid dd,
                     .munin-explorer-page__facts dt, .munin-explorer-whole__code
                     { overflow-wrap: normal !important; }`);

// `setup` runs before the unbroken measurement and stays for the broken one, so a case can build
// the arrangement it needs — a table too wide for its box — and then break only the one thing
// under test.
const cases = [
  {
    assertion: 'saved-list menu controls receive pointer input',
    defect: 'the closed column picker raised to the open action menu layer (ADO 122180)',
    path: '/', state: 'list-actions-menu', width: 1440,
    // Laid over the open panel, one layer above it: since Stiler PR 40240 stacks the row the two no
    // longer overlap where they stand. Absolute, so it scrolls with the panel; a block, because from
    // 480px Stiler 40315 makes the menu `display: contents`, which has no box to place.
    apply: page => page.evaluate(() => {
      const picker = document.querySelector('.munin-explorer-header .munin-explorer-list-menu:has(> [id^="munin-explorer-columns-toggle-"])');
      Object.assign(picker.style, { display: 'block', position: 'absolute' });
      const origin = (picker.offsetParent ?? document.body).getBoundingClientRect();
      const open = document.querySelector('.munin-explorer-list-menu__panel:not([hidden])');
      const panel = open.getBoundingClientRect();
      Object.assign(picker.style, {
        left: `${panel.left - origin.left}px`, top: `${panel.top - origin.top}px`,
        width: `${panel.width}px`, height: `${panel.height}px`,
        zIndex: String((Number(getComputedStyle(open).zIndex) || 0) + 1),
      });
    }),
  },
  {
    assertion: "a menu row's label starts beside its checkbox and not under it",
    defect: "«Ta med kodeverk» wrapping under its checkbox, as «Kolonner» did before Stiler 0.1.224",
    path: '/', state: 'search-download-open', width: 1440, says: 'under its checkbox',
    apply: css('.munin-explorer-list-menu__check { display: block !important; width: 4em !important; }'),
  },
  {
    assertion: "a menu row's label starts beside its checkbox and not under it",
    defect: 'a label beside its checkbox but a row below it',
    path: '/', state: 'search-download-open', width: 1440, says: "off its checkbox's row",
    apply: css('.munin-explorer-list-menu__check > input { position: relative !important; top: -3em !important; }'),
  },
  {
    assertion: "a menu row's label starts beside its checkbox and not under it",
    defect: '«Kolonner» rows wrapping under their checkbox on /kilder',
    path: '/kilder', state: 'kilder-columns', width: 1440, says: 'under its checkbox',
    apply: css('.munin-explorer-list-menu__check { display: block !important; width: 4em !important; }'),
  },
  {
    assertion: "a menu row's label starts beside its checkbox and not under it",
    defect: "Stiler's grid on the row gone, nothing else changed",
    path: '/kilder', state: 'kilder-columns', width: 1440, says: 'under its checkbox',
    apply: css('.munin-explorer-list-menu__check { display: block !important; }'),
  },
  {
    assertion: "a menu row's label starts beside its checkbox and not under it",
    defect: 'a label beside its checkbox but a row above it',
    path: '/', state: 'search-download-open', width: 1440, says: "off its checkbox's row",
    apply: css('.munin-explorer-list-menu__check > input { position: relative !important; top: 3em !important; }'),
  },
  {
    assertion: 'no horizontal overflow',
    defect: 'an element wider than the page',
    path: '/kilder', state: 'kilder-list', width: 1440,
    apply: page => page.evaluate(() => document.querySelector('.munin-explorer')
      .insertAdjacentHTML('beforeend', '<div style="width:4000px;height:8px"></div>')),
  },
  {
    assertion: 'no horizontal overflow',
    defect: 'a value with no break point at 320px, the 2026-09-15 defect',
    path: '/', state: 'variable-detail-about', width: 320,
    // The drawer opens on Data since #433, which draws none of these selectors; the stub's long
    // Kode is on Detaljer (Fhi.Metadata-r0w7c).
    apply: noBreak,
  },
  {
    assertion: 'no horizontal overflow',
    defect: 'the same value with no break point on the whole-variable page at 320px',
    path: '/', state: 'variable-page', width: 320,
    // Unbroken, the stub's 41-character code is 293px on Windows fonts and ends at 317px, so it
    // needed wider Linux fonts to trip. Doubled, it is long past 320 on any (Fhi.Metadata-rvrez).
    setup: page => page.evaluate(() => {
      const code = document.querySelector('.munin-explorer-whole__code');
      code.textContent = code.textContent.trim().repeat(2);
    }),
    apply: noBreak,
  },
  {
    assertion: 'no horizontal overflow',
    defect: 'the shown sticky name and code forced onto one line at 320px',
    path: '/', state: 'variable-whole', width: 320,
    // Resting scans clip the hidden bar, so they cannot see this overflow. (Fhi.Metadata-r0qd6)
    setup: async page => {
      const facts = page.locator('.munin-explorer-page__facts').first();
      await scrollPast(page, await facts.getAttribute('id'));
      await page.locator('.munin-explorer-page__stuckbar--on:not([hidden]) .munin-explorer-page__stuckbar-inner')
        .waitFor({ state: 'visible' });
      await page.waitForFunction(() => {
        const bar = document.querySelector('.munin-explorer-page__stuckbar--on');
        return bar?.getAttribute('aria-hidden') === 'false' && getComputedStyle(bar).opacity === '1';
      });
    },
    apply: css('.munin-explorer-page__stuckbar-name { white-space: nowrap !important; }'),
  },
  {
    assertion: 'the component stays inside the box the host gave it',
    defect: 'an overflowing descendant becoming visible with its transparent ancestor',
    path: '/kilder', state: 'kilder-list', width: 1440,
    setup: page => page.evaluate(() => document.querySelector('.munin-explorer')
      .insertAdjacentHTML('beforeend', '<div id="geometry-transparent" style="position:relative;width:1px;height:1px;opacity:0"><span style="position:absolute;left:4000px;width:20px;height:20px">test</span></div>')),
    apply: page => page.locator('#geometry-transparent').evaluate(el => { el.style.opacity = '1'; }),
  },
  {
    assertion: 'the component stays inside the box the host gave it',
    defect: 'an overflowing descendant becoming visible with its visibility-hidden ancestor',
    path: '/kilder', state: 'kilder-list', width: 1440,
    setup: page => page.evaluate(() => document.querySelector('.munin-explorer')
      .insertAdjacentHTML('beforeend', '<div id="geometry-invisible" style="position:relative;width:1px;height:1px;visibility:hidden"><span style="position:absolute;left:4000px;width:20px;height:20px">test</span></div>')),
    apply: page => page.locator('#geometry-invisible').evaluate(el => { el.style.visibility = 'visible'; }),
  },
  {
    assertion: 'no horizontal overflow',
    defect: 'transparent content that still widens the document',
    path: '/kilder', state: 'kilder-list', width: 1440,
    setup: page => page.evaluate(() => document.querySelector('.munin-explorer')
      .insertAdjacentHTML('beforeend', '<div id="geometry-transparent-layout" style="width:1px;height:1px;opacity:0"></div>')),
    apply: page => page.locator('#geometry-transparent-layout').evaluate(el => { el.style.width = '4000px'; }),
  },
  {
    assertion: 'the component stays inside the box the host gave it',
    defect: "a phone's bottom-sheet menu item running past the viewport",
    path: '/', state: 'list-actions-menu', width: 320,
    apply: css('.munin-explorer-list-menu__panel--sheet .munin-explorer-list-menu__item { min-width: 400px !important; }'),
  },
  {
    assertion: 'the component stays inside the box the host gave it',
    defect: 'a scroll box that clips its content instead of scrolling it',
    path: '/kilder', state: 'kilder-list', width: 1024,
    setup: css('.munin-explorer-kilder { min-width: 1600px; }'),
    apply: css('.munin-explorer-kilder-scroll { overflow-x: hidden !important; }'),
  },
  {
    assertion: 'the component stays inside the box the host gave it',
    defect: 'a scroll box no keyboard can reach',
    path: '/kilder', state: 'kilder-list', width: 1024,
    setup: css('.munin-explorer-kilder { min-width: 1600px; }'),
    apply: page => page.evaluate(() =>
      document.querySelector('.munin-explorer-kilder-scroll').removeAttribute('tabindex')),
  },
  {
    assertion: 'hidden means hidden',
    defect: 'a rule that un-hides without naming [hidden], the 2026-09-03 defect',
    path: '/kilder', state: 'kilder-list', width: 843,
    // The toggle goes with it, so the fold is inert and only the rule half of the check can be
    // what fails: this is the accidental un-hide, wearing the deliberate one's other condition.
    apply: css('.munin-explorer-filters__toggle { display: none !important; }\n' +
      '.munin-explorer-filters__facets { display: block !important; }'),
  },
  {
    assertion: 'hidden means hidden',
    defect: 'a comma-joined rule naming [hidden] only in the branch that does not match',
    path: '/kilder', state: 'kilder-list', width: 843,
    // The branch that matches the panel does not name the attribute; the one that does matches
    // nothing. Read as a whole selector string this rule looks deliberate, and it is not.
    apply: css('.munin-explorer-filters__toggle { display: none !important; }\n' +
      '.munin-explorer-filters__facets, .munin-explorer-decoy[hidden] ' +
      '{ display: block !important; }'),
  },
  {
    assertion: 'hidden means hidden',
    defect: 'a rule naming [hidden] only inside :not(), the false exemption',
    path: '/kilder', state: 'kilder-list', width: 843,
    // The selector names the attribute and matches the panel, but through its parent's not being
    // hidden: nothing here was written about un-hiding the panel (Fhi.Metadata-vy6ah).
    apply: css('.munin-explorer-filters__toggle { display: none !important; }\n' +
      ':not([hidden]) > .munin-explorer-filters__facets { display: block !important; }'),
  },
  {
    assertion: 'hidden means hidden',
    defect: 'a deliberate un-hide whose fold is still on screen',
    path: '/kilder', state: 'kilder-list', width: 1440,
    // Stiler's own `[hidden]`-naming rule is in force here and the panel is meant to be open.
    // Putting the toggle back makes it a control the reader can press whose aria-expanded says
    // "false" over a panel they can see, and the exemption has to stop applying.
    apply: css('.munin-explorer-filters__toggle { display: inline-block !important; }'),
  },
  {
    assertion: 'nothing the reader can press is under the host header',
    defect: 'a control in the band the absolute header covers',
    path: '/kilder', state: 'kilder-list', width: 1440,
    apply: page => page.evaluate(() => document.querySelector('.munin-explorer')
      .insertAdjacentHTML('beforeend',
        '<button style="position:fixed;top:8px;left:8px">under the header</button>')),
  },
  {
    assertion: 'text a reader is meant to see has a box to see it in',
    defect: 'a row of names collapsed to zero height',
    path: '/kilder', state: 'kilder-list', width: 1440,
    apply: css('.munin-explorer-kilder__name { display: block; height: 0 !important; ' +
      'overflow: hidden; }'),
  },
  {
    assertion: "the kilder table's expand control is big enough to hit",
    defect: 'a toggle whose glyph is the whole of its size, as the literal "+" was',
    path: '/kilder', state: 'kilder-list', width: 1440,
    // Both halves, because either alone leaves the control over the minimum on one axis and the
    // assertion is meant to fail on either.
    apply: css('.munin-explorer-kilder__expand-icon { height: 8px !important; ' +
      'width: 8px !important; }\n' +
      '.munin-explorer-kilder__expand-toggle { padding: 0 !important; }'),
  },
  {
    assertion: "Runa's row disclosure is big enough to hit",
    defect: 'a row strip and name button squeezed below the minimum target, as under Stiler 0.1.91',
    path: '/', state: 'explorer-tabs', width: 1440, autofit: 'both',
    // Both the strip and the button inside it, since either one tall enough is a target. The autofit
    // row stretches the name cell to its tallest cell, so the stretch goes too (Fhi.Metadata-8mscz.3).
    apply: css('.munin-explorer-dataitem-main { height: 10px !important; min-height: 0 !important; ' +
      'padding: 0 !important; }\n' +
      '.munin-explorer-dataitem-main > .munin-explorer-dataitem-main__name { align-self: center !important; }\n' +
      'button.munin-explorer-dataitem-main__name .icon { display: none !important; }\n' +
      'button.munin-explorer-dataitem-main__name, button.munin-explorer-dataitem-main__name * { ' +
      'line-height: 8px !important; font-size: 8px !important; padding: 0 !important; ' +
      'height: auto !important; min-height: 0 !important; }'),
  },
  {
    assertion: 'the tablist clears the header',
    defect: 'the tablist back at document top, under the header',
    path: '/', state: 'explorer-tabs', width: 1440,
    apply: css('[role=tablist] { position: fixed; top: 0; left: 0; }'),
  },
  {
    assertion: 'every tab fits inside its tablist',
    defect: "the row panel's tabs back at 20px padding at 320px (Fhi.Metadata-gdl6m)",
    path: '/', state: 'list-row-panel', width: 320,
    apply: dropMediaRules('.munin-explorer-meta__tab'),
  },
  {
    assertion: 'exactly one tab panel has content',
    defect: 'both panels rendering at once',
    path: '/', state: 'explorer-tabs', width: 1440,
    apply: page => page.evaluate(() => {
      for (const panel of document.querySelectorAll('[role=tabpanel]')) {
        if ((panel.textContent ?? '').trim().length === 0) panel.append('the other panel');
      }
    }),
  },
  {
    assertion: "the kilder table's counts are right-aligned in their column",
    defect: 'the Stiler rule gone, so the figures fall back to the cell default',
    // kilder-counts rather than kilder-list, so the break is applied to all three columns that
    // carry the class: Delkilder is hidden by default and that state is what draws it.
    path: '/kilder', state: 'kilder-counts', width: 1440,
    apply: css('.munin-explorer-kilder .munin-explorer-kilder__count ' +
      '{ text-align: left !important; }'),
  },
  {
    assertion: "the kilder table's counts are right-aligned in their column",
    defect: 'the same rule gone at the narrowest width the scan drives',
    path: '/kilder', state: 'kilder-list', width: 843,
    // The wide case above cannot stand for this one: 843 is the only width in the scan below
    // Stiler's grid, where the table sits in its own scroll box and every cell is measured in that
    // box's scrollable coordinates rather than the page's.
    apply: css('.munin-explorer-kilder .munin-explorer-kilder__count ' +
      '{ text-align: left !important; }'),
  },
  {
    assertion: "a phone's kilde card shows each count's word",
    defect: 'the rule that shows the card labels gone, so a card says "3" and "42" with no word',
    path: '/kilder', state: 'kilder-list', width: 375,
    apply: css('.munin-explorer-kilder .munin-explorer-kilder__card-label[hidden] ' +
      '{ display: none !important; }'),
  },
  {
    assertion: "the detail page's main column is the wider part of its body",
    defect: "the reading column placed in the contents rail's track",
    path: '/', state: 'variable-whole', width: 1440,
    // The two tracks swapped, which is the arrangement every other assertion in the file stays
    // green through: the body is still two tracks and still one row, and only which child sits in
    // which has moved.
    apply: css('.munin-explorer-page__body ' +
      '{ grid-template-columns: minmax(0, 1fr) 320px !important; }\n' +
      '.munin-explorer-page__main { grid-column: 2 !important; }'),
  },
  {
    assertion: "the detail page's main column is the wider part of its body",
    defect: 'the reading column narrower than the rail it is stacked under',
    path: '/', state: 'variable-whole', width: 843,
    // The wide case above cannot stand for this one: it breaks the side-by-side comparison, and
    // 843 is below Stiler's second track, where the two are stacked and the other one is made.
    apply: css('.munin-explorer-page__main { width: 200px !important; }'),
  },
  {
    assertion: "the detail page's main column is the wider part of its body",
    defect: "the second track never declared, which is Stiler's rule going missing",
    path: '/', state: 'variable-whole', width: 1440,
    // `display: grid` with no template is one full-width track, the layout 843 renders correctly,
    // so this is the case the boxes alone cannot tell from the narrow page. Neither of the two
    // above removes a track: they move a child between tracks that are still declared.
    apply: css('.munin-explorer-page__body { grid-template-columns: none !important; }'),
  },
  {
    assertion: "the detail page's two columns share a row",
    defect: 'the contents rail dropped to a row of its own',
    path: '/', state: 'variable-whole', width: 1440,
    // Both tracks and both widths left where they were, so the width assertion stays green and
    // only the row this one is about has moved — the one break the width comparison cannot see.
    apply: css('.munin-explorer-page__toc ' +
      '{ grid-row: 2 !important; grid-column: 1 !important; }\n' +
      '.munin-explorer-page__main { grid-row: 1 !important; grid-column: 2 !important; }'),
  },
  {
    assertion: "the detail page's fact list is one column with a reading measure",
    defect: 'two columns at 1280: the pre-0.1.134 layout back',
    path: '/', state: 'variable-page', width: 1280,
    // Stiler 0.1.107-0.1.133: container-sized lanes in an uncapped main column, two 455.5px tracks
    // at 1280 on the whole-variable page. Both halves, because auto-fill alone fits one lane in
    // the capped 846px column and would leave the assertion rightly quiet (Fhi.Metadata-d3jz3).
    apply: css('.munin-explorer-page__fields ' +
      '{ grid-template-columns: repeat(auto-fill, minmax(min(440px, 100%), 1fr)) !important; }\n' +
      '.munin-explorer-page__main { max-width: none !important; }'),
  },
  {
    assertion: "the detail page's fact list is one column with a reading measure",
    defect: 'the main column uncapped beside a contents list at 1760',
    path: '/', state: 'variable-page', width: 1760,
    // Without 0.1.134's 47em the main column fills its track, about 1150px at this width.
    apply: css('.munin-explorer-page__main { max-width: none !important; }'),
  },
  {
    assertion: 'a table cell holding visible text is at least 4em wide',
    defect: "Stiler 0.1.139's kilde cards gone at 320: a letter or two per line",
    path: '/kilder', state: 'kilde-hierarchy-metadata', width: 320,
    // The phone's card blocks; Stiler 0.1.188 dropped the :not() these were once matched by.
    apply: dropMediaRules('.munin-explorer-kilde__datasamlinger'),
  },
  {
    assertion: 'the saved list fits its box at every width',
    defect: "Stiler 0.1.139's list cards gone at 320: columns hidden to the right",
    path: '/', state: 'explorer-list-tab', width: 320,
    apply: dropMediaRules('.munin-explorer-list-scroll table.munin-explorer-data-list'),
  },
  {
    assertion: 'the saved list fits its box at every width',
    defect: 'the list cards gone at 1024, where six columns cannot fit the box',
    path: '/', state: 'explorer-list-tab', width: 1024,
    apply: dropMediaRules('.munin-explorer-list-scroll table.munin-explorer-data-list'),
  },
  {
    assertion: 'a shared name and its code stay inside their own column',
    defect: 'the span around name and code without its min-width: 0, wider than its column at 1440',
    // At 1440 the autofit column grows past the defect, so there it runs on the old layout, and on autofit at 843 below.
    path: '/', state: 'variables-shared-name', width: 1440, autofit: 'off',
    apply: noMinWidthZero,
  },
  {
    assertion: 'a shared name and its code stay inside their own column',
    defect: 'a Stiler before 0.1.208: the code on one line, painting over the next column at 1440',
    path: '/', state: 'variables-shared-name', width: 1440, autofit: 'off',
    apply: codeOnOneLine,
  },
  {
    assertion: 'a shared name and its code stay inside their own column',
    defect: 'the span around name and code without its min-width: 0, wider than the autofit cap at 843',
    path: '/', state: 'variables-shared-name', width: 843,
    apply: noMinWidthZero,
  },
  {
    assertion: 'a shared name and its code stay inside their own column',
    defect: 'the code on one line, painting past the autofit cap at 843',
    path: '/', state: 'variables-shared-name', width: 843,
    apply: codeOnOneLine,
  },
  {
    assertion: 'the autofit list breaks no word, lines up with its header and shows the focused save button',
    defect: 'the rows on tracks of their own instead of the header\'s',
    path: '/', state: 'variables-autofit-panel', width: 1440, says: 'its header at',
    apply: css(`.munin-explorer-data-list__result--autofit .munin-explorer-dataitem-main
                { grid-template-columns: repeat(var(--explorer-list-columns), minmax(0, 1fr)) !important; }`),
  },
  {
    assertion: 'the autofit list breaks no word, lines up with its header and shows the focused save button',
    defect: 'a cell text three letters wide that may break anywhere, in columns still on the header\'s',
    path: '/', state: 'variables-autofit-panel', width: 1440, says: 'breaks inside a word',
    apply: css(`.munin-explorer-data-list__result--autofit .munin-explorer-dataitem-main__column__text
                { display: block !important; width: 3ch !important; word-break: break-all !important; }`),
  },
  {
    assertion: 'the autofit list breaks no word, lines up with its header and shows the focused save button',
    defect: 'the opened row\'s panel moved out of the scroll panel to the left',
    path: '/', state: 'variables-autofit-panel', width: 1440, says: 'outside the scroll panel',
    apply: css('.munin-explorer-data-list__panel > .munin-explorer-detail { transform: translateX(-3000px) !important; }'),
  },
  {
    assertion: 'the autofit list breaks no word, lines up with its header and shows the focused save button',
    defect: 'the opened row\'s panel three times as wide as the scroll panel, its save button pushed past the right edge',
    path: '/', state: 'variables-autofit-panel', width: 1440, says: 'outside the scroll panel',
    apply: css(`.munin-explorer-data-list__panel > .munin-explorer-detail
                { box-sizing: border-box !important; padding-left: 110cqi !important; width: 300cqi !important; }`),
  },
  {
    assertion: 'the autofit list breaks no word, lines up with its header and shows the focused save button',
    defect: 'the opened row\'s panel no longer sticky, so it scrolls away sideways with the columns',
    path: '/', state: 'variables-autofit-panel', width: 1024, planted: true, says: 'back at its left end',
    apply: css('.munin-explorer-data-list__panel > .munin-explorer-detail { position: static !important; }'),
  },
  {
    assertion: 'the autofit list breaks no word, lines up with its header and shows the focused save button',
    defect: 'Navn no longer sticky, in the header and the rows alike, so it scrolls out of view',
    path: '/', state: 'variables-autofit-panel', width: 1024, planted: true, says: 'Navn starts at',
    apply: css(`.munin-explorer-data-list__result--autofit .munin-explorer-dataitem-main > .munin-explorer-dataitem-main__name,
                .munin-explorer-data-list__result--autofit .munin-explorer-dataitem-header > .munin-explorer-dataitem-header__name
                { position: static !important; }`),
  },
  {
    assertion: 'the autofit list breaks no word, lines up with its header and shows the focused save button',
    defect: 'the opened row: its panel still sticky but half as wide as the scroll panel',
    path: '/', state: 'variables-autofit-panel', width: 1024, says: "the opened row's panel spans",
    apply: css('.munin-explorer-data-list__panel > .munin-explorer-detail { width: 50cqi !important; }'),
  },
  {
    assertion: 'the autofit list breaks no word, lines up with its header and shows the focused save button',
    defect: 'the opened row: its panel stuck 40px inside the scroll panel, its right edge where it should be',
    path: '/', state: 'variables-autofit-panel', width: 1024, says: "the opened row's panel spans",
    apply: css(`.munin-explorer-data-list__panel > .munin-explorer-detail
                { left: 40px !important; width: calc(100cqi - 40px) !important; }`),
  },
  {
    assertion: 'no page shell class inside a tab panel',
    defect: 'a nested view wearing the page shell class',
    path: '/', state: 'explorer-tabs', width: 1440,
    apply: page => page.evaluate(() =>
      document.querySelector('[role=tabpanel] *').classList.add('munin-explorer')),
  },
];

// An assertion nobody broke on purpose is an assertion nobody has seen work. Checked before a
// browser starts, so adding one to geometry-assertions.mjs without a case here is a message.
const uncovered = assertions
  .map(a => a.name)
  .filter(name => !cases.some(c => c.assertion === name));
if (uncovered.length > 0) {
  console.error('no negative control for: ' + uncovered.join('; ') + ' - TOOLING failure.');
  console.error('add a case to scripts/geometry-negative-control.mjs that makes each one fail.');
  process.exit(2);
}

const tooNarrow = cases.filter(c => c.width < (assertions.find(a => a.name === c.assertion)?.from ?? 0));
if (tooNarrow.length > 0) {
  console.error('cases run below the width their assertion measures from: ' +
    tooNarrow.map(c => `${c.defect} at ${c.width}px`).join('; ') + ' - TOOLING failure.');
  process.exit(2);
}

const unknown = cases.filter(c => !assertions.some(a => a.name === c.assertion));
if (unknown.length > 0) {
  console.error('cases name assertions that no longer exist: ' +
    unknown.map(c => c.assertion).join('; ') + ' - TOOLING failure.');
  process.exit(2);
}

const autofit = process.env.GEOMETRY_CONTROL_AUTOFIT ?? 'on';
const selected = cases.filter(c => ['both', autofit].includes(c.autofit ?? 'on'));
if (!['on', 'off'].includes(autofit)) {
  console.error(`GEOMETRY_CONTROL_AUTOFIT=${autofit} is neither on nor off - TOOLING failure.`);
  process.exit(2);
}

let browser;
try {
  browser = await chromium.launch(launchOptions());
} catch (err) {
  console.error('could not start a browser - this is a TOOLING failure, not a finding.');
  console.error(String(err?.message ?? err));
  process.exit(2);
}

let quiet = 0;

try {
  for (const testCase of selected) {
    const { assertion, defect, path, state, width, setup, apply, planted, says } = testCase;
    const body = assertions.find(a => a.name === assertion).body;
    const url = `${base}${path}`;
    console.log(`\n==> "${assertion}" against ${defect}`);
    console.log(`    ${url} [${state}] at ${width}px`);

    const open = async plant => {
      const context = await browser.newContext({ viewport: { width, height: 900 } });
      await installUnhiddenOnPurpose(context);
      const page = await context.newPage();
      try {
        await page.goto(url, { waitUntil: 'networkidle', timeout: 60_000 });
        await page.waitForTimeout(settleMs);
        if (plant) await apply(page);
        await states[state](page);
        await scrollToTop(page);
        await page.waitForFunction(() => window.scrollX === 0 && window.scrollY === 0);
        if (setup) {
          await setup(page);
          await page.waitForTimeout(250);
        }
      } catch (err) {
        console.error(`could not set the ${plant ? 'broken ' : ''}page up - TOOLING failure.`);
        console.error(String(err?.message ?? err));
        await browser.close();
        process.exit(2);
      }
      return { context, page };
    };

    let { context, page } = await open(false);

    const before = await page.evaluate(body, selectors);
    if (before !== null) {
      // The assertion was already failing, so making it fail proves nothing about it.
      console.error(`    the unbroken page already fails this assertion - TOOLING failure.`);
      console.error(`    ${before}`);
      await browser.close();
      process.exit(2);
    }

    try {
      if (planted) {
        await context.close();
        ({ context, page } = await open(true));
      } else {
        await apply(page);
        await page.waitForTimeout(250);
      }
    } catch (err) {
      console.error('could not apply the defect - TOOLING failure.');
      console.error(String(err?.message ?? err));
      await browser.close();
      process.exit(2);
    }

    const after = await page.evaluate(body, selectors);
    if (after === null) {
      quiet += 1;
      console.log('    FAIL the assertion held against the broken page and reported nothing.');
    } else if (says && !after.includes(says)) {
      quiet += 1;
      console.log(`    FAIL the assertion spoke, but not of this defect ("${says}"):`);
      console.log(`         ${after}`);
    } else {
      console.log('    ok   held before, and after the break said:');
      console.log(`         ${after}`);
    }

    await page.close();
    await context.close();
  }
} catch (err) {
  console.error('the negative control did not complete - TOOLING failure, not a finding.');
  console.error(String(err?.stack ?? err));
  await browser.close();
  process.exit(2);
} finally {
  await browser.close().catch(() => {});
}

console.log('');
if (quiet > 0) {
  console.log(`${quiet} geometry assertion(s) did not fire against the defect they exist for.`);
  console.log('A green geometry run means nothing while that is true.');
} else {
  console.log(`all ${selected.length} defects were caught by the assertion written for them.`);
}

process.exit(quiet > 0 ? 1 : 0);
