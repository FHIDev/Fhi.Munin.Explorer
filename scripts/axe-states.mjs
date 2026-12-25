// The page states the accessibility scan visits beyond a plain page load: a name, and a function
// that drives a loaded page into it. Add one here and as a `path::state` target in
// check-accessibility.sh — or in check-hostile-host.sh, for a state that stages boxes rather than
// an accessibility tree, or in check-component-state.sh, for one that stages a press; all three
// read this same list. Why at all: AGENTS.md, "It scans states, not only pages".
//
// Controls are found by the name a reader presses them under, from `Texts.cs` in Norwegian since
// both samples mount with `Language="no"`. A control this file cannot find stops the scan as a
// TOOLING failure rather than leaving the page in a state nobody entered but axe reports under.
//
// States wait for content, never merely for the page. The data comes from axe-stub-api.mjs, so
// "no rows yet" means the component is broken rather than that a network call is slow.
//
// A state may also ASSERT, and the disclosure states here do: `kilde-hierarchy-*` and
// `kilde-facets` check what the press did rather than only staging it, because a browser is the
// only runner that has a native <details> toggle, the focus it leaves behind and a Blazor
// re-render landing on top of it. Such a failure reports as a state error rather than as a failing
// test, so the bUnit test that cannot stage the press names the state it defers to.

import { treeStates } from './tree-states.mjs';
import { hierarchyStates } from './hierarchy-states.mjs';
import { scrollPast } from './reader-scroll.mjs';
import { BROWSER_LIST_KEY, browserList } from './carry-over-fixture.mjs';
import { QUOTA_LIST_NAME } from './list-quota-fixture.mjs';
import { IMPORTED_LIST_ID, LONG_IMPORT_CODE, SKIPPED_ROW_NAME } from './list-import-fixture.mjs';
import {
  loadTreeFixture, panel as filterPanel, tree as kildeTree, boxes as treeBoxes, chips as filterChips,
  until as untilTrue,
} from './tree-states.mjs';
import {
  names as treeNames, LONG_NAME_SEARCH, LONG_NAME, SAVE_ALL_SEARCH, SAVE_ALL_CONFIRM_SEARCH, SHARED_NAME_SEARCH,
} from './tree-fixture.mjs';
import {
  STATISTICS_SEARCH, SUPPRESSED_SEARCH, STATISTICS_NAME, SUPPRESSED_NAME, LONG_LABEL,
} from './statistics-fixture.mjs';

/** Playwright's default action timeout is generous; a control that is not there is not coming. */
const findTimeout = 15_000;

// Searches for a reserved term, opens the row the stub renamed for it, and waits for the Data tab
// to have drawn `ready`. Then asserts the one thing a box scan cannot name: the sixty-character
// label wraps inside its row and leaves the count beside it, whole and on screen (Fhi.Metadata-9mxmw).
async function openStatistics(page, search, name, ready) {
  const box = page.locator('input.searchbox__freetext').first();
  await box.waitFor({ state: 'visible', timeout: findTimeout });
  await box.fill(search);
  await press(page, 'Søk');

  // On the renamed row, not the first one: the captured page is drawn before the search answers.
  const row = page.locator('ul.munin-explorer-data-list > li', { hasText: name }).first();
  await row.waitFor({ state: 'visible', timeout: findTimeout });
  await row.locator('button.munin-explorer-dataitem-main__name').click();

  const tab = page.locator('.munin-explorer-meta[aria-busy="false"] [role=tabpanel]').first();
  await tab.locator('.munin-explorer-coverage').waitFor({ state: 'visible', timeout: findTimeout });
  await tab.locator(ready).first().waitFor({ state: 'visible', timeout: findTimeout });

  const item = tab.locator('.munin-explorer-distribution__item', { hasText: LONG_LABEL }).first();
  const fit = await item.evaluate(li => {
    const row = li.getBoundingClientRect();
    const count = li.querySelector('.munin-explorer-distribution__count').getBoundingClientRect();
    return {
      inside: count.width > 0 && count.left >= row.left - 0.5 && count.right <= row.right + 0.5,
      onScreen: count.right <= document.documentElement.clientWidth + 0.5,
    };
  });
  if (!fit.inside || !fit.onScreen) {
    throw new Error(`The long frequency label pushed its count out of the row: ${JSON.stringify(fit)}`);
  }
}

/** The signal that data arrived, not merely that the shell rendered. */
function rowsArePresent(page, selector) {
  return page.locator(selector).first().waitFor({ state: 'visible', timeout: findTimeout });
}

/**
 * Folds an open menu the way a reader can: on a phone it is a bottom sheet over an inert page, where nothing
 * behind it takes a press, so Escape; on a desktop its own button. Waits until the button says it is shut.
 */
async function foldMenu(page, toggle) {
  if (await toggle.getAttribute('aria-expanded') !== 'true') return;
  if (await page.evaluate(() => document.querySelector(':popover-open') !== null)) {
    await page.keyboard.press('Escape');
  } else {
    await toggle.click();
  }
  await page.waitForFunction(el => el.getAttribute('aria-expanded') === 'false', await toggle.elementHandle(), { timeout: findTimeout });
}

// On a desktop the next press opens its menu and shuts «Kolonner»; on a phone «Kolonner» is a sheet over an inert
// page, so it is folded first, as a reader would. The click returns before the server's render: wait for it first.
async function openThenFoldColumnsOnPhone(page) {
  const columns = page.locator('[role=tabpanel]:not([hidden]) [id^="munin-explorer-columns-toggle-"]');
  await columns.click();
  await page.waitForFunction(el => el.getAttribute('aria-expanded') === 'true', await columns.elementHandle(), { timeout: findTimeout });
  if (await page.evaluate(() => document.querySelector(':popover-open') !== null)) await foldMenu(page, columns);
}

async function press(scope, name) {
  const button = scope.getByRole('button', { name, exact: true }).first();
  await button.waitFor({ state: 'visible', timeout: findTimeout });
  await button.click();
}

// The click returns before the server's render, so wait for the toggle to say it is open, then for the first row.
async function openAdvancedSearch(page) {
  await rowsArePresent(page, 'button.munin-explorer-dataitem-main__name');
  const toggle = page.getByRole('button', { name: 'Avansert søk', exact: true });
  await toggle.click();
  await page.waitForFunction(el => el.getAttribute('aria-expanded') === 'true', await toggle.elementHandle(), { timeout: findTimeout });
  await page.getByRole('combobox', { name: 'Betingelse 1 Felt', exact: true }).waitFor({ state: 'visible', timeout: findTimeout });
}

// By role, not getByLabel: that matches the <label for> text alone («Til»), never the legend-plus-label name.
const conditionControl = (page, role, name) => page.getByRole(role, { name, exact: true });

/** Choose a row's field, and wait for the value control that field draws. */
async function chooseConditionField(page, row, field, role, drawn) {
  await page.getByRole('combobox', { name: `Betingelse ${row} Felt`, exact: true }).selectOption(field);
  await conditionControl(page, role, drawn).waitFor({ state: 'visible', timeout: findTimeout });
}

/** Press the wide screen's «Skjul avgrensning», once the list it sits beside has rows. */
async function collapseFilters(page, row) {
  await rowsArePresent(page, row);
  const collapse = page.locator('.munin-explorer-filters__collapse').first();
  await collapse.waitFor({ state: 'visible', timeout: findTimeout });
  await collapse.click();
  await page.locator('.munin-explorer-filters__collapse[aria-expanded="false"]').first()
    .waitFor({ state: 'attached', timeout: findTimeout });
}

/** States scanned at the default width only: their fold is drawn from 1024px up, so a phone has none to scan. */
export const wideOnlyStates = new Set(['variables-filters-collapsed', 'kilder-filters-collapsed']);

// A state's own check found the page wrong: a finding axe-scan records and exits 1 on, not a state it could not reach.
export class StateDefect extends Error {
  name = 'StateDefect';

  constructor(message, criteria) {
    super(message);
    this.criteria = criteria;
  }
}

// Safari leaves a pressed button unfocused and gives focus to its nearest focusable ancestor, here the list tab panel. A
// press on the open picker's button staged that way, held past the focus-out grace, must close it and leave it closed.
async function pickerPressHolds(page, list, button, search) {
  await button.evaluate(b => b.addEventListener('mousedown', event => {
    event.preventDefault();
    b.closest('[tabindex="0"]')?.focus();
  }, { capture: true, once: true }));
  const box = await button.boundingBox();
  await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
  await page.mouse.down();
  const staged = await button.evaluate(b => document.activeElement !== b && document.activeElement?.contains(b));
  if (!staged) throw new Error('the staged Safari press found no focusable ancestor of the list picker to send focus to');
  await page.waitForTimeout(300);
  await page.mouse.up();
  await page.waitForTimeout(500);
  const expanded = await button.getAttribute('aria-expanded');
  if (expanded !== 'false') {
    throw new StateDefect(`a press on the open list picker's button that sent focus to the tab panel left it ${expanded === 'true' ? 'open again' : expanded}`, ['2.1.1', '3.2.2']);
  }

  // The same press dragged off the button and released on the page is no press on it: the picker must close.
  await button.click();
  await search.waitFor({ state: 'visible', timeout: findTimeout });
  await button.evaluate(b => b.addEventListener('mousedown', event => {
    event.preventDefault();
    b.closest('[tabindex="0"]')?.focus();
  }, { capture: true, once: true }));
  await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
  await page.mouse.down();
  await page.waitForTimeout(300);
  await page.mouse.move(box.x + box.width / 2, box.y - 40);
  await page.mouse.up();
  await page.waitForTimeout(500);
  const dragged = await button.getAttribute('aria-expanded');
  if (dragged !== 'false') {
    throw new StateDefect(`a press dragged off the open list picker's button left it ${dragged === 'true' ? 'open with focus outside it' : dragged}`, ['2.1.1']);
  }

  await button.click();
  await search.waitFor({ state: 'visible', timeout: findTimeout });
  await search.fill('a');
  await list.locator('[role=listbox] [role=option]').first().waitFor({ state: 'visible', timeout: findTimeout });
  await search.press('ArrowDown');
  await list.locator('.munin-explorer-list-picker__option--active').waitFor({ state: 'visible', timeout: findTimeout });
}

