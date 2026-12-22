// What the hostile host is measured against, and the one file to read before quoting a green run.
//
// Each entry is a function that runs INSIDE the page and returns `null` when it holds or a string
// describing what it measured when it does not. They are handed to Playwright's page.evaluate, so
// they must be self-contained: no imports, no closures over anything in this module. page.evaluate
// takes exactly ONE argument, so every body takes the same `{ mount, header }` object — passing
// two selectors as two parameters fails at run time with "Too many arguments".
//
// WHY GEOMETRY AT ALL. Four layout defects reached a branch on 2026-09-03 having passed 1317 unit
// tests and eight axe states. Every one of them was found by a human with getBoundingClientRect —
// content past the viewport, children laid out side by side instead of stacked, an element
// carrying `hidden` that still had a box. axe was green through all four, and axe was right to be:
// none of them is an accessibility rule violation. They are shape.
//
// INVARIANT vs PIN, and why the distinction is written into the data rather than the prose.
// A suite written only against four known defects passes the moment those four are fixed and
// catches nothing afterwards — it is a changelog with an exit code. So each assertion declares
// which it is:
//
//   kind: 'invariant' — a property of any correct rendering, which nothing about the four defects
//                       is baked into. These are the ones that can catch a defect nobody has seen
//                       yet, and they are the reason this file is worth running.
//   kind: 'pin'       — a replay of a specific defect. It cannot catch anything new by
//                       construction. It is here because the composition that produced it is
//                       still the composition we ship, and because a pin fails with a much more
//                       useful message than the invariant that would also have caught it.
//
// Ten of the twenty-two below are invariants. Pins now outnumber them by two: prefer an invariant for the next.
//
// A pin may also declare `states: [...]` — the states from axe-states.mjs whose page can contain
// its defect at all; elsewhere geometry-scan.mjs prints it as inapplicable rather than failing on
// "nothing was measured". Invariants never declare one. (Fhi.Metadata-fih3y)
//
// And `from: <px>`: the narrowest viewport the pin measures at; below it geometry-scan.mjs prints n/a. (Fhi.Metadata-8mscz.8)
//
// And `gates: [...]`: states entered by pressing what the pin measures. When one cannot be entered,
// the pin is measured on the page it stopped on, and only a failure there makes it a finding.

/** The component's own root. Everything measured is inside it or is the host chrome around it. */
const MOUNT = '.munin-explorer';

/** helsedata's header: `position: absolute; top: 0`, with a 64px content row inside it. */
const HEADER = '.main-header';

/** The single argument every body receives — page.evaluate accepts exactly one. */
export const selectors = { mount: MOUNT, header: HEADER };

