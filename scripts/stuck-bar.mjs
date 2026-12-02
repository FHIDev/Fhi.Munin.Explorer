// The page read, geometry, verdict and wait of the state gate's Tab check on the stuck name bar (state-assertions.mjs).

/** Whether the bottom of `box` is at or above the bar's and no part of it shows in the window above the bar. */
export const underBar = (box, bar, windowHeight) =>
  box.bottom > box.top && box.bottom <= bar.bottom
  && Math.max(box.top, 0) >= Math.min(box.bottom, bar.top, windowHeight);

/** What to report of one reading of the focused control, or null. `lost`: focus left it after it was first found covered. */
export function findingIn(at) {
  if (at === null) return null;
  if (at.lost) return `left «${at.name}» under the stuck name bar, and focus then left it`;
  return at.bar !== null && underBar(at.box, at.bar, at.windowHeight)
    ? `left «${at.name}» wholly under the stuck name bar`
    : null;
}

/**
 * One reading of the focused control against the bar at `selector`, and the element read. Runs in the page, so it uses
 * nothing from this module. `first` is the control first found covered: it is read again when focus has left it. */
export function readFocused([selector, first]) {
  const el = first ?? document.activeElement;
  const over = document.querySelector(selector);
  if (!el || el === document.body || (!first && (!over || over.contains(el)))) return { el, at: null };
  const { top, bottom } = el.getBoundingClientRect();
  const bar = over?.getBoundingClientRect();
  return {
    el,
    at: {
      name: (el.textContent || el.getAttribute('aria-label') || el.tagName).trim().slice(0, 40),
      lost: document.activeElement !== el,
      box: { top, bottom }, bar: bar ? { top: bar.top, bottom: bar.bottom } : null,
      windowHeight: window.innerHeight,
    },
  };
}

/** The lasting finding of one key press. `read(held)` answers `{ el, at }`; the first control found covered stays held. */
export function focusFinding(read, timing) {
  let held = null;
  return lastingFinding(async () => {
    const { el, at } = await read(held);
    const finding = findingIn(at);
    if (finding !== null) held ??= el;
    return finding;
  }, timing);
}

/** Re-reads until `read` answers null or `ms` has passed, and returns the last answer: a late frame is not a finding. */
export async function lastingFinding(read, { ms = 1000, every = 50, now = Date.now, sleep }) {
  let finding = await read();
  for (const until = now() + ms; finding !== null && now() < until;) {
    await sleep(every);
    finding = await read();
  }
  return finding;
}