// Below 480px the package's script makes the open list picker a full-height sheet: a modal dialog named «Velg liste»,
// its header shown and focus in the search field; «Lukk» puts focus back on the button and leaves nothing inert. Checked
// across a resize and on a fresh open, then the state is put back as it was at its own width (Fhi.Metadata-9huq2.52).
async function pickerSheetHolds(page, list, button, search) {
  const wide = page.viewportSize();
  const panel = list.locator('.munin-explorer-list-picker__panel');
  const sheet = async () => panel.evaluate(p => ({
    open: p.matches(':popover-open') && p.classList.contains('munin-explorer-list-picker__panel--sheet'),
    modal: p.getAttribute('aria-modal'),
    name: (p.getAttribute('aria-labelledby') ?? '').split(/\s+/).map(id => document.getElementById(id)?.textContent.trim() ?? '').join(' '),
    head: getComputedStyle(p.querySelector('.munin-explorer-list-picker__sheet-head')).display !== 'none',
    focus: document.activeElement?.getAttribute('role'),
  }));
  const expectSheet = async when => {
    let seen;
    for (let i = 0; i < 20; i++) {
      seen = await sheet();
      if (seen.open) break;
      await page.waitForTimeout(100);
    }
    const wrong = !seen.open ? 'no sheet' : seen.modal !== 'true' ? 'not modal' : seen.name !== 'Velg liste' ? `named «${seen.name}»`
      : !seen.head ? 'no header' : seen.focus !== 'combobox' ? `focus on ${seen.focus}` : null;
    if (wrong) throw new StateDefect(`the list picker at 375px ${when}: ${wrong}`, ['1.3.1', '2.4.3', '4.1.2']);
  };

  await page.setViewportSize({ width: 375, height: wide.height });
  await expectSheet('after a resize');
  await search.fill('abc');
  await search.press('ArrowUp');
  const caret = await search.evaluate(e => e.selectionStart);
  if (caret !== 3) throw new StateDefect(`ArrowUp moved the search field's caret to ${caret}`, ['2.1.1']);

  await page.getByRole('button', { name: 'Lukk', exact: true }).last().click();
  await panel.waitFor({ state: 'detached', timeout: findTimeout });
  // Focus comes back from the server a round trip after the panel has gone, so wait for it rather than read once.
  let after;
  for (let i = 0; i < 30; i++) {
    after = await page.evaluate(() => ({
      inert: document.querySelectorAll('[inert]').length,
      focus: document.activeElement?.classList.contains('munin-explorer-list-picker__button'),
    }));
    if (after.focus && after.inert === 0) break;
    await page.waitForTimeout(100);
  }
  if (after.inert > 0 || !after.focus) {
    throw new StateDefect(`«Lukk» left ${after.inert} element(s) inert and focus ${after.focus ? 'on' : 'off'} the button`, ['2.4.3']);
  }
  await button.click();
  await expectSheet('when opened there');

  // Tab from the last tab stop, the checked sort, goes round inside the sheet, not out to the browser.
  // The trap's own handler must take the press: Chromium could also wrap focus back in by itself.
  await panel.locator('input[type=radio]:checked').focus();
  await page.evaluate(() => window.addEventListener('keydown', e => { window.__pickerTabTaken = e.defaultPrevented; }, { once: true }));
  await page.keyboard.press('Tab');
  const tab = await panel.evaluate(p => ({ inside: p.contains(document.activeElement), taken: window.__pickerTabTaken === true }));
  if (!tab.inside || !tab.taken) {
    throw new StateDefect(`Tab from the checked sort ${tab.inside ? 'was not taken by the sheet' : 'left the list picker\'s sheet'}`, ['2.4.3']);
  }

  // At an ordinary phone height the list scrolls under the sheet's head and search, as the approved design has it; no
  // WCAG criterion, so none is named.
  await page.setViewportSize({ width: 375, height: 667 });
  if (await panel.evaluate(p => p.scrollHeight > p.clientHeight + 1)) {
    throw new StateDefect('the list picker\'s sheet at 375x667 scrolls its head away with the list', []);
  }

  // A 1280px window at 400 % zoom is 320 by about 256: the lists must still be there to see, by scrolling the sheet.
  await page.setViewportSize({ width: 320, height: 256 });
  const short = await panel.evaluate(p => {
    const listbox = p.querySelector('[role=listbox]');
    const option = listbox.querySelector('[role=option]');
    return { listbox: listbox.getBoundingClientRect().height, option: option?.getBoundingClientRect().height ?? 0 };
  });
  if (short.option === 0 || short.listbox < short.option) {
    throw new StateDefect(`the list picker's sheet at 320x256 drew its list ${Math.round(short.listbox)}px high`, ['1.4.10']);
  }

  await page.setViewportSize(wide);
  await search.fill('a');
  await list.locator('[role=listbox] [role=option]').first().waitFor({ state: 'visible', timeout: findTimeout });
  await search.press('ArrowDown');
  await list.locator('.munin-explorer-list-picker__option--active').waitFor({ state: 'visible', timeout: findTimeout });
}