export const assertions = [
  {
    name: 'saved-list menu controls receive pointer input',
    kind: 'pin',
    states: ['list-actions-menu', 'list-actions-and-columns', 'list-download-and-columns', 'search-download-open'],
    body: () => {
      const panels = [...document.querySelectorAll('.munin-explorer-list-menu__panel:not([hidden])')]
        .filter(panel => panel.getBoundingClientRect().width > 0);
      if (panels.length === 0) return 'no open saved-list menu was measured';
      const scroll = { left: window.scrollX, top: window.scrollY };
      try {
        for (const panel of panels) {
          panel.scrollIntoView({ block: 'center', behavior: 'instant' });
          for (const control of panel.querySelectorAll('button, input')) {
            // A control drawn nowhere takes no press to cover: «Lukk» outside a phone's sheet (Fhi.Metadata-mhqx0.8).
            if (control.getClientRects().length === 0) continue;
            const box = control.getBoundingClientRect();
            for (const fraction of [0.1, 0.5, 0.9]) {
              const hit = document.elementFromPoint(box.left + box.width * fraction, box.top + box.height / 2);
              if (hit && control.contains(hit)) continue;
              return `${control.textContent.trim() || control.type} is covered by ${hit?.className ?? 'the viewport'}`;
            }
          }
        }
        return null;
      } finally {
        window.scrollTo({ ...scroll, behavior: 'instant' });
      }
    },
  },
  {
    name: "a menu row's label starts beside its checkbox, not under it",
    kind: 'pin',
    // The states with a checkbox row open: «Ta med kodeverk» in both downloads, and «Kolonner» on /kilder. A wrapped
    // label stays inside the mount, so no box check sees it come back (Fhi.Metadata-l9l2n.176, Fhi.Metadata-l9l2n.232).
    states: ['list-download-and-columns', 'search-download-open', 'kilder-columns'],
    body: () => {
      const at = `at ${Math.round(window.innerWidth)}px`;
      const rows = [...document.querySelectorAll('.munin-explorer-list-menu__panel:not([hidden]) .munin-explorer-list-menu__check')]
        .filter(row => row.getClientRects().length > 0);
      if (rows.length === 0) return 'no open menu row with a checkbox was measured';
      for (const row of rows) {
        const input = row.querySelector(':scope > input[type=checkbox]');
        const box = input?.getBoundingClientRect();
        const label = (row.textContent ?? '').trim();
        if (!box || box.width === 0) return `${at} the row "${label}" has no checkbox with a box — nothing was measured`;
        // The text after the input, per line: the bounding box would hide which line went under it.
        const range = document.createRange();
        range.setStartAfter(input);
        range.setEnd(row, row.childNodes.length);
        const lines = [...range.getClientRects()].filter(line => line.width > 0 && line.height > 0);
        if (lines.length === 0) return `${at} the row "${label}" has no text box — nothing was measured`;
        const left = Math.min(...lines.map(line => line.left));
        if (left < box.right - 0.5) {
          return `${at} "${label}" has text starting at ${left.toFixed(1)}, under its checkbox, which ends at ${box.right.toFixed(1)}`;
        }
        const first = lines.reduce((top, line) => (line.top < top.top ? line : top));
        if (first.bottom <= box.top + 0.5 || first.top >= box.bottom - 0.5) {
          return `${at} "${label}" starts its first line at ${first.top.toFixed(1)}..${first.bottom.toFixed(1)}, ` +
            `off its checkbox's row ${box.top.toFixed(1)}..${box.bottom.toFixed(1)}`;
        }
      }
      return null;
    },
  },

  {
    name: 'no horizontal overflow',
    kind: 'invariant',
    // The plainest statement of "it fits", and the one that does not care WHY it did not. Defect
    // 3 was found this way (1758px of content in a 1675px viewport) but nothing about defect 3 is
    // encoded here: any future element that is too wide for the page fails this line, at whichever
    // width it stops fitting. Run at several widths because a grid that fits at 1689 can overflow
    // at 1024, which is where the 384px filter column starts costing real room.
    body: () => {
      const d = document.documentElement;
      if (d.scrollWidth <= d.clientWidth) return null;

      // Named, because the numbers alone leave the reader of a failed run to find the element
      // themselves - and on a runner with other fonts that is a page they cannot open.
      const past = [...document.querySelectorAll('*')]
        .map(el => [el, el.getBoundingClientRect()])
        .filter(([, box]) => box.width > 0 && box.right > d.clientWidth + 0.5)
        .sort((one, other) => other[1].right - one[1].right)
        .slice(0, 3)
        .map(([el, box]) => `${el.tagName.toLowerCase()}${el.id ? '#' + el.id : ''}` +
          `${typeof el.className === 'string' && el.className ? '.' + el.className.trim().split(/\s+/).join('.') : ''}` +
          ` ${Math.round(box.left)}..${Math.round(box.right)}`);

      return `document scrollWidth ${d.scrollWidth} > clientWidth ${d.clientWidth}` +
        (past.length > 0 ? `; widest past the edge: ${past.join(' | ')}` : '');
    },
  },

  {
    name: 'the component stays inside the box the host gave it',
    kind: 'invariant',
    // Stronger than the document check above, and it catches what that one misses: an ancestor
    // with `overflow: hidden` or `overflow-y: auto` absorbs a too-wide child, so the document
    // stops scrolling sideways while the content is still clipped and unreachable. The filter
    // panel is exactly such an ancestor above 1024px. Nothing here names a component or a class:
    // it asks every visible element under the mount to be within the mount's own content box, or
    // within the viewport for what sits in an open popover.
    //
    // The tolerance is 1px for subpixel rounding — a 1487.98px child of a 1488px box is not a
    // defect, and reporting it as one would make this file the boy who cried overflow.
    //
    // A declared scroll box — role=region, tabindex=0, scrollable overflow-x — is measured AGAINST
    // rather than skipped: getBoundingClientRect reports a child of a scroll container where it
    // sits in the scrollable content, not where it is clipped, so a child of any correct one reads
    // as outside the mount. tabindex is the gate; the box itself still answers to the mount.
    // (Fhi.Metadata-fih3y)
    body: ({ mount: mountSel }) => {
      const mount = document.querySelector(mountSel);
      if (!mount) return `no ${mountSel} on the page — nothing was measured`;
      const box = mount.getBoundingClientRect();
      const tolerance = 1;
      for (const el of mount.querySelectorAll('*')) {
        const r = el.getBoundingClientRect();
        if (r.width === 0 && r.height === 0) continue;
        // Invisible ancestors retain descendant rectangles. The bounds check measures painted
        // content; document overflow is checked independently even when its cause is transparent.
        if (!el.checkVisibility({ checkOpacity: true, checkVisibilityCSS: true })) continue;
        // An open popover is in the top layer and placed against the viewport, so it and its
        // contents answer to the viewport; a fixed element outside one is still skipped. (Fhi.Metadata-l9l2n.168)
        const inPopover = el.closest(':popover-open') !== null;
        const style = getComputedStyle(el);
        // Deliberately out of the flow, placed against the viewport rather than the mount.
        if (!inPopover && style.position === 'fixed') continue;
        // Entirely to the left of the viewport: the visually-hidden idiom, and Stiler's own
        // `.screenreader-only` is `position: absolute; left: -10000px`. Off-canvas on purpose is
        // not overflow, and there is no way to overflow a container by being at -9875.
        if (r.right <= 0) continue;
        // Inside a scroll region the reader can reach, the box to fit is that region's scrollable
        // extent — see the note above. The region itself is not exempt.
        const scroller = nearestReachableScroller(el);
        const bounds = scroller !== null ? scrollableBounds(scroller)
          : inPopover ? { left: 0, right: window.innerWidth } : box;
        if (r.right > bounds.right + tolerance || r.left < bounds.left - tolerance) {
          const whose = scroller !== null ? `${describe(scroller)}'s scrollable`
            : inPopover ? "the viewport's" : "the mount's";
          return `${describe(el)} spans ${Math.round(r.left)}..${Math.round(r.right)}, ` +
            `outside ${whose} ${Math.round(bounds.left)}..${Math.round(bounds.right)}`;
        }
      }
      return null;

      // Strictly between the element and the mount, so the mount's own overflow — the host's
      // business, not the package's — exempts nothing.
      function nearestReachableScroller(el) {
        for (let p = el.parentElement; p && p !== mount; p = p.parentElement) {
          if (p.getAttribute('role') !== 'region') continue;
          if (p.getAttribute('tabindex') !== '0') continue;
          const overflowX = getComputedStyle(p).overflowX;
          if (overflowX === 'auto' || overflowX === 'scroll') return p;
        }
        return null;
      }

      // Where the scrollable content begins and ends in viewport coordinates, which is the frame
      // a child's own rect is already reported in: the padding edge, shifted by whatever is
      // scrolled out of view, and as wide as there is content to scroll.
      function scrollableBounds(p) {
        const rect = p.getBoundingClientRect();
        const left = rect.left + p.clientLeft - p.scrollLeft;
        return { left, right: left + p.scrollWidth };
      }

      function describe(el) {
        const cls = typeof el.className === 'string' && el.className
          ? '.' + el.className.trim().split(/\s+/).join('.')
          : '';
        return `${el.tagName.toLowerCase()}${cls}`;
      }
    },
  },

  {
    name: 'hidden means hidden',
    kind: 'invariant',
    // The general form of defect 2. The browser's `[hidden] { display: none }` is a USER-AGENT
    // rule and loses to any author rule of equal specificity — Stiler's normalise block carries a
    // bare `div { display: block }`, so every hidden <div> on helsedata.no is visible. That is not
    // a fact about tab panels: it applies to every element this package will ever mark hidden, and
    // this assertion is written against the attribute rather than against the panels.
    //
    // Measured rather than computed from the style: an element can be display:none through a
    // parent, and a box of zero area is the thing that actually matters to a reader.
    //
    // A host may un-hide on purpose; scripts/hidden-on-purpose.mjs says how that is told, and
    // tab-stop-scan.mjs asks it the same way (Fhi.Metadata-fih3y, Fhi.Metadata-w8sms).
    body: ({ mount: mountSel }) => {
      const unhiddenOnPurpose = window.__muninUnhiddenOnPurpose;
      if (typeof unhiddenOnPurpose !== 'function') {
        throw new Error('hidden-on-purpose.mjs was not installed on this page');
      }
      const mount = document.querySelector(mountSel);
      if (!mount) return `no ${mountSel} on the page — nothing was measured`;
      for (const el of mount.querySelectorAll('[hidden]')) {
        const r = el.getBoundingClientRect();
        if (r.width * r.height === 0) continue;
        if (unhiddenOnPurpose(el)) continue;
        return `${el.tagName.toLowerCase()}${el.id ? '#' + el.id : ''} carries [hidden] and ` +
          `still has a ${Math.round(r.width)}x${Math.round(r.height)} box`;
      }
      return null;
    },
  },

  {
    name: 'nothing the reader can press is under the host header',
    kind: 'invariant',
    // The general form of defect 1, which was the tablist rendering at document top 0 with 64px of
    // helsedata's header over it. The header is `position: absolute; top: 0`, so it takes no space
    // in flow and the page's first 64px are underneath it — at scroll offset 0 anything there is
    // covered.
    //
    // Written against every visible control rather than against the tablist: what moves to the top
    // of the component next is not knowable from here, and a rule naming the tablist would have to
    // be rewritten by whoever breaks it. Interactive elements only, because a heading half under
    // the header is ugly and a button half under it is broken.
    body: ({ mount: mountSel, header: headerSel }) => {
      const header = document.querySelector(headerSel);
      if (!header) return `no ${headerSel} on the page — the host chrome did not render`;
      const mount = document.querySelector(mountSel);
      if (!mount) return `no ${mountSel} on the page — nothing was measured`;

      const band = header.getBoundingClientRect();
      if (band.height === 0) return `${headerSel} has no height — the host chrome did not render`;

      const controls = mount.querySelectorAll('button, a[href], input, select, textarea, summary, [role=tab]');
      for (const el of controls) {
        const r = el.getBoundingClientRect();
        if (r.width === 0 && r.height === 0) continue;
        // Off-canvas on purpose — the visually-hidden idiom. A skip link parked at -10000px is
        // not under the header; it is nowhere, until it takes focus and the host's own rule
        // brings it back.
        if (r.right <= 0) continue;
        if (r.top < band.bottom && r.bottom > band.top) {
          return `${el.tagName.toLowerCase()}${el.id ? '#' + el.id : ''} ` +
            `"${(el.textContent ?? '').trim().slice(0, 40)}" sits at ${Math.round(r.top)}..` +
            `${Math.round(r.bottom)}, inside the header's ${Math.round(band.top)}..${Math.round(band.bottom)}`;
        }
      }
      return null;
    },
  },

  {
    name: 'text a reader is meant to see has a box to see it in',
    kind: 'invariant',
    // The inverse of "hidden means hidden", and the assertion that earned its place on the first
    // run of this fixture: it found a defect nobody had reported. Below Stiler's own
    // `@media (max-width: 1280px)` the result row becomes `flex-direction: column` while its
    // per-column `flex: 210 1 0` weights stay in force, so every cell's flex BASIS becomes its
    // height and collapses to 0. The names, codes, kilder and dates are all in the DOM, all
    // `visibility: visible`, and the row shows nothing but the save button. axe is green — the
    // text is there, so it is in the accessibility tree — and every other assertion here holds.
    //
    // Own text nodes only. An ancestor whose children are all zero-height is a consequence, not a
    // cause, and reporting the whole chain buries the one element that actually collapsed.
    body: ({ mount: mountSel }) => {
      const mount = document.querySelector(mountSel);
      if (!mount) return `no ${mountSel} on the page — nothing was measured`;
      for (const el of mount.querySelectorAll('*')) {
        const own = [...el.childNodes]
          .filter(n => n.nodeType === Node.TEXT_NODE)
          .map(n => n.textContent.trim())
          .join('');
        if (own.length === 0) continue;
        // Deliberately not shown: hidden subtrees, and the off-canvas visually-hidden idiom.
        if (el.closest('[hidden]')) continue;
        const r = el.getBoundingClientRect();
        if (r.right <= 0) continue;
        const style = getComputedStyle(el);
        if (style.display === 'none' || style.visibility === 'hidden') continue;
        if (r.height > 0) continue;
        return `${el.tagName.toLowerCase()}${el.className && typeof el.className === 'string' ? '.' + el.className.trim().split(/\s+/)[0] : ''} ` +
          `renders "${own.slice(0, 40)}" into a ${Math.round(r.width)}x${Math.round(r.height)} box`;
      }
      return null;
    },
  },

  {
    name: 'the tablist clears the header',
    kind: 'pin',
    states: ['explorer-tabs', 'explorer-list-tab'],
    // A replay of defect 1, kept beside the invariant above for the same reason as the two pins
    // below it: when the tablist is what moved, this names the tablist and the two numbers, where
    // the invariant reports whichever of its buttons it reached first. Nothing else measures the
    // tablist as a block — the invariant walks controls, and a tablist is not one.
    body: ({ header: headerSel }) => {
      const header = document.querySelector(headerSel);
      if (!header) return `no ${headerSel} on the page — the host chrome did not render`;
      const tablist = document.querySelector('[role=tablist]');
      if (!tablist) return 'no tablist on the page — nothing was measured';
      const band = header.getBoundingClientRect();
      const list = tablist.getBoundingClientRect();
      if (list.top >= band.bottom) return null;
      return `tablist top ${Math.round(list.top)} is above the header bottom ${Math.round(band.bottom)}`;
    },
  },

  {
    name: 'every tab fits inside its tablist',
    kind: 'invariant',
    // A clipped tab is still reachable by arrow keys and still in the accessibility tree, so axe
    // and the page-overflow check both pass while its label is cut (Fhi.Metadata-gdl6m).
    body: ({ mount: mountSel }) => {
      const mount = document.querySelector(mountSel);
      if (!mount) return `no ${mountSel} on the page — nothing was measured`;
      for (const list of mount.querySelectorAll('[role=tablist]')) {
        if (list.closest('[hidden]') || list.clientWidth === 0) continue;
        if (list.scrollWidth <= list.clientWidth + 1) continue;
        const tabs = [...list.querySelectorAll('[role=tab]')].map(tab => {
          const box = tab.getBoundingClientRect();
          return `${tab.textContent.trim()} ${Math.round(box.left)}..${Math.round(box.right)}`;
        });
        return `${list.className || 'tablist'} needs ${list.scrollWidth}px of ${list.clientWidth}: ${tabs.join(' | ')}`;
      }
      return null;
    },
  },

  {
    name: 'exactly one tab panel has content',
    kind: 'pin',
    states: ['explorer-tabs', 'explorer-list-tab'],
    // A replay of defect 2, and it stays because it fails with a far more useful message than
    // "hidden means hidden" does when the two panels are the thing that broke: it names how many
    // panels had text and how much. The invariant above is what would catch a NEW instance of the
    // same class; this is what makes the known one legible.
    //
    // Text content rather than a box, because that is what a reader sees. A panel that is present,
    // empty and 0px tall is not two panels open at once.
    body: () => {
      const panels = [...document.querySelectorAll('[role=tabpanel]')];
      if (panels.length === 0) return 'no tab panels on the page — nothing was measured';
      const filled = panels.filter(p => (p.textContent ?? '').trim().length > 0);
      if (filled.length === 1) return null;
      const shape = filled.map(p =>
        `${p.id || '(no id)'} ${(p.textContent ?? '').trim().length} chars, ` +
        `${Math.round(p.getBoundingClientRect().height)}px tall`);
      return `${filled.length} of ${panels.length} tab panels have text: ${shape.join('; ')}`;
    },
  },

  {
    name: 'no page shell class inside a tab panel',
    kind: 'pin',
    states: ['explorer-tabs', 'explorer-list-tab'],
    // A replay of defect 3. `munin-explorer` is the component's OWN root class and Stiler dresses
    // it as the page's sidebar-and-results grid — `display: grid; grid-template-columns: 384px
    // minmax(0, 1fr)` above 1024px. A view nested inside a tab panel that also wore it got its
    // heading, name field, create button and status messages laid out as columns of a page grid.
    //
    // A pin rather than an invariant: it names one class, so it can only ever catch that class
    // coming back. The "stays inside the box" invariant above is what caught the consequence, and
    // is what will catch the next nested-layout mistake under a different name.
    body: ({ mount: mountSel }) => {
      const offenders = [...document.querySelectorAll(`[role=tabpanel] ${mountSel}`)];
      if (offenders.length === 0) return null;
      return `${offenders.length} element(s) inside a tab panel carry ${mountSel}: ` +
        offenders.map(el => el.tagName.toLowerCase()).join(', ');
    },
  },

  {
    name: "the kilder table's expand control is big enough to hit",
    kind: 'pin',
    states: ['kilder-list'],
    // A pin, not an invariant: Fhi.Metadata-mpx2p measured 20 x 24 against WCAG 2.5.8's 24 x 24.
    // The invariant it resembles — every control at least 24 x 24 — does not pass this page today,
    // because the selection checkbox is a native 13 x 13 (Fhi.Metadata-ycv15, a different fix).
    body: () => {
      const toggles = [...document.querySelectorAll('.munin-explorer-kilder__expand-toggle')];
      if (toggles.length === 0) return 'no expand toggle on the page — nothing was measured';
      const minimum = 24;
      for (const toggle of toggles) {
        const r = toggle.getBoundingClientRect();
        if (r.width < minimum || r.height < minimum) {
          return `expand toggle measures ${r.width.toFixed(1)} x ${r.height.toFixed(1)}, ` +
            `under the ${minimum} x ${minimum} minimum target size`;
        }
      }
      return null;
    },
  },

  {
    name: "Runa's row disclosure is big enough to hit",
    kind: 'pin',
    states: ['explorer-tabs', 'variable-detail'],
    // The name button is the disclosure since Fhi.Metadata-35w0p.78, and the row strip around it is
    // a pointer target for the same press, so the strip is the target measured (WCAG 2.5.8). The
    // button must still have a box. `gates` as before (Fhi.Metadata-m586y, Fhi.Metadata-kqano).
    gates: ['variable-detail', 'variable-whole'],
    body: () => {
      const toggles = [...document.querySelectorAll('ul.munin-explorer-data-list button.munin-explorer-dataitem-main__name')]
        .filter(toggle => !toggle.closest('[hidden]'));
      if (toggles.length === 0) return 'no row disclosure on the page — nothing was measured';
      const width = Math.round(window.innerWidth);
      const minimum = 24;
      for (const [index, toggle] of toggles.entries()) {
        const own = toggle.getBoundingClientRect();
        const strip = toggle.closest('.munin-explorer-dataitem-main')?.getBoundingClientRect() ?? own;
        const w = Math.max(own.width, strip.width);
        const h = Math.max(own.height, strip.height);
        if (own.width < 1 || own.height < 1 || w < minimum || h < minimum) {
          return `at ${width}px row disclosure ${index + 1} of ${toggles.length} measures ` +
            `${own.width.toFixed(1)} x ${own.height.toFixed(1)} in a ${strip.width.toFixed(1)} x ` +
            `${strip.height.toFixed(1)} strip, under the ${minimum} x ${minimum} minimum target size`;
        }
      }
      return null;
    },
  },

  {
    name: "the kilder table's counts are right-aligned in their column",
    kind: 'pin',
    // Both kilder states, because the columns differ: `kilder-list` draws Datasamlinger and
    // Variabler, and Delkilder — hidden by default — is only drawn in `kilder-counts`, which is a
    // target of check-hostile-host.sh for that reason alone.
    states: ['kilder-list', 'kilder-counts'],
    // Nothing else in this repository can see this. The right alignment and the tabular figures
    // come entirely from Stiler's `.munin-explorer-kilder .munin-explorer-kilder__count`: a unit
    // test can only say the class is on the cell, and the sample stylesheets are a stand-in no
    // host restores. A release that dropped that rule — or rescoped it under an ancestor it can
    // never match, which is the munin-explorer-skiplink-pagination shape — would pass every other
    // check in both repositories.
    //
    // THE TRAP: measure the TEXT, not the cell. A cell's border box is identical whichever way its
    // contents are aligned, so an assertion written against the cell's own rect passes with the
    // alignment fully gone. A Range over the cell's contents is the thing that moves.
    //
    // Two measurements, because agreement down a column can be vacuous. With the rule taken away
    // the figures fall to the cell's left edge, and the fixture's Datasamlinger (9, 6, 1, –, 11)
    // and Variabler (240, 630, 23, –, 12728) then spread by the digits they differ in — while
    // Delkilder (0, 0, 0, 0, 4) still agrees exactly. Flush against the cell's own content edge is
    // what fails in that column, and it needs no second row to say so.
    body: () => {
      const tables = [...document.querySelectorAll('table.munin-explorer-kilder')];
      if (tables.length === 0) return 'no kilder table on the page — nothing was measured';

      // Subpixel, because a column that has lost its alignment is out by tens of pixels and never
      // by one. The flush check is allowed the 1px the "stays inside the box" invariant allows,
      // for the same rounding reason and on the same terms.
      const spreadTolerance = 0.5;
      const flushTolerance = 1;

      const width = Math.round(window.innerWidth);
      const columns = new Map();

      let cards = 0;

      for (const table of tables) {
        for (const cell of table.querySelectorAll('tbody td.munin-explorer-kilder__count')) {
          // A phone's card is not a column; its counts are left-aligned on purpose and measured by
          // the card assertion below (Fhi.Metadata-ulkw3).
          if (getComputedStyle(cell.parentElement).display !== 'table-row') {
            cards += 1;
            continue;
          }

          const column = heading(table, cell);
          const figure = (cell.textContent ?? '').trim();

          const range = document.createRange();
          range.selectNodeContents(cell);
          const text = range.getBoundingClientRect();
          if (text.width === 0) {
            return `at ${width}px the ${column} column's "${figure}" has no text box — ` +
              'nothing was measured';
          }

          const style = getComputedStyle(cell);
          const contentRight = cell.getBoundingClientRect().right -
            parseFloat(style.borderRightWidth) - parseFloat(style.paddingRight);
          if (text.right < contentRight - flushTolerance) {
            return `at ${width}px the ${column} column's "${figure}" ends at ` +
              `${text.right.toFixed(2)} with its cell's content edge at ` +
              `${contentRight.toFixed(2)} — ${(contentRight - text.right).toFixed(2)}px of slack ` +
              'on the right, so the figure is not aligned to it';
          }

          const key = `${tables.indexOf(table)}:${cell.cellIndex}`;
          const edges = columns.get(key) ?? { column, measured: [] };
          edges.measured.push({ figure, right: text.right });
          columns.set(key, edges);
        }
      }

      if (columns.size === 0) {
        return cards > 0 ? null : 'the kilder table drew no count cells — nothing was measured';
      }

      for (const { column, measured } of columns.values()) {
        const rights = measured.map(m => m.right);
        const spread = Math.max(...rights) - Math.min(...rights);
        if (spread <= spreadTolerance) continue;
        return `at ${width}px the ${column} column's text right edges spread ` +
          `${spread.toFixed(2)}px, over the ${spreadTolerance}px tolerance: ` +
          measured.map(m => `"${m.figure}" at ${m.right.toFixed(2)}`).join(', ');
      }
      return null;

      // The column's own heading, so a failure names Delkilder, Datasamlinger or Variabler rather
      // than an index the reader has to count out along the row.
      function heading(table, cell) {
        const th = table.tHead?.rows[0]?.cells[cell.cellIndex];
        return (th?.textContent ?? '').trim() || `column ${cell.cellIndex}`;
      }
    },
  },

  {
    name: "a phone's kilde card shows each count's word",
    kind: 'pin',
    states: ['kilder-list', 'kilder-counts'],
    // Under 768px Stiler draws each row as a card, and the counts lose the column heading that said
    // what they were; the `hidden` label in the cell has to come back for them (Fhi.Metadata-ulkw3).
    // Rows still drawn as a table are not cards, and a page with none has nothing to measure here.
    body: () => {
      const width = Math.round(window.innerWidth);
      const counts = [...document.querySelectorAll(
        'table.munin-explorer-kilder > tbody > tr > td.munin-explorer-kilder__card.munin-explorer-kilder__count')]
        .filter(cell => getComputedStyle(cell.parentElement).display !== 'table-row');
      for (const cell of counts) {
        const label = cell.querySelector(':scope > .munin-explorer-kilder__card-label');
        const box = label?.getBoundingClientRect();
        if (!box || box.width * box.height === 0) {
          return `at ${width}px a card's count "${(cell.textContent ?? '').trim()}" shows no word for what it counts`;
        }
      }
      return null;
    },
  },

  {
    name: "the detail page's main column is the wider part of its body",
    kind: 'invariant',
    // Which of the chassis's two tracks the reading column landed in is Stiler's to decide, and
    // nothing here can see it: bUnit pins the body's children, never their boxes. A comparison
    // rather than the 250px the rule names, so a retuned track is not a failure and a swap is.
    body: () => {
      const width = Math.round(window.innerWidth);
      for (const body of document.querySelectorAll('.munin-explorer-page__body')) {
        const children = [...body.children];
        const toc = children.find(el => el.classList.contains('munin-explorer-page__toc'));
        // A body with no contents column is one track by design — the saved-list view never draws
        // one — so there is nothing to compare and nothing to report.
        if (toc === undefined) continue;
        const main = children.find(el => el.classList.contains('munin-explorer-page__main'));
        if (main === undefined) {
          return `at ${width}px a body with a contents column has no ` +
            '.munin-explorer-page__main beside it — nothing was measured';
        }

        const rail = toc.getBoundingClientRect();
        const column = main.getBoundingClientRect();
        // Neither has a layout box, so there are no columns to compare: `0 <= 0` below would
        // report the rail winning a comparison nobody made.
        if (rail.width === 0 && column.width === 0) continue;

        // Side by side, read off the boxes rather than off a copy of Stiler's breakpoint that
        // nothing in this repository can check: the body is two tracks when they do not overlap.
        const beside = rail.right <= column.left + 1 || column.right <= rail.left + 1;
        if (beside) {
          if (column.width > rail.width) continue;
          return `at ${width}px the main column is ${column.width.toFixed(1)}px wide beside a ` +
            `${rail.width.toFixed(1)}px contents rail — the reading column is in the rail's track`;
        }

        // One track: the narrow layout, and also a body whose `grid-template-columns` has gone —
        // identical boxes, so only the viewport separates them. 1200 is a floor no page stacks a
        // detail view at, clear of Stiler's 1025 so that a breakpoint that moved is not a red.
        if (width >= 1200) {
          const held = body.getBoundingClientRect().width.toFixed(1);
          return `at ${width}px the ${held}px body is one track: a ` +
            `${column.width.toFixed(1)}px main column stacked over a ` +
            `${rail.width.toFixed(1)}px contents rail — the second track is not declared`;
        }
        if (column.width < rail.width) {
          return `at ${width}px the stacked main column is ${column.width.toFixed(1)}px wide ` +
            `under a ${rail.width.toFixed(1)}px contents rail`;
        }
      }
      return null;
    },
  },

  {
    name: "the detail page's two columns share a row",
    kind: 'invariant',
    // Two tracks side by side are one row, and a rail dropped to a row of its own passes the
    // comparison above with both widths still right. At scroll offset 0, where this file measures:
    // the rail is sticky, so anywhere else it has left its row on purpose.
    body: () => {
      const width = Math.round(window.innerWidth);
      for (const body of document.querySelectorAll('.munin-explorer-page__body')) {
        const children = [...body.children];
        const toc = children.find(el => el.classList.contains('munin-explorer-page__toc'));
        const main = children.find(el => el.classList.contains('munin-explorer-page__main'));
        // One track by design, or the missing main column the assertion above reports.
        if (toc === undefined || main === undefined) continue;

        const rail = toc.getBoundingClientRect();
        const column = main.getBoundingClientRect();
        // Stacked is one track: the narrow layout, or above 1200px the collapsed grid the width
        // assertion reports. Either way there is no row of two tracks here to measure.
        const beside = rail.right <= column.left + 1 || column.right <= rail.left + 1;
        if (!beside) continue;

        if (Math.abs(column.top - rail.top) > 1) {
          return `at ${width}px the main column starts at ${column.top.toFixed(1)} and the ` +
            `contents rail at ${rail.top.toFixed(1)} — the two tracks are not one row`;
        }
      }
      return null;
    },
  },

  {
    name: 'a table cell holding visible text is at least 4em wide',
    kind: 'invariant',
    // A squeezed column wraps a letter or two per line and overflows nothing, so no check above
    // sees it: the kilde table's Beskrivelse was 37px at 320 (Fhi.Metadata-n8ygv).
    body: ({ mount: mountSel }) => {
      const mount = document.querySelector(mountSel);
      if (!mount) return `no ${mountSel} on the page — nothing was measured`;
      // Text only a screen reader gets: clipped (the cards' header row) or screenreader-only.
      const unseen = el => {
        for (let e = el; e && e !== mount; e = e.parentElement) {
          const s = getComputedStyle(e);
          if (s.clipPath !== 'none' || s.clip !== 'auto' || e.classList.contains('screenreader-only')) return true;
        }
        return false;
      };
      for (const cell of mount.querySelectorAll('td, th')) {
        // The border box, padding included: the content box flags "Ikke oppgitt" in the saved
        // list's narrow desktop columns, which reads fine on two lines.
        const room = cell.getBoundingClientRect().width;
        const floor = 4 * parseFloat(getComputedStyle(cell).fontSize);
        // Half a pixel of rounding, as the box checks above allow: Stiler 0.1.191 sets that column at 71.7px.
        if (room + 0.5 >= floor) continue;
        if (!cell.checkVisibility({ checkOpacity: true, checkVisibilityCSS: true })) continue;
        const walker = document.createTreeWalker(cell, NodeFilter.SHOW_TEXT);
        let text = '';
        for (let node = walker.nextNode(); node; node = walker.nextNode()) {
          if (!unseen(node.parentElement)) text += node.textContent;
        }
        text = text.trim();
        if (text.length < 10) continue;
        return `at ${Math.round(window.innerWidth)}px a <${cell.tagName.toLowerCase()}> in ` +
          `${cell.closest('table')?.className || 'a table'} is ${room.toFixed(1)}px for "${text.slice(0, 40)}"; ` +
          `the floor is ${floor.toFixed(1)}px`;
      }
      return null;
    },
  },

  {
    name: 'the saved list fits its box at every width',
    kind: 'pin',
    states: ['explorer-list-tab'],
    // Cards below 1280, six columns from 1280 (Fhi.Metadata-b2w2z). Before the cards the other
    // columns sat unseen to the right of a 257px box at 320 (Fhi.Metadata-z4r1d).
    body: () => {
      const width = Math.round(window.innerWidth);
      const boxes = [...document.querySelectorAll('.munin-explorer-list-scroll')]
        .filter(box => box.getBoundingClientRect().width > 0);
      if (boxes.length === 0) return 'no saved list on screen — nothing was measured';
      for (const box of boxes) {
        if (box.scrollWidth <= box.clientWidth + 1) continue;
        return `at ${width}px the saved list is ${box.scrollWidth}px of columns in a ` +
          `${box.clientWidth}px box`;
      }
      return null;
    },
  },

  {
    name: "the detail page's fact list is one column with a reading measure",
    kind: 'invariant',
    // Stiler 0.1.135: one track at every width, and the main column held to 47em only while a
    // contents list stands beside it; stacked, or with no list (saved-list view), main keeps its
    // full width. (Fhi.Metadata-35w0p.62, Fhi.Metadata-d3jz3)
    body: () => {
      const width = Math.round(window.innerWidth);
      for (const grid of document.querySelectorAll('.munin-explorer-page__fields')) {
        const style = getComputedStyle(grid);
        if (grid.getBoundingClientRect().width === 0 || style.display !== 'grid') continue;
        const tracks = style.gridTemplateColumns === 'none' ? [] : style.gridTemplateColumns.split(' ');
        if (tracks.length <= 1) continue;
        return `at ${width}px a .munin-explorer-page__fields draws ${tracks.length} tracks ` +
          `(${style.gridTemplateColumns}); the fact list is one column at every width`;
      }
      for (const body of document.querySelectorAll('.munin-explorer-page__body')) {
        const children = [...body.children];
        const toc = children.find(el => el.classList.contains('munin-explorer-page__toc'));
        const main = children.find(el => el.classList.contains('munin-explorer-page__main'));
        if (toc === undefined || main === undefined) continue;
        const rail = toc.getBoundingClientRect();
        const column = main.getBoundingClientRect();
        if (!(rail.right <= column.left + 1 || column.right <= rail.left + 1)) continue;
        const measure = 47 * parseFloat(getComputedStyle(main).fontSize);
        const held = column.width;
        if (held <= measure + 0.5) continue;
        return `at ${width}px the main column beside a contents list is ${held.toFixed(1)}px, ` +
          `wider than its 47em measure of ${measure.toFixed(1)}px`;
      }
      return null;
    },
  },

  {
    name: 'a shared name and its code stay inside their own column',
    kind: 'pin',
    states: ['variables-shared-name'],
    // At the column widths a name or code that cannot shrink paints over the Kilde cell and still
    // fits the mount, so the box checks above never see it (Fhi.Metadata-l9l2n.161).
    body: () => {
      const rows = [...document.querySelectorAll('ul.munin-explorer-data-list > li')];
      let measured = 0;
      for (const row of rows) {
        const cell = row.querySelector('[role=rowheader]')?.getBoundingClientRect();
        if (!cell || cell.width === 0) continue;
        for (const part of row.querySelectorAll('[role=rowheader] .munin-explorer-dataitem-main__column__text, [role=rowheader] .munin-explorer-list-code')) {
          const box = part.getBoundingClientRect();
          if (box.width === 0) continue;
          measured++;
          // The box can stay in the cell while its unbroken text paints past it, so read the text's width too.
          const right = box.left + Math.max(box.width, part.scrollWidth);
          if (right <= cell.right + 0.5 && box.left >= cell.left - 0.5) continue;
          return `at ${Math.round(window.innerWidth)}px "${part.textContent.trim().slice(0, 40)}" spans ` +
            `${Math.round(box.left)}..${Math.round(right)}, outside its column's ${Math.round(cell.left)}..${Math.round(cell.right)}`;
        }
      }
      return measured === 0 ? 'no name or code in a result row was measured' : null;
    },
  },

  {
    name: 'the autofit list breaks no word, lines up with its header and shows the focused save button',
    kind: 'pin',
    states: ['variables-autofit-panel'],
    // Below 768px the rows are cards, with no columns to hold. The code under Navn is not walked: it may break at
    // Navn's cap (Fhi.Metadata-8mscz.3).
    from: 768,
    body: () => {
      const at = `at ${Math.round(window.innerWidth)}px`;
      const scroller = document.querySelector('.munin-explorer-data-list__scroll');
      const panel = scroller.getBoundingClientRect();
      const heads = [...document.querySelectorAll('.munin-explorer-dataitem-header > .sortable-header')];
      const word = /[\p{L}\p{N}]/u;
      for (const row of document.querySelectorAll('.munin-explorer-dataitem-main')) {
        for (const [i, cell] of [...row.children].entries()) {
          const left = cell.getBoundingClientRect().left;
          const head = heads[i]?.getBoundingClientRect().left;
          if (head === undefined || Math.abs(left - head) > 1) {
            return `${at} cell ${i + 1} of a row starts at ${Math.round(left)}, its header at ${Math.round(head)}`;
          }
        }
        for (const text of row.querySelectorAll('.munin-explorer-dataitem-main__column__text')) {
          const walker = document.createTreeWalker(text, NodeFilter.SHOW_TEXT);
          for (let node = walker.nextNode(); node; node = walker.nextNode()) {
            let before = null;
            for (let i = 0; i < node.data.length; i++) {
              const range = document.createRange();
              range.setStart(node, i);
              range.setEnd(node, i + 1);
              const box = range.getClientRects()[0];
              if (!box) continue;
              if (before !== null && Math.abs(box.top - before) > 3 && word.test(node.data[i]) && word.test(node.data[i - 1])) {
                return `${at} "${node.data.trim().slice(0, 40)}" breaks inside a word`;
              }
              before = box.top;
            }
          }
        }
      }
      const save = document.activeElement.getBoundingClientRect();
      if (!(save.width > 0 && save.left >= panel.left - 0.5 && save.right <= panel.right + 0.5)) {
        return `${at} the focused control spans ${Math.round(save.left)}..${Math.round(save.right)}, outside the scroll panel's ` +
          `${Math.round(panel.left)}..${Math.round(panel.right)}`;
      }
      // A focused control is scrolled into view, so the button alone cannot tell a lost sticky rule (Fhi.Metadata-8mscz.8).
      if (scroller.scrollWidth > scroller.clientWidth + 1) {
        if (scroller.scrollLeft <= 1) {
          return `${at} the list is back at its left end: focus in the opened row's panel scrolled it there`;
        }
        const detail = document.querySelector('.munin-explorer-data-list__panel > .munin-explorer-detail').getBoundingClientRect();
        if (Math.abs(detail.left - panel.left) > 1 || Math.abs(detail.right - panel.right) > 1) {
          return `${at} the opened row's panel spans ${Math.round(detail.left)}..${Math.round(detail.right)}, the scroll ` +
            `panel ${Math.round(panel.left)}..${Math.round(panel.right)}`;
        }
        for (const name of document.querySelectorAll('.munin-explorer-dataitem-main > .munin-explorer-dataitem-main__name')) {
          const left = name.getBoundingClientRect().left;
          if (Math.abs(left - panel.left) > 1) {
            return `${at} a row's Navn starts at ${Math.round(left)}, the scroll panel at ${Math.round(panel.left)}`;
          }
        }
      }
      return null;
    },
  },
];
