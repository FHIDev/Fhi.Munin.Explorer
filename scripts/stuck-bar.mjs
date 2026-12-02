// The geometry, the verdict and the wait of «Tab and Shift+Tab never leave the focused control wholly under the stuck name bar».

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

/** Re-reads until `read` answers null or `ms` has passed, and returns the last answer: a late frame is not a finding. */
export async function lastingFinding(read, { ms = 1000, every = 50, now = Date.now, sleep }) {
  let finding = await read();
  for (const until = now() + ms; finding !== null && now() < until;) {
    await sleep(every);
    finding = await read();
  }
  return finding;
}