export const states = {
  // The script guards inventory these literal names without launching a browser.
  'tree-collapsed': treeStates['tree-collapsed'],
  'tree-populated': treeStates['tree-populated'],
  'tree-empty-results': treeStates['tree-empty-results'],
  'tree-no-match': treeStates['tree-no-match'],
  'kilde-hierarchy-deep': hierarchyStates['kilde-hierarchy-deep'],
  'kilde-hierarchy-empty': hierarchyStates['kilde-hierarchy-empty'],
  'kilde-hierarchy-error': hierarchyStates['kilde-hierarchy-error'],
  'variable-kilde-hierarchy': hierarchyStates['variable-kilde-hierarchy'],
  'variable-kilde-hierarchy-icons-off': hierarchyStates['variable-kilde-hierarchy-icons-off'],
  'kilde-hierarchy-collapsed': async page => {
    const name = page.getByRole('button', { name: 'Tromsøundersøkelsen', exact: true });
    await name.waitFor({ state: 'visible', timeout: findTimeout });
    await name.click();
    await page.locator('.munin-explorer-hierarchy > ul > li').first()
      .waitFor({ state: 'visible', timeout: findTimeout });
    if (await page.locator('.munin-explorer-hierarchy details[open]').count()) {
      throw new Error('Hierarchy branches must start collapsed');
    }
  },
  'kilde-hierarchy-expanded': async page => {
    await states['kilde-hierarchy-collapsed'](page);
    const branch = page.locator('.munin-explorer-hierarchy > ul > li > details')
      .filter({ has: page.locator('ul > li > details') }).first();
    const summary = branch.locator(':scope > summary');
    await summary.focus();
    await page.keyboard.press('Enter');
    await branch.locator(':scope > ul').waitFor({ state: 'visible', timeout: findTimeout });
    await page.keyboard.press('Space');
    await branch.locator(':scope > ul').waitFor({ state: 'hidden', timeout: findTimeout });
    if (!await summary.evaluate(el => el === document.activeElement)) {
      throw new Error('Collapsing a branch moved focus away from its summary');
    }
    await page.keyboard.press('Enter');
    const child = branch.locator(':scope > ul > li > details').first();
    await child.locator(':scope > summary').waitFor({ state: 'visible', timeout: findTimeout });
    await child.locator(':scope > summary').focus();
    await page.keyboard.press('Space');
    await child.locator(':scope > ul > li').first().waitFor({ state: 'visible', timeout: findTimeout });
    if (await page.locator('.munin-explorer-hierarchy > ul > li > details[open]').count() !== 1) {
      throw new Error('Opening one branch changed a sibling disclosure');
    }
  },
  // The link that opens a datasamling, which only a host wiring DatasamlingHref draws — /kilder's
  // wrapper is that host. It asserts where the link is: inside a <summary> it would join the
  // summary's accessible name and toggle the node on the press that followed it.
  'kilde-hierarchy-open': async page => {
    await states['kilde-hierarchy-collapsed'](page);
    while (!await page.locator('.munin-explorer-hierarchy__open[href*="datasamling="]:visible').count()) {
      // Links can sit several delkilder deep. Re-query after each press so the next closed
      // branch is reachable without toggling an already-open ancestor shut again.
      const summary = page.locator('.munin-explorer-hierarchy details:not([open]) > summary:visible').first();
      if (!await summary.count()) {
        throw new Error('No datasamling link is visible and no hierarchy branch remains to open');
      }
      await summary.click();
    }
    await page.locator('.munin-explorer-hierarchy__open[href*="datasamling="]:visible').first()
      .waitFor({ state: 'visible', timeout: findTimeout });
    if (await page.locator('.munin-explorer-hierarchy summary .munin-explorer-hierarchy__open').count()) {
      throw new Error('The datasamling link must not be a descendant of a <summary>');
    }
  },
  // And the page it opens, which is DatasamlingView — the same component Runa renders. Followed by
  // its own href rather than by a click, so the state does not turn on whether the host's router
  // intercepted the press.
  'kilde-datasamling': async page => {
    await states['kilde-hierarchy-open'](page);
    const href = await page.locator('.munin-explorer-hierarchy__open[href*="datasamling="]:visible').first().getAttribute('href');
    if (!href) {
      throw new Error('The datasamling link must carry a real href');
    }
    await page.goto(new URL(href, page.url()).toString());
    await page.locator('.munin-explorer-datasamling').first()
      .waitFor({ state: 'visible', timeout: findTimeout });
  },
  // A delkilde's own page (DelkildePage), by the link the tree draws once the API has answered for the first one.
  'kilde-delkilde': async page => {
    await states['kilde-hierarchy-collapsed'](page);
    const link = page.locator('.munin-explorer-hierarchy__open[href*="delkilde="]:visible').first();
    await link.waitFor({ state: 'visible', timeout: findTimeout });
    await page.goto(new URL(await link.getAttribute('href'), page.url()).toString());
    await page.locator('.munin-explorer-datasamling').first().waitFor({ state: 'visible', timeout: findTimeout });
  },
  'kilde-hierarchy-metadata': async page => {
    await states['kilde-hierarchy-collapsed'](page);
    const metadata = page.locator('.munin-explorer-hierarchy__metadata');
    await metadata.locator(':scope > summary').click();
    await metadata.locator('table').first().waitFor({ state: 'visible', timeout: findTimeout });
  },
  // The two list pages as they load. They wait for a row rather than for the page, because the
  // data can fail to arrive and an empty list is a page axe reports no violations in — which is
  // how this gate read green against an unreachable API for as long as it has existed.
  'variables-list': page => rowsArePresent(page, 'button.munin-explorer-dataitem-main__name'),
  'kilder-list': page => rowsArePresent(page, 'button.munin-explorer-kilder__name'),
  // The same two lists under KildeExplorer and VariableExplorer, the mounts that write their own
  // history entries; named apart so only the Back and Forward assertions visit them.
  'kildeutforsker-list': page => rowsArePresent(page, 'button.munin-explorer-kilder__name'),
  'utforsker-list': page => rowsArePresent(page, 'button.munin-explorer-dataitem-main__name'),

  // The selection ribbon at its widest, which kilder-list above never reaches: ticking a row swaps
  // the handover's label for a longer one and puts the reset beside it. Measured at 320px, because
  // a handover that cannot wrap overflows there while the untouched page fits (Fhi.Metadata-kvgu7).
  'kilder-ticked': async page => {
    await rowsArePresent(page, 'button.munin-explorer-kilder__name');
    const tick = page.locator('.munin-explorer-kilder tbody input[type=checkbox]').first();
    await tick.waitFor({ state: 'visible', timeout: findTimeout });
    await tick.check();
    await page
      .locator('.munin-explorer-selection button.button-square--secondary')
      .waitFor({ state: 'visible', timeout: findTimeout });
  },

  // The variable explorer with one kilde ticked: its chip row and hierarchy trail render only once
  // something is chosen, and since oj286 the trail is a landmark and the chip the only way to
  // remove a value. The name is the one axe-stub-api.mjs serves for the tree fixture's search.
  'variables-facets': async page => {
    await loadTreeFixture(page);
    await treeBoxes(kildeTree(page), treeNames.kilde).click();
    const trail = page.locator('.munin-explorer-breadcrumb');
    await filterChips(page).first().waitFor({ state: 'visible', timeout: findTimeout });
    await trail.waitFor({ state: 'visible', timeout: findTimeout });
    await untilTrue(async () => await filterPanel(page).getAttribute('aria-busy') === 'false',
      'filtered response rendered');
    await rowsArePresent(page, 'button.munin-explorer-dataitem-main__name');
    const chipCount = await filterChips(page).count();
    const chipText = (await filterChips(page).first().innerText()).replace('×', '').trim();
    const crumbs = await trail.locator('.munin-explorer-crumb').allInnerTexts();
    if (chipCount !== 1 || chipText !== treeNames.kilde) {
      throw new Error(`Ticking ${treeNames.kilde} drew ${chipCount} chip(s) reading "${chipText}"`);
    }
    if (crumbs.length !== 1 || crumbs[0].trim() !== treeNames.kilde) {
      throw new Error(`Ticking ${treeNames.kilde} drew the trail ${JSON.stringify(crumbs)}`);
    }
    console.log(`    variables-facets: ${chipCount} .munin-explorer-filters__chip "${chipText}", `
      + `.munin-explorer-breadcrumb [role=${await trail.getAttribute('role')}] crumbs ${JSON.stringify(crumbs)}`);
  },

  // Avansert søk's form with one row per field type, the range row refused so its alert is drawn: the rows only
  // exist behind the press, and each control's name is its row's legend plus its label (Fhi.Metadata-ipok2.2).
  'variables-advanced-form': async page => {
    await openAdvancedSearch(page);
    for (let row = 2; row <= 4; row++) {
      await press(page, 'Legg til betingelse');
      await page.getByRole('combobox', { name: `Betingelse ${row} Felt`, exact: true })
        .waitFor({ state: 'visible', timeout: findTimeout });
    }
    await chooseConditionField(page, 2, 'gyldigFra', 'textbox', 'Betingelse 2 Til');
    await chooseConditionField(page, 3, 'tilgangsniva', 'group', 'Betingelse 3 Verdi');
    await chooseConditionField(page, 4, 'personidentifikasjon', 'group', 'Betingelse 4 Verdi');
    const from = conditionControl(page, 'textbox', 'Betingelse 2 Fra');
    await from.fill('2010-01-01');
    await from.dispatchEvent('change');
    await press(page, 'Vis treff');
    await page.locator('[id^="munin-explorer-condition-"][id$="-error"] .infobox').first()
      .waitFor({ state: 'visible', timeout: findTimeout });
  },

  // The MeSH row with a search's hits, one picked, and a condition already applied so its chip and NLM's credit line
  // are drawn beside the open form (Fhi.Metadata-ipok2.16).
  'variables-advanced-mesh': async page => {
    const name = 'Betingelse 1 Søk etter emneord';
    const searchTerms = async () => {
      const box = conditionControl(page, 'searchbox', name);
      await box.fill('diabetes');
      await box.dispatchEvent('change');
      // The row's button is named with its legend, as every per-row control is.
      await press(page.getByRole('search', { name, exact: true }), 'Betingelse 1 Søk');
      await conditionControl(page, 'group', 'Betingelse 1 Emneord').getByRole('checkbox', { name: 'Diabetes Complications D048909' })
        .waitFor({ state: 'visible', timeout: findTimeout });
    };
    await openAdvancedSearch(page);
    await chooseConditionField(page, 1, 'mesh', 'searchbox', name);
    await searchTerms();
    await conditionControl(page, 'group', 'Betingelse 1 Emneord').getByRole('checkbox', { name: 'Diabetes mellitus D003920' }).check();
    await press(page, 'Vis treff');
    await page.locator('.munin-explorer-filters__chip', { hasText: 'Emneord (MeSH) er en av Diabetes mellitus' })
      .waitFor({ state: 'visible', timeout: findTimeout });
    await press(page, 'Endre avansert søk');
    await conditionControl(page, 'searchbox', name).waitFor({ state: 'visible', timeout: findTimeout });
    await searchTerms();
    await rowsArePresent(page, 'button.munin-explorer-dataitem-main__name');
  },

  // Two condition chips, one with every tilgangsnivå code so it wraps at 320, and «Endre avansert søk».
  'variables-advanced-chips': async page => {
    await openAdvancedSearch(page);
    const value = conditionControl(page, 'textbox', 'Betingelse 1 Verdi');
    await value.fill('blodtrykk');
    await value.dispatchEvent('change');
    await press(page, 'Legg til betingelse');
    await chooseConditionField(page, 2, 'tilgangsniva', 'group', 'Betingelse 2 Verdi');
    for (const box of await conditionControl(page, 'group', 'Betingelse 2 Verdi').getByRole('checkbox').all()) {
      await box.check();
    }
    await press(page, 'Vis treff');
    await page.locator('.munin-explorer-filters__chip', { hasText: 'Navn inneholder «blodtrykk»' })
      .waitFor({ state: 'visible', timeout: findTimeout });
    await page.locator('.munin-explorer-filters__chip', { hasText: 'Tilgangsnivå' })
      .waitFor({ state: 'visible', timeout: findTimeout });
    await page.getByRole('button', { name: 'Endre avansert søk', exact: true })
      .waitFor({ state: 'visible', timeout: findTimeout });
    await rowsArePresent(page, 'button.munin-explorer-dataitem-main__name');
  },

  // A long facet at rest, capped, and the control that lifts the cap pressed twice. The only state
  // here where the cap is on — every other opens its facets through Utvid alle, which lifts them —
  // and the only runner where the press lands on a DOM bUnit did not draw. (Fhi.Metadata-35w0p.31)
  'facet-cap': async page => {
    await rowsArePresent(page, 'button.munin-explorer-dataitem-main__name');

    // Pressed only where it is on screen, on kilde-facets' terms: above the sample's 1024px
    // breakpoint the toggle is display:none and the panel is unfolded already.
    const toggle = page.locator('.munin-explorer-filters__toggle');
    if (await toggle.isVisible()) {
      await toggle.click();
    }

    // The capped facet is found by the control, not by a heading: the fixture decides which facet
    // runs past ten and a name here would rot on re-capture. Matched collapsed, because an expanded
    // facet keeps the same control — the only way back — and would otherwise read as a capped one.
    const collapsed = page.locator('.munin-explorer-filters__facets > details')
      .filter({ has: page.locator(':scope > button[aria-expanded="false"]') })
      .first()
      .locator(':scope > button[aria-expanded="false"]');
    await collapsed.waitFor({ state: 'attached', timeout: findTimeout }).catch(() => {
      throw new Error('No facet on the page draws a capped value list');
    });

    // Re-anchored on the list the control names, because the presses below flip the attribute
    // matched on above: a locator holding it would stop resolving to this facet once the cap lifts.
    const controls = await collapsed.getAttribute('aria-controls');
    if (!controls) {
      throw new Error('The control names no value list at all');
    }

    const facet = page.locator('.munin-explorer-filters__facets > details')
      .filter({ has: page.locator(`:scope > button[aria-controls="${controls}"]`) });
    const control = facet.locator(':scope > button[aria-expanded]');

    const summary = facet.locator(':scope > summary');
    await summary.focus();
    await page.keyboard.press('Enter');
    await control.waitFor({ state: 'visible', timeout: findTimeout });

    const values = facet.locator(':scope > ul');

    // The control names the list it reveals, and names the one that is actually there: an
    // aria-controls pointing at an id nothing carries is a reference a screen reader drops in
    // silence.
    if (await values.getAttribute('id') !== controls) {
      throw new Error('The control names an id its facet\'s value list does not carry');
    }

    // Counted through the id rather than over every facet's rows: the others are shut and still
    // render their values, so a page-wide count never moves.
    const rows = () => values.locator(':scope > li').count();
    const rowsAre = (how, n) => page.waitForFunction(
      ([id, want, mode]) => {
        const drawn = document.getElementById(id)?.querySelectorAll(':scope > li').length;
        return mode === 'more' ? drawn > want : drawn === want;
      },
      [controls, n, how],
      { timeout: findTimeout });

    const capped = await rows();
    const offer = (await control.innerText()).replace(/\s+/g, ' ').trim();
    const promised = Number(offer.match(/\d+/)?.[0]);

    if (!Number.isInteger(promised) || promised < 1) {
      throw new Error(`The control offers no number to reveal: ${offer}`);
    }

    await control.click();
    await rowsAre('more', capped);

    // The count on the button was a promise about the list: what the press revealed has to be
    // exactly it, or the reader was told a number the panel does not have.
    const revealed = await rows() - capped;
    if (revealed !== promised) {
      throw new Error(`The control offered ${promised} more values and revealed ${revealed}`);
    }
    if (await control.getAttribute('aria-expanded') !== 'true') {
      throw new Error('The press revealed the rest and left aria-expanded false');
    }

    // And back, because the way out is the half a cap is judged on. The DOM and the component
    // have to agree twice, not once.
    await control.click();
    await rowsAre('same', capped);

    if (await control.getAttribute('aria-expanded') !== 'false') {
      throw new Error('The second press put the cap back and left aria-expanded true');
    }
    if ((await control.innerText()).replace(/\s+/g, ' ').trim() !== offer) {
      throw new Error('The control came back offering a different remainder than it began with');
    }

    // Left expanded for the scan: the revealed values are markup no other state puts on screen,
    // and axe reports no violations in what a cap is holding back.
    await control.click();
    await rowsAre('more', capped);
  },

  // The filter tree unfolded, with the guide lines drawn (Fhi.Metadata-wcbxi): axe skips what a
  // closed <details> hides, and since Fhi.Metadata-adog5 it would see nothing of the source tree
  // at all — a shut branch renders no values, so every level below the first is absent rather than
  // hidden. Utvid alle reaches both, which is why it is the one press here. Nivålinjer is
  // deliberately NOT pressed — the lines are on at first render since Fhi.Metadata-dfygj, so
  // pressing it would scan this state with them gone.
  'filters-level-lines': async page => {
    // Below the sample's 1024px breakpoint the panel is folded behind this toggle, and 320px never
    // reached the state at all (Fhi.Metadata-7484a).
    const toggle = page.locator('.munin-explorer-filters__toggle');
    await toggle.waitFor({ state: 'attached', timeout: findTimeout });
    if (await toggle.isVisible()) {
      await toggle.click();
    }

    const panel = page.locator('.munin-explorer-filters');
    await panel.waitFor({ state: 'visible', timeout: findTimeout });

    await press(panel, 'Utvid alle');

    await page
      .locator('.munin-explorer-filters[data-level-lines="true"] ul ul')
      .first()
      .waitFor({ state: 'visible', timeout: findTimeout });

    // And the branches themselves, so a press that unfolded the facets and stopped at the tree
    // leaves this state failing to arrive rather than scanning a tree that is not there.
    await page
      .locator('.munin-explorer-filters__disclosure[aria-expanded="true"]')
      .first()
      .waitFor({ state: 'visible', timeout: findTimeout });

    // And a datasamling row drawing its datakategori glyphs, on the same terms: a payload whose
    // datasamlinger carry no categories renders the tree with none of Fhi.Metadata-evoil's markup
    // in it, and axe reports no violations in what is not there.
    await page
      .locator('.munin-explorer-filters__icons')
      .first()
      .waitFor({ state: 'visible', timeout: findTimeout });

    // And a kilde row wearing its kildetype badge, for the same reason — the stub retypes one
    // kilde to biobank so there is such a row on screen at all. (Fhi.Metadata-aw203)
    await page
      .locator('.munin-explorer-filters__badge')
      .first()
      .waitFor({ state: 'visible', timeout: findTimeout });

    // And the unbroken name the 320px reflow run exists for: a re-capture without it would leave
    // that run green over a tree with nothing to wrap. (Fhi.Metadata-7484a)
    await page
      .locator('.munin-explorer-filters li > label',
        { hasText: 'Analysesett_avansert_behandling_Parkinson' })
      .first()
      .waitFor({ state: 'visible', timeout: findTimeout });

    // The Ikonforklaring legend, which Utvid alle opens with the facets: axe skips what a shut
    // <details> hides, so without the press its eighteen rows would be scanned in no state at all.
    // (Fhi.Metadata-zllxt)
    await page
      .locator('.munin-explorer-filters__legend-item')
      .first()
      .waitFor({ state: 'visible', timeout: findTimeout });
  },

  // The result count quotes the search term, and a searched code is one unbroken word. The stub
  // ignores the query and serves the same page, which is all this state needs: the count is drawn
  // from what was typed. (Fhi.Metadata-ofg1h)
  'explorer-search-code': async page => {
    const box = page.locator('input.searchbox__freetext').first();
    await box.waitFor({ state: 'visible', timeout: findTimeout });
    await box.fill('V_LMR.VARE_ADMINISTRASJONSVEI_BESKRIVELSE');
    await press(page, 'Søk');

    // On the count QUOTING it: that <p> is drawn from first paint, so waiting for the element
    // would pass on a search that never ran.
    await page.locator('.munin-explorer-results__toolbar .caption')
      .filter({ hasText: 'V_LMR.VARE_ADMINISTRASJONSVEI_BESKRIVELSE' })
      .first()
      .waitFor({ state: 'visible', timeout: findTimeout });
  },

  // The same tree with the Ikoner switch pressed, which is the one state where a facet row names
  // itself without its datakategori words: the glyphs are aria-hidden and the words stand in for
  // them, so both leave together and what is left has to name the row on its own. The badge is a
  // fact rather than decoration and is asserted still there — a press that took it with the
  // pictures would be a name losing a word, which axe cannot see. (Fhi.Metadata-kd9ts)
  'filters-node-icons-off': async page => {
    await states['filters-level-lines'](page);

    const panel = page.locator('.munin-explorer-filters');
    const control = panel.getByRole('switch', { name: 'Ikoner', exact: true });

    await control.waitFor({ state: 'visible', timeout: findTimeout });
    await control.click();

    await panel.locator('.munin-explorer-filters__icons').first()
      .waitFor({ state: 'detached', timeout: findTimeout });

    if (await panel.locator('.munin-explorer-filters__badge').count() === 0) {
      throw new Error('Turning the node icons off took the kildetype badge with them');
    }

    // And the legend goes with the pictures it explains, rather than standing over a tree that
    // draws none. (Fhi.Metadata-zllxt)
    if (await panel.locator('.munin-explorer-filters__legend').count() !== 0) {
      throw new Error('The icon legend outlived the glyphs it names');
    }
  },

  // A variable row opened. The panel under the row is the largest block of markup in the package
  // that only exists after a click — every property, the statistics block and the owner buttons.
  // It fetches, so the wait is on the region reporting itself done rather than on it appearing.
  // The row's name button is its disclosure, with the chevron inside it (Fhi.Metadata-35w0p.78).
  'variable-detail': async page => {
    const row = page.locator('button.munin-explorer-dataitem-main__name').first();
    await row.waitFor({ state: 'visible', timeout: findTimeout });
    await row.click();

    await page
      .locator('.munin-explorer-detail[aria-busy="false"]')
      .first()
      .waitFor({ state: 'visible', timeout: findTimeout });
  },

  // Every row under one name with no break in it, so each draws its code under it: the stub's 41-character code
  // and a 59-character one. Name and code both have to shrink with the column (Fhi.Metadata-l9l2n.161).
  'variables-shared-name': async page => {
    const box = page.locator('input.searchbox__freetext').first();
    await box.waitFor({ state: 'visible', timeout: findTimeout });
    await box.fill(SHARED_NAME_SEARCH);
    await press(page, 'Søk');

    await page
      .locator('ul.munin-explorer-data-list[aria-busy="false"] .munin-explorer-list-code')
      .nth(1)
      .waitFor({ state: 'visible', timeout: findTimeout });
  },

  // The autofit list scrolled to its right end, a row opened with Enter, and Tab pressed to the panel's
  // save button, «Lagre i liste» or «Fjern fra liste»: the keyboard's way to save, the row's own button
  // being tabindex -1. Needs a page that offers it: signed in, or with a list tab (Fhi.Metadata-8mscz.3).
  'variables-autofit-panel': async page => {
    await rowsArePresent(page, 'button.munin-explorer-dataitem-main__name');
    if (await page.locator('.munin-explorer-data-list__scroll').count() === 0) {
      throw new Error('the list is not autofit: variables-autofit-panel needs MuninExplorer__Features__AutofitColumns=true');
    }

    await page.locator('button.munin-explorer-dataitem-main__name').first().focus();
    await page.keyboard.press('Enter');
    await page.locator('.munin-explorer-detail[aria-busy="false"]').first().waitFor({ state: 'visible', timeout: findTimeout });
    await page.locator('.munin-explorer-data-list__scroll').first().evaluate(panel => { panel.scrollLeft = panel.scrollWidth; });

    for (let tabs = 0; tabs < 60; tabs++) {
      await page.keyboard.press('Tab');
      const saved = await page.evaluate(() => {
        const focused = document.activeElement;
        return !!focused?.closest('.munin-explorer-detail') && ['Lagre i liste', 'Fjern fra liste'].includes(focused.textContent.trim());
      });
      if (saved) return;
    }
    throw new Error('sixty presses of Tab from the opened row never reached its save button');
  },

  // The layout a host ships by default, which the samples' Development settings turn off.
  'variables-autofit-off': async page => {
    await rowsArePresent(page, 'button.munin-explorer-dataitem-main__name');
    if (await page.locator('.munin-explorer-data-list__scroll').count() > 0) {
      throw new Error('the list is autofit: variables-autofit-off needs MuninExplorer__Features__AutofitColumns=false');
    }
  },

  // The drawer opened on a row whose name has no break in it: the heading at its top only stays
  // inside 320px because Stiler's rule carries overflow-wrap: anywhere (Fhi.Metadata-yaco2).
  'variable-detail-long-name': async page => {
    const box = page.locator('input.searchbox__freetext').first();
    await box.waitFor({ state: 'visible', timeout: findTimeout });
    await box.fill(LONG_NAME_SEARCH);
    await press(page, 'Søk');

    const row = page.locator('ul.munin-explorer-data-list > li', { hasText: LONG_NAME }).first();
    await row.waitFor({ state: 'visible', timeout: findTimeout });
    await row.locator('button.munin-explorer-dataitem-main__name').click();

    await page
      .locator('.munin-explorer-meta[aria-busy="false"] > .munin-explorer-meta__heading', { hasText: LONG_NAME })
      .first()
      .waitFor({ state: 'visible', timeout: findTimeout });
  },

  // The Data tab with numbers in it — coverage, a bar per code and the figures — and the same tab
  // with the figures withheld under disclosure control, whose note replaces them (Fhi.Metadata-9mxmw).
  'variable-statistics': async page =>
    openStatistics(page, STATISTICS_SEARCH, STATISTICS_NAME, 'dl.munin-explorer-figures'),
  'variable-statistics-suppressed': async page =>
    openStatistics(page, SUPPRESSED_SEARCH, SUPPRESSED_NAME, '.munin-explorer-figures__note--suppressed'),

  // The drawer's second tab, reached the way a keyboard reader reaches it: Tab from the row's
  // name button into the tablist, then ArrowRight. A tablist nested in a disclosure is where roles and
  // the tab stop usually get dropped, and axe never sees this panel otherwise (Fhi.Metadata-l9l2n.101).
  'variable-detail-about': async page => {
    await states['variable-detail'](page);

    for (let presses = 0; presses < 12; presses++) {
      if (await page.evaluate(() => document.activeElement?.getAttribute('role') === 'tab')) break;
      await page.keyboard.press('Tab');
    }

    const data = page.getByRole('tab', { name: 'Data', exact: true }).first();
    if (!(await data.evaluate(el => el === document.activeElement && el.getAttribute('aria-selected') === 'true'))) {
      throw new Error('Tab from the row name button did not land on the selected Data tab');
    }

    await page.keyboard.press('ArrowRight');

    const about = page.getByRole('tab', { name: 'Detaljer', exact: true }).first();
    await page.locator('[role=tab][aria-selected="true"]', { hasText: 'Detaljer' })
      .first().waitFor({ state: 'visible', timeout: findTimeout });
    const panel = page.getByRole('tabpanel', { name: 'Detaljer', exact: true }).first();
    await panel.waitFor({ state: 'visible', timeout: findTimeout });

    if (await about.getAttribute('tabindex') !== '0' || await data.getAttribute('tabindex') !== '-1') {
      throw new Error('ArrowRight moved the selection but not the roving tabindex');
    }
  },

  'variable-datasamling': async page => {
    await page.setViewportSize({ width: 1440, height: 900 });
    await states['variable-detail'](page);
    await press(page, 'Vis datasamling');
    await page.locator('.munin-explorer-datasamling').waitFor({ state: 'visible', timeout: findTimeout });
  },

  // The whole variable supplies the contents nav under VariableExplorer's mirrored URL.
  'variable-whole': async page => {
    await states['variable-detail'](page);
    await press(page, 'Vis hele variabelen');
    await page.locator('.munin-explorer-whole').first()
      .waitFor({ state: 'visible', timeout: findTimeout });
  },

  // The whole-variable page as a reader reaches it, through the open row's Vis hele variabelen
  // (Fhi.Metadata-35w0p.78). Loading `?variabelId=` draws the row drill-in's `__meta__grid` instead,
  // where a fact-list measurement finds nothing and passes vacuously (Fhi.Metadata-2w7fx).
  'variable-page': async page => {
    await states['variable-detail'](page);
    await press(page, 'Vis hele variabelen');
    const fields = page.locator('.munin-explorer-whole .munin-explorer-page__fields').first();
    await fields.waitFor({ state: 'visible', timeout: findTimeout });
    const tracks = await fields.evaluate(el => getComputedStyle(el).gridTemplateColumns
      .split(' ').filter(track => track !== 'none').length);
    if (tracks < 1) {
      throw new Error('The whole-variable page drew .munin-explorer-page__fields with no grid track');
    }
  },

  // A kilde opened in the kildeutforsker. The drill-in replaces the table with `KildeView`, a
  // component the default-state scan never sees at all. It fetches too, so the same wait applies.
  'kilde-drilldown': async page => {
    const name = page.locator('button.munin-explorer-kilder__name').first();
    await name.waitFor({ state: 'visible', timeout: findTimeout });
    await name.click();

    await page
      .locator('.munin-explorer-drilldown[aria-busy="false"]')
      .first()
      .waitFor({ state: 'visible', timeout: findTimeout });
  },
  // The same drill-in scrolled past its own hero fact row, which is the only state in this file
  // where the sticky bar is on screen at all: the markup renders it hidden and the package's
  // browser module is what shows it, so axe sees none of it in any state above
  // (Fhi.Metadata-35w0p.28).
  'kilde-stuckbar': async page => {
    await states['kilde-drilldown'](page);

    const row = page.locator('.munin-explorer-page__facts').first();
    await row.waitFor({ state: 'visible', timeout: findTimeout });

    // Stepped rather than jumped: axe wants the bar on screen by the plainest route there is, and
    // whether a jump gets it there too is state-assertions.mjs's question (Fhi.Metadata-14j7i).
    // Shared with that file so the step and the overshoot cannot drift apart between the two gates.
    await scrollPast(page, await row.getAttribute('id'));

    // Waited for rather than assumed: a bar that never arrives is a state nobody entered, and axe
    // reports no violations in markup that is still display:none. The inner row, because the bar
    // itself is 0px tall and lies over the page (Stiler 79t6z).
    await page.locator('.munin-explorer-page__stuckbar--on .munin-explorer-page__stuckbar-inner')
      .first()
      .waitFor({ state: 'visible', timeout: findTimeout });
  },
  // The variable page's sticky name bar, stuck, as kilde-stuckbar is for a kilde (Fhi.Metadata-mhqx0.1).
  'variable-stuckbar': async page => {
    await states['variable-whole'](page);
    const row = page.locator('.munin-explorer-whole .munin-explorer-page__facts').first();
    await row.waitFor({ state: 'visible', timeout: findTimeout });
    await scrollPast(page, await row.getAttribute('id'));
    await page.locator('.munin-explorer-page__stuckbar--on .munin-explorer-page__stuckbar-inner')
      .first()
      .waitFor({ state: 'visible', timeout: findTimeout });
  },
  // «Skjul avgrensning» pressed on a wide screen: the panel's own fold, apart from a phone's (Fhi.Metadata-mhqx0.1).
  'variables-filters-collapsed': page => collapseFilters(page, 'button.munin-explorer-dataitem-main__name'),
  'kilder-filters-collapsed': page => collapseFilters(page, 'button.munin-explorer-kilder__name'),
  // A Kildeutforsker facet with a value ticked: its chip, the narrowed counts and the ticked box (Fhi.Metadata-mhqx0.1).
  'kilde-facet-ticked': async page => {
    await states['kilde-facets'](page);
    const box = page.locator('.munin-explorer-filters__facets > details[open] input[type=checkbox]').first();
    await box.check();
    await page.locator('.munin-explorer-filters__chip').first().waitFor({ state: 'visible', timeout: findTimeout });
  },
  // A kilde row opened on its datasamlinger. The panel only exists after a press, so everything
  // in it - the colspan cell, the nested tables, the headings and the live region - is invisible
  // to the kilder-list scan above (Fhi.Metadata-mq24y).
  'kilder-expanded': async page => {
    const toggle = page.locator('.munin-explorer-kilder__expand-toggle').first();
    await toggle.waitFor({ state: 'visible', timeout: findTimeout });
    await toggle.click();

    await page
      .locator('.munin-explorer-kilder__expanded table')
      .first()
      .waitFor({ state: 'visible', timeout: findTimeout });
  },

  // The kilde table's column picker, open, with a column turned on that the default view does not
  // draw. Two things only exist in this state: the disclosure and its toggles, and the cells of
  // the seven columns behind it - and those cells are what a column added to the header and not to
  // the body would put under the wrong heading (Fhi.Metadata-ay3zz).
  'kilder-columns': async page => {
    const picker = page.locator('.munin-explorer-header .munin-explorer-list-menu:has(> [id^="munin-explorer-columns-toggle-"])').first();
    await picker.waitFor({ state: 'visible', timeout: findTimeout });
    await picker.locator(':scope > button').click();

    // Found through the item rather than by role: the box carries no text of its own, its name
    // coming from the sibling label span, and check() rather than click() so the state is what is
    // asked for and not whatever a press toggles it to (Fhi.Metadata-f6az7).
    const toggle = picker
      .locator('.munin-explorer-list-menu__check', { hasText: 'Dataansvarlig' })
      .locator('input[type=checkbox]')
      .first();
    await toggle.waitFor({ state: 'visible', timeout: findTimeout });
    await toggle.check();

    // Attached, not visible: on a phone the table is cards and Stiler hides its header row, as in kilder-counts.
    await page
      .locator('.munin-explorer-kilder thead th', { hasText: 'Dataansvarlig' })
      .first()
      .waitFor({ state: 'attached', timeout: findTimeout });
  },

  // The kilder table with all three of its count columns drawn. Delkilder sits in the component's
  // hidden set, so the list as it loads shows two of the three, and the geometry pin on Stiler's
  // alignment rule would otherwise never measure that column at all (Fhi.Metadata-y7ilr).
  'kilder-counts': async page => {
    await rowsArePresent(page, 'button.munin-explorer-kilder__name');

    const picker = page.locator('.munin-explorer-header .munin-explorer-list-menu:has(> [id^="munin-explorer-columns-toggle-"])').first();
    await picker.waitFor({ state: 'visible', timeout: findTimeout });
    await picker.locator(':scope > button').click();

    // Through the item and not by role, for the reason kilder-columns above gives: the box carries
    // no text of its own, and check() asks for a state rather than flipping whatever is there.
    const toggle = picker
      .locator('.munin-explorer-list-menu__check', { hasText: 'Delkilder' })
      .locator('input[type=checkbox]')
      .first();
    await toggle.waitFor({ state: 'visible', timeout: findTimeout });
    await toggle.check();

    // Attached, not visible: on a phone the table is cards and Stiler hides its header row (0.1.187).
    await page
      .locator('.munin-explorer-kilder thead th', { hasText: 'Delkilder' })
      .first()
      .waitFor({ state: 'attached', timeout: findTimeout });

    // Folded again before anything is measured: this state is here for the table, and every
    // geometry assertion would otherwise be measuring a dropdown hanging open over it.
    await foldMenu(page, picker.locator(':scope > button'));
  },

  // The kilder table at its widest, every optional column on, the two share columns among them.
  // Measured at 320px, where the table has to scroll inside its own box rather than widen the page
  // (Fhi.Metadata-l9l2n.98).
  'kilder-every-column': async page => {
    await rowsArePresent(page, 'button.munin-explorer-kilder__name');

    const picker = page.locator('.munin-explorer-header .munin-explorer-list-menu:has(> [id^="munin-explorer-columns-toggle-"])').first();
    await picker.waitFor({ state: 'visible', timeout: findTimeout });
    await picker.locator(':scope > button').click();

    const toggles = picker.locator('.munin-explorer-list-menu__check input[type=checkbox]');
    await toggles.first().waitFor({ state: 'visible', timeout: findTimeout });
    // Pressed in the page: at 320px the open list hangs off the viewport's left edge
    // (Fhi.Metadata-w6lvr), where Playwright's own click refuses to land.
    for (let i = 0; i < await toggles.count(); i++) {
      await toggles.nth(i).evaluate(box => box.checked || box.click());
    }

    // Attached, not visible: under 768px the head is the cards' sort line and shows neither
    // heading (Fhi.Metadata-ulkw3), so at 320px this measures the cards with every column on.
    for (const heading of ['Kodeverk %', 'Statistikk %']) {
      await page
        .locator('.munin-explorer-kilder thead th', { hasText: heading })
        .first()
        .waitFor({ state: 'attached', timeout: findTimeout });
    }

    // Folded before anything is measured, for the reason kilder-counts gives.
    await foldMenu(page, picker.locator(':scope > button'));
    const box = await page.locator('.munin-explorer-kilder-scroll').first().getAttribute('class');
    console.log(`    kilder-every-column: ${box}`);
  },

  // The kildeutforsker's facet panel: a second facet opened from the keyboard, a value ticked
  // inside it, and then the Utvid alle / Skjul alle pair over the top. Nothing in the component
  // mirrors the folds — `open` is written once per fold press and left alone between them — so this
  // is the only place any of it is exercised at all: bUnit re-serialises the markup from the render
  // tree and never runs a browser's native <details> toggle, let alone a Blazor diff arriving over
  // one (Fhi.Metadata-co3sf, Fhi.Metadata-l9l2n.60).
  'kilde-facets': async page => {
    await rowsArePresent(page, 'button.munin-explorer-kilder__name');

    // Pressed only where it is on screen. Above the sample's 1024px sidebar breakpoint the toggle
    // is display:none and the panel is unfolded already, and a click on it there would fold the
    // very thing this state is here to scan.
    const toggle = page.locator('.munin-explorer-filters__toggle');
    if (await toggle.isVisible()) {
      await toggle.click();
    }

    const facets = page.locator('.munin-explorer-filters__facets > details');
    await facets.first().waitFor({ state: 'visible', timeout: findTimeout });

    const open = () => page.locator('.munin-explorer-filters__facets > details[open]').count();
    if (await open() !== 1) {
      throw new Error('The facet panel must open exactly one facet and fold the rest');
    }

    // Held by position, never by `:not([open])`: a locator written on the fold re-resolves on every
    // use, so the moment the press lands it names the NEXT folded facet and the wait below sits on
    // a <ul> that is hidden by design.
    const foldedIndex = await facets.evaluateAll(all => all.findIndex(facet => !facet.open));
    if (foldedIndex < 0) {
      throw new Error('The facet panel drew no folded facet to open');
    }

    const folded = facets.nth(foldedIndex);
    const values = folded.locator(':scope > ul');

    // Asserted BEFORE the press, and this is the half that matters: the values are rendered whether
    // or not the facet is open, so a host stylesheet that beats the browser's own hiding leaves 39
    // databehandlere on screen under a shut disclosure. That is how the first attempt at this panel
    // shipped 3798px of folded facet to helsedata (Fhi.Metadata-co3sf).
    if (await values.isVisible()) {
      throw new Error('A folded facet is showing its values — the disclosure is hiding nothing');
    }

    const summary = folded.locator(':scope > summary');
    await summary.focus();
    await page.keyboard.press('Enter');
    await values.waitFor({ state: 'visible', timeout: findTimeout });

    if (!await summary.evaluate(el => el === document.activeElement)) {
      throw new Error('Opening a facet moved focus away from its summary');
    }
    if (await open() !== 2) {
      throw new Error('Opening a second facet folded the one already open');
    }

    // And then a re-render over the top of it, which is the claim the component rests on: `open` is
    // written by a fold press and by nothing else, so narrowing the list cannot collapse what the
    // reader opened.
    // The wait is on the summary gaining its count, because that element comes back over the
    // circuit — the tick alone lands in the browser before Blazor has diffed anything.
    await values.locator('input[type=checkbox]').first().check();
    await folded.locator(':scope > summary .munin-explorer-filters__chosen')
      .waitFor({ state: 'visible', timeout: findTimeout });

    if (await open() !== 2) {
      throw new Error('Narrowing the list folded a facet the reader had opened');
    }

    // The chips the tick puts over the results, waited for rather than assumed: they are the newest
    // markup this state reaches, and axe reports no violations in an element that never rendered.
    await page.locator('.munin-explorer-filters__chip').first()
      .waitFor({ state: 'visible', timeout: findTimeout });

    // Utvid alle, and the trap it must not cost. A press rebuilds every disclosure under a new key
    // so the new `open` lands; every render after it has to leave them alone again. The facet
    // folded below is folded by the READER, in the browser, which is the half no test in this
    // repository can stage — bUnit's DOM cannot disagree with the render tree, and this defect is
    // that disagreement. (Fhi.Metadata-l9l2n.60)
    const total = await facets.count();
    const foldRow = page.locator('.munin-explorer-filters > .munin-explorer-filters__toolbar > button');

    // The pair through the direct-child chain Stiler's pinning rule uses, so a row emitted one
    // level deeper — which is how that rule fails, in silence — is a red run rather than a
    // screenshot nobody takes.
    if (await foldRow.count() !== 2) {
      throw new Error('The facet panel drew no Utvid alle / Skjul alle pair as a child of the panel');
    }

    const openCountIs = expected => page.waitForFunction(
      n => document.querySelectorAll('.munin-explorer-filters__facets > details[open]').length === n,
      expected,
      { timeout: findTimeout });

    await foldRow.first().click();
    await openCountIs(total);

    // Folded from the keyboard, and on the facet the panel opens by default: what the assertions
    // below turn on is the DOM disagreeing with the last `open` this component rendered.
    const first = facets.first();
    await first.locator(':scope > summary').focus();
    await page.keyboard.press('Enter');
    await openCountIs(total - 1);

    // The narrowing render, twice — the tick taken off and put back on, so the state axe finally
    // scans still has the chips in it.
    const chosen = folded.locator(':scope > summary .munin-explorer-filters__chosen');

    await values.locator('input[type=checkbox]').first().uncheck();
    await chosen.waitFor({ state: 'detached', timeout: findTimeout });

    if (await first.evaluate(el => el.open)) {
      throw new Error('Narrowing re-opened a facet the reader folded after Utvid alle');
    }

    await values.locator('input[type=checkbox]').first().check();
    await chosen.waitFor({ state: 'visible', timeout: findTimeout });

    if (await first.evaluate(el => el.open) || await open() !== total - 1) {
      throw new Error('Narrowing undid the fold the reader left after Utvid alle');
    }
  },

  // The composed explorer on /utforsker, which is the only page in either sample that draws the
  // page-level tablist. The front page mounts VariableSearch on its own, so neither the tabs nor
  // the reader's list panel appears in any state above (Fhi.Metadata-l9l2n.39).
  //
  // The wait is on a result row, not on the tablist: the tabs render before the search answers,
  // so waiting on them would scan a page whose data never arrived.
  'explorer-tabs': page => rowsArePresent(page, 'button.munin-explorer-dataitem-main__name'),

  // The same page with the second tab open. The list panel is in the DOM from the first render —
  // `hidden`, so axe skips it — and only becomes something to judge once the tab is pressed.
  'explorer-list-tab': async page => {
    await rowsArePresent(page, 'button.munin-explorer-dataitem-main__name');

    // getByRole('tab'), not 'button': an explicit role="tab" replaces the element's implicit
    // button role, so the press helper above cannot see it.
    const tab = page.getByRole('tab', { name: 'Variabelliste', exact: true }).first();
    await tab.waitFor({ state: 'visible', timeout: findTimeout });
    await tab.click();

    // The saved list's own box, not `.munin-explorer-data-list`: the results panel has one of
    // those too, and it is still the visible panel until the server has answered the press.
    await page
      .locator('[role=tabpanel]:not([hidden]) .munin-explorer-list-scroll')
      .first()
      .waitFor({ state: 'visible', timeout: findTimeout });
  },

  // «Lagre disse variablene» on 250 hits: the question 200 or more asks first.
  'explorer-save-all-confirm': async page => {
    await rowsArePresent(page, 'button.munin-explorer-dataitem-main__name');
    await page.locator('input.searchbox__freetext').first().fill(SAVE_ALL_CONFIRM_SEARCH);
    await press(page, 'Søk');
    await page.locator('.munin-explorer-results__toolbar', { hasText: '250' }).first().waitFor({ timeout: findTimeout });
    await page.locator('button[id^=munin-explorer-save-all-]:not([aria-disabled])').waitFor({ timeout: findTimeout });
    await press(page, 'Lagre disse variablene');
    await page.getByRole('button', { name: 'Ja, lagre dem', exact: true }).waitFor({ state: 'visible', timeout: findTimeout });
  },

  // The captured 18289 hits: more than the API returns, so the press asks the reader to narrow it.
  'explorer-save-all-too-many': async page => {
    await rowsArePresent(page, 'button.munin-explorer-dataitem-main__name');
    await page.locator('button[id^=munin-explorer-save-all-]:not([aria-disabled])').waitFor({ timeout: findTimeout });
    await press(page, 'Lagre disse variablene');
    await page.getByRole('alert').filter({ hasText: 'Begrens utvalget' }).waitFor({ state: 'visible', timeout: findTimeout });
  },

  // A result small enough to save at once: Lagret, the status line, and Fjern fra liste on every row.
  'explorer-saved-all': async page => {
    await rowsArePresent(page, 'button.munin-explorer-dataitem-main__name');
    const box = page.locator('input.searchbox__freetext').first();
    await box.fill(SAVE_ALL_SEARCH);
    await press(page, 'Søk');
    // A press while the search is still fetching is ignored by design, so wait for its rows first.
    await page.locator('.munin-explorer-results__toolbar', { hasText: SAVE_ALL_SEARCH }).first().waitFor({ timeout: findTimeout });
    await page.locator('button[id^=munin-explorer-save-all-]:not([aria-disabled])').waitFor({ timeout: findTimeout });
    await page.getByRole('button', { name: 'Lagre disse variablene', exact: true }).click();
    await page.getByRole('status').filter({ hasText: /lagret i|allerede i/ }).waitFor({ state: 'visible', timeout: findTimeout });
    // Every row's save has to hold after the read-back, or this scans rows that offer to save again.
    await page.waitForFunction(() => {
      const buttons = [...document.querySelectorAll('.munin-explorer-dataitem-main__save button')];
      return buttons.length > 0 && buttons.every(b => b.textContent.trim() === 'Fjern fra liste');
    }, null, { timeout: findTimeout });
  },

  // A saved list's row opened into the variable's panel, which spans the table (ADO 121586).
  'list-row-panel': async page => {
    await states['explorer-list-tab'](page);

    const name = page.locator('[role=tabpanel]:not([hidden]) th[scope=row] button').first();
    await name.waitFor({ state: 'visible', timeout: findTimeout });
    await name.click();

    await page
      .locator('[role=tabpanel]:not([hidden]) .munin-explorer-detail[aria-busy="false"] [role=tablist]')
      .first()
      .waitFor({ state: 'visible', timeout: findTimeout });

    // A code table inside the list's own table, which the list's cell rules must leave alone.
    const panel = page.locator('[role=tabpanel]:not([hidden]) .munin-explorer-detail').first();
    await panel.getByRole('button', { name: /Vis alle/ }).first().click();
    await panel.locator('table.munin-explorer-codes__table').first()
      .waitFor({ state: 'visible', timeout: findTimeout });
  },

  // Action controls must remain clickable beside the saved list's column picker (ADO 122180).
  'list-actions-menu': async page => {
    await states['explorer-list-tab'](page);
    await press(page, 'Flere valg');
    await page.getByRole('button', { name: 'Tøm liste', exact: true })
      .waitFor({ state: 'visible', timeout: findTimeout });
  },

  // The picker opened, then a menu: one menu at a time, so opening «Flere valg» shuts «Kolonner» (Fhi.Metadata-mhqx0.8).
  'list-actions-and-columns': async page => {
    await states['explorer-list-tab'](page);
    await openThenFoldColumnsOnPhone(page);
    await press(page, 'Flere valg');
    await page.getByRole('button', { name: 'Tøm liste', exact: true })
      .waitFor({ state: 'visible', timeout: findTimeout });
  },

  // «Last ned utvalg» open beside «Kolonner»: menu rows, their hints and the check row (Fhi.Metadata-ht2gj).
  'search-download-open': async page => {
    await rowsArePresent(page, 'button.munin-explorer-dataitem-main__name');
    await page.locator('.munin-explorer-header__actions > .munin-explorer-list-menu > button').first().click();
    await page.getByRole('button', { name: 'Excel', exact: true })
      .waitFor({ state: 'visible', timeout: findTimeout });
  },

  // As above: opening «Last ned» shuts «Kolonner» first.
  'list-download-and-columns': async page => {
    await states['explorer-list-tab'](page);
    await openThenFoldColumnsOnPhone(page);
    await press(page, 'Last ned');
    await page.getByRole('button', { name: 'Excel', exact: true })
      .waitFor({ state: 'visible', timeout: findTimeout });
  },

  // The opened row's "Mine notater" tab: the notes field, its counter and its status line.
  'list-row-notes': async page => {
    await states['list-row-panel'](page);

    const panel = page.locator('[role=tabpanel]:not([hidden]) .munin-explorer-detail').first();
    await panel.getByRole('tab', { name: 'Mine notater', exact: true }).click();
    await panel.getByRole('textbox', { name: 'Egne notater', exact: true })
      .waitFor({ state: 'visible', timeout: findTimeout });
  },

  // The opened row with the code picker switched off, the shape a host ships by default (Fhi.Metadata-l9l2n.172): one
  // labelled field and its hint. Fails as tooling if the picker is there, since then this scans the wrong shape.
  'list-row-picker-off': async page => {
    await states['list-row-panel'](page);

    const panel = page.locator('[role=tabpanel]:not([hidden]) .munin-explorer-detail').first();
    await panel.getByRole('textbox', { name: 'Ønskede data', exact: true })
      .waitFor({ state: 'visible', timeout: findTimeout });
    if (await panel.getByRole('button', { name: 'Velg fra kodelisten', exact: true }).count() > 0) {
      throw new Error('the code picker is offered: list-row-picker-off needs MuninExplorer__Features__CodePicker=false');
    }
  },

  // A signed-out reader's list in the browser (Fhi.Metadata-emsc0.3.12): one row saved from its open panel, then the
  // list tab with that row drawn. Needs Sample__SignedOut=true and CodePicker on (Development has it; the gates also
  // set MuninExplorer__Features__CodePicker=true), and fails as tooling without them, since it would scan the signed-in list.
  'list-browser-list': async page => {
    await rowsArePresent(page, 'button.munin-explorer-dataitem-main__name');

    // Waits for the detail before pressing save, so the press lands on the settled panel; the scan is of the list tab after it.
    await states['variable-detail'](page);
    const save = page.locator('.munin-explorer-detail button[aria-pressed]').first();
    await save.waitFor({ state: 'visible', timeout: findTimeout });
    await save.click();
    await page.locator('.munin-explorer-detail button[aria-pressed="true"]').first()
      .waitFor({ state: 'visible', timeout: findTimeout });

    const tab = page.getByRole('tab', { name: 'Variabelliste', exact: true }).first();
    await tab.waitFor({ state: 'visible', timeout: findTimeout });
    await tab.click();

    const list = page.locator('[role=tabpanel]:not([hidden])').first();
    await list.locator('table.munin-explorer-data-list tbody th[scope=row]').first()
      .waitFor({ state: 'visible', timeout: findTimeout });
    if (await list.getByText('Listen er lagret bare i denne nettleseren', { exact: false }).count() === 0) {
      throw new Error('no browser list on the tab: list-browser-list needs Sample__SignedOut=true and MuninExplorer:Features:CodePicker on');
    }
  },

  // The browser list's share open with its code. On the way, a Tab while the share is held must keep the reader where
  // Tab took them, and reopening must put focus on the code (Fhi.Metadata-emsc0.3.19). Needs STUB_BASE, the stub the
  // host reads; a failed focus check throws StateDefect, which axe-scan reports as a finding.
  'list-browser-list-share': async page => {
    await states['list-browser-list'](page);
    const stub = process.env.STUB_BASE;
    if (!stub) {
      throw new Error('list-browser-list-share needs STUB_BASE, the stub the host reads, to hold the share');
    }
    const hold = await fetch(`${stub}/__stub/hold-next?path=/api/explorer/lists/share&ms=3000`, { method: 'POST' });
    if (!hold.ok) {
      throw new Error(`the stub refused to hold the share: ${hold.status}`);
    }

    const list = page.locator('[role=tabpanel]:not([hidden])').first();
    const share = list.locator('button[id^="munin-explorer-share-toggle-"]').first();
    const code = list.locator('input[id^="munin-explorer-share-code-"]').first();
    const focused = () => page.evaluate(() => document.activeElement?.id ?? '');

    await share.click();
    await page.keyboard.press('Tab');
    const movedTo = await focused();
    if (movedTo.startsWith('munin-explorer-share-')) {
      throw new Error(`Tab from «Del liste» did not leave it (focus on «${movedTo}»), so the check below means nothing`);
    }
    await code.waitFor({ state: 'visible', timeout: findTimeout });
    await page.waitForTimeout(1000);
    if (await focused() !== movedTo) {
      throw new StateDefect(`the share took focus from «${movedTo}» to «${await focused()}» after the reader moved on`, ['2.4.3']);
    }

    await share.click();
    await code.waitFor({ state: 'detached', timeout: findTimeout });
    await share.click();
    await page.waitForFunction(() => document.activeElement?.id?.startsWith('munin-explorer-share-code-') === true, null,
      { timeout: findTimeout }).catch(async () => {
      throw new StateDefect(`«Del liste» pressed again left focus on «${await focused()}», not on the code`, ['2.4.3']);
    });
  },

  // Signed in with rows in the browser (Fhi.Metadata-emsc0.3.16): the carry-over offer pressed and refused, so the list
  // tab draws the offer, the sentence naming the refused rows and «Fjern disse radene». carry-over-fixture.mjs seeds
  // the rows; the stub refuses its reserved variable. Either control missing is TOOLING, never a clean scan.
  'list-carry-over-refused': async page => {
    await rowsArePresent(page, 'button.munin-explorer-dataitem-main__name');
    await page.evaluate(([key, value]) => localStorage.setItem(key, value), [BROWSER_LIST_KEY, browserList]);
    await page.reload();
    await states['explorer-list-tab'](page);

    const list = page.locator('[role=tabpanel]:not([hidden])').first();
    const offer = list.getByRole('button', { name: 'Lagre i Mine variabellister', exact: true });
    await offer.waitFor({ state: 'visible', timeout: findTimeout }).catch(() => {
      throw new Error('no carry-over offer on the list tab: list-carry-over-refused needs a signed-in host with CodePicker on, '
        + 'and the seeded list in the package\'s current storage shape (carry-over-fixture.mjs)');
    });
    await offer.click();

    const remove = list.getByRole('button', { name: 'Fjern disse radene', exact: true });
    await remove.waitFor({ state: 'visible', timeout: findTimeout }).catch(() => {
      throw new Error('no refusal with «Fjern disse radene»: the stub did not refuse the add, or the view drew no refusal');
    });
    const sentence = await remove.getAttribute('aria-describedby');
    await page.locator(`[id="${sentence}"]`).filter({ hasText: /\S/ }).waitFor({ state: 'visible', timeout: findTimeout }).catch(() => {
      throw new Error('«Fjern disse radene» is drawn without the sentence that names the refused rows');
    });
    if (!await offer.isVisible()) {
      throw new Error('the carry-over offer is gone after the refusal: list-carry-over-refused scans the two together');
    }
  },

  // A shared list's link whose lookup fails, and its retry pressed and failing again: the sentence with the button that
  // tries the code again, focus still on it (Fhi.Metadata-l9l2n.270). Opened with ?delekode= the stub answers with a 500.
  'list-shared-failed': async page => {
    const list = page.locator('[role=tabpanel]:not([hidden])').first();
    const alert = list.getByRole('alert').filter({ hasText: 'Kunne ikke åpne den delte listen nå' });
    const retry = alert.getByRole('button', { name: 'Prøv å åpne listen på nytt', exact: true });
    await retry.waitFor({ state: 'visible', timeout: findTimeout }).catch(() => {
      throw new Error('no failed shared list with a retry: list-shared-failed needs ?delekode= with the code the stub refuses');
    });
    // The failure reads the same before and after, so the press is proven by the sentence that stands between them.
    await list.evaluate(panel => {
      window.__sharedRetryOut = false;
      new MutationObserver(() => {
        window.__sharedRetryOut ||= [...panel.querySelectorAll('[role=alert]')].some(a => a.textContent.includes('Prøver igjen'));
      }).observe(panel, { childList: true, subtree: true, characterData: true });
    });
    await retry.click();
    await page.waitForFunction(() => window.__sharedRetryOut, null, { timeout: findTimeout }).catch(() => {
      throw new Error('the retry was pressed and never said «Prøver igjen …»: list-shared-failed would scan the first failure');
    });
    await retry.and(page.locator('[aria-disabled="false"], :not([aria-disabled])')).waitFor({ state: 'visible', timeout: findTimeout });
    if (!await retry.evaluate(button => document.activeElement === button)) {
      throw new StateDefect('a retry that failed again took focus from its button', ['2.4.3']);
    }
  },

  // A new list refused at Munin's list quota (Fhi.Metadata-oiips.61): the create form open, its name kept, and the
  // alert saying the limit. The stub refuses the reserved name with Munin's 409; no sentence is TOOLING, not a clean scan.
  'list-create-refused': async page => {
    await states['explorer-list-tab'](page);

    const list = page.locator('[role=tabpanel]:not([hidden])').first();
    await list.locator('button[id^="munin-explorer-create-toggle-"]').first().click();
    const name = list.locator('input[id^="munin-explorer-new-list-"]').first();
    await name.waitFor({ state: 'visible', timeout: findTimeout });
    await name.fill(QUOTA_LIST_NAME);
    await name.dispatchEvent('change');
    await list.getByRole('button', { name: 'Opprett liste', exact: true }).click();

    await list.getByRole('alert').filter({ hasText: 'høyst 50 lister' }).waitFor({ state: 'visible', timeout: findTimeout })
      .catch(() => {
        throw new Error('no quota sentence after the refused create: the stub did not answer 409 list-limit, or the view drew none');
      });
    if (await name.inputValue() !== QUOTA_LIST_NAME) {
      throw new Error('the refused create emptied the name field: list-create-refused scans the form with the name kept');
    }
  },

  // The imported list picked, so its notice of what did not come over is drawn: two rows not found, one with a code that
  // has no break in it, a duplicate, the skipped row named from the page, and «Fjern» and «Skjul» (Fhi.Metadata-9huq2.42).
  'list-import-notice': async page => {
    await states['explorer-list-tab'](page);

    const list = page.locator('[role=tabpanel]:not([hidden])').first();
    // By its id: the option's text carries the list's count, which the page read changes.
    await list.locator('label', { hasText: 'Velg liste' }).locator('select').selectOption(IMPORTED_LIST_ID);
    const notice = list.locator('section.munin-explorer-list-import');
    await notice.waitFor({ state: 'visible', timeout: findTimeout }).catch(() => {
      throw new Error('no import notice after picking the imported list: the stub served no report, or the view drew none');
    });
    await notice.getByText(LONG_IMPORT_CODE, { exact: true }).waitFor({ state: 'visible', timeout: findTimeout });
    await notice.getByText('Variabelen er allerede på listen.').waitFor({ state: 'visible', timeout: findTimeout });
    await notice.getByText(SKIPPED_ROW_NAME).waitFor({ state: 'visible', timeout: findTimeout }).catch(() => {
      throw new Error('the skipped row is not named from the page: the list\'s rows did not load under the notice, '
        + 'or an earlier state in this shard removed its variable from my-list-variables.json');
    });
  },

  // «Velg liste» as the searchable picker, its panel open, a search typed and the arrow keys on a list, so the dialog,
  // the combobox, the listbox and an active option are all scanned. Needs the gate's padded stub (Fhi.Metadata-9huq2.52).
  'list-picker-open': async page => {
    await states['explorer-list-tab'](page);

    const list = page.locator('[role=tabpanel]:not([hidden])').first();
    const button = list.locator('.munin-explorer-list-picker__button');
    await button.waitFor({ state: 'visible', timeout: findTimeout }).catch(() => {
      throw new Error('no list picker button: the stub served under 8 lists (STUB_MY_LISTS_PAD), or ListPicker is off');
    });
    await button.click();
    const search = list.getByRole('combobox', { name: 'Søk i listene dine' });
    await search.waitFor({ state: 'visible', timeout: findTimeout });
    await search.fill('a');
    // The panel is drawn on the server: the key waits until its options are there to move through.
    await list.locator('[role=listbox] [role=option]').first().waitFor({ state: 'visible', timeout: findTimeout });
    await search.press('ArrowDown');
    await list.locator('.munin-explorer-list-picker__option--active').waitFor({ state: 'visible', timeout: findTimeout })
      .catch(() => { throw new Error('ArrowDown in the search field made no option active'); });
    // Both start from the dropdown; a pass that opens the state on a phone already has the sheet over the button.
    if ((page.viewportSize()?.width ?? 1280) >= 480) {
      await pickerPressHolds(page, list, button, search);
      await pickerSheetHolds(page, list, button, search);
    }
  },

  // The two fields that filter as they are typed, each open and empty, for check-component-state.sh to type into through a
  // delayed circuit. Both need that pass's own stub: 8 lists or more, and a code list over 200 (Fhi.Metadata-l9l2n.237).
  'list-picker-typing': async page => {
    await states['explorer-list-tab'](page);

    const list = page.locator('[role=tabpanel]:not([hidden])').first();
    await list.locator('.munin-explorer-list-picker__button').click({ timeout: findTimeout }).catch(() => {
      throw new Error('no list picker button: the stub served under 8 lists (STUB_MY_LISTS_PAD), or ListPicker is off');
    });
    await list.getByRole('combobox', { name: 'Søk i listene dine' }).waitFor({ state: 'visible', timeout: findTimeout });
  },
  'code-picker-typing': async page => {
    await states['explorer-list-tab'](page);
    await page.locator('[role=tabpanel]:not([hidden]) th[scope=row] button').first().click({ timeout: findTimeout });

    const panel = page.locator('[role=tabpanel]:not([hidden]) .munin-explorer-detail').first();
    await panel.getByRole('button', { name: 'Velg fra kodelisten', exact: true }).click();
    await panel.getByRole('searchbox', { name: 'Søk på kode eller navn' })
      .waitFor({ state: 'visible', timeout: findTimeout }).catch(() => {
        throw new Error('the code picker has no search field: the stub served a short list (STUB_LARGE_CODES)');
      });
  },

  // The fields sent on Enter, for typing on straight after it (state-assertions.mjs, Fhi.Metadata-l9l2n.255).
  'kilde-facet-typing': async page => {
    await rowsArePresent(page, 'button.munin-explorer-dataitem-main__name');
    await page.getByRole('searchbox', { name: 'Søk i Kilde', exact: true }).waitFor({ state: 'visible', timeout: findTimeout });
  },
  'kilder-facet-typing': async page => {
    await rowsArePresent(page, 'button.munin-explorer-kilder__name');
    const facet = page.locator('.munin-explorer-filters details', { has: page.locator('summary', { hasText: 'Databehandler' }) });
    if (!await facet.evaluate(details => details.open)) await facet.locator('summary').click();
    await facet.getByRole('textbox', { name: 'Søk i Databehandler', exact: true })
      .waitFor({ state: 'visible', timeout: findTimeout }).catch(() => {
        throw new Error('the Databehandler facet has no search field: the stub served 10 or fewer (STUB_LONG_FACET)');
      });
  },
  'mesh-typing': async page => {
    await openAdvancedSearch(page);
    await chooseConditionField(page, 1, 'mesh', 'searchbox', 'Betingelse 1 Søk etter emneord');
  },
  'condition-text-typing': async page => {
    await openAdvancedSearch(page);
    await conditionControl(page, 'textbox', 'Betingelse 1 Verdi').waitFor({ state: 'visible', timeout: findTimeout });
  },

  // The opened row's code picker on «Ønskede data»: the first code's branch opened and one code under it ticked, so a
  // nested level, a half-ticked parent and the summary are all scanned (Fhi.Metadata-9huq2.14).
  'list-row-picker': async page => {
    await states['list-row-panel'](page);

    const panel = page.locator('[role=tabpanel]:not([hidden]) .munin-explorer-detail').first();
    await panel.getByRole('button', { name: 'Velg fra kodelisten', exact: true }).click();
    const picker = panel.getByRole('group', { name: 'Ønskede verdier', exact: true });
    const first = picker.getByRole('treeitem').first();
    await first.waitFor({ state: 'visible', timeout: findTimeout });
    await first.focus();
    await first.press('ArrowRight');
    const child = first.getByRole('treeitem').first();
    await child.waitFor({ state: 'visible', timeout: findTimeout });
    await first.press('ArrowRight');
    await child.press('Space');
    await first.and(page.locator('[aria-checked=mixed]')).waitFor({ state: 'attached', timeout: findTimeout });
    await picker.getByRole('button', { name: /^Vis .* i treet$/ }).first().waitFor({ state: 'visible', timeout: findTimeout });
  },
};
