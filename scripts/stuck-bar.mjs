// The geometry and the wait of «Tab and Shift+Tab never leave the focused control wholly under the stuck name bar».

/** Whether nothing of `box` shows: its bottom is at or above the bar's, and no visible part of it is above the bar. */
export const underBar = (box, bar) =>
  box.bottom > box.top && box.bottom <= bar.bottom && Math.max(box.top, 0) >= Math.min(box.bottom, bar.top);

/** Re-reads until `read` answers null or `ms` has passed, and returns the last answer: a late frame is not a finding. */
export async function lastingFinding(read, { ms = 1000, every = 50, now = Date.now, sleep }) {
  let finding = await read();
  for (const until = now() + ms; finding !== null && now() < until;) {
    await sleep(every);
    finding = await read();
  }
  return finding;
}
