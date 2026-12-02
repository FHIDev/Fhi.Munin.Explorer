import assert from 'node:assert/strict';
import { test } from 'node:test';
import { findingIn, focusFinding, lastingFinding, readFocused, underBar } from './stuck-bar.mjs';

const stuck = { top: 0, bottom: 77 };
const farDown = { top: 1775, bottom: 1821 };
const height = 800;

test('a control inside the stuck bar is under it', () => {
  assert.equal(underBar({ top: 17, bottom: 41 }, stuck, height), true);
});

test('a control partly above the window and otherwise under the bar is under it', () => {
  assert.equal(underBar({ top: -10, bottom: 14 }, stuck, height), true);
});

test('a control wholly above the window is under it, as no part of it shows', () => {
  assert.equal(underBar({ top: -40, bottom: -16 }, stuck, height), true);
});

test('a control whose bottom reaches below the bar is not under it', () => {
  assert.equal(underBar({ top: 60, bottom: 78 }, stuck, height), false);
});

test('a control above a bar further down the page is not under it', () => {
  assert.equal(underBar({ top: 211, bottom: 235 }, farDown, height), false);
});

test('a control partly above a bar further down is not under it', () => {
  assert.equal(underBar({ top: 90, bottom: 110 }, { top: 100, bottom: 177 }, height), false);
});

test('a box with no height is not under the bar', () => {
  assert.equal(underBar({ top: 10, bottom: 10 }, stuck, height), false);
});

test('a control whose bottom is level with the bottom of the bar is under it', () => {
  assert.equal(underBar({ top: 53, bottom: 77 }, stuck, height), true);
});

test('a control wholly above the window is under a bar further down too, as no part of it shows', () => {
  assert.equal(underBar({ top: -40, bottom: -16 }, farDown, height), true);
});

test('a control below the window is under a bar further down, as no part of it shows', () => {
  assert.equal(underBar({ top: 900, bottom: 924 }, farDown, height), true);
});

const reading = { name: 'Om', lost: false, box: { top: 17, bottom: 41 }, bar: stuck, windowHeight: height };

test('a covered control is reported as under the bar', () => {
  assert.equal(findingIn(reading), 'left «Om» wholly under the stuck name bar');
});

test('a control that loses focus after it was found covered is reported as that, covered or not', () => {
  const lost = 'left «Om» under the stuck name bar, and focus then left it';
  assert.equal(findingIn({ ...reading, lost: true }), lost);
  assert.equal(findingIn({ ...reading, lost: true, bar: null }), lost);
});

test('a clear control, a hidden bar and no focused control are no finding', () => {
  assert.equal(findingIn({ ...reading, box: { top: 90, bottom: 114 } }), null);
  assert.equal(findingIn({ ...reading, bar: null }), null);
  assert.equal(findingIn(null), null);
});

/** A page of one bar and some controls, as readFocused sees it; `focus` moves the focus. */
function fakePage({ bar = { top: 0, bottom: 77 }, controls }) {
  const element = ([name, box]) => ({ textContent: name, getAttribute: () => null, tagName: 'A', getBoundingClientRect: () => box });
  const elements = Object.fromEntries(Object.entries(controls).map(entry => [entry[0], element(entry)]));
  const inBar = new Set();
  const barElement = { contains: el => inBar.has(el), getBoundingClientRect: () => bar };
  const body = {};
  const page = { shown: true, inBar, elements, focus: name => { globalThis.document.activeElement = elements[name] ?? body; } };
  globalThis.document = { body, activeElement: body, querySelector: () => (page.shown ? barElement : null) };
  globalThis.window = { innerHeight: 800 };
  return page;
}
const read = first => readFocused(['.bar', first ?? null]);

test('the page read takes the focused control, its box, the bar and the window', () => {
  const page = fakePage({ controls: { Om: { top: 17, bottom: 41 } } });
  page.focus('Om');
  assert.deepEqual(read(), {
    el: page.elements.Om,
    at: { name: 'Om', lost: false, box: { top: 17, bottom: 41 }, bar: { top: 0, bottom: 77 }, windowHeight: 800 },
  });
});

test('the page read answers nothing for the body, for a control in the bar and for no bar', () => {
  const page = fakePage({ controls: { Om: { top: 17, bottom: 41 } } });
  assert.equal(read().at, null);
  page.focus('Om');
  page.inBar.add(page.elements.Om);
  assert.equal(read().at, null);
  page.inBar.clear();
  page.shown = false;
  assert.equal(read().at, null);
});

test('a held control is read again, lost and with the bar gone too', () => {
  const page = fakePage({ controls: { Om: { top: 17, bottom: 41 }, Data: { top: 300, bottom: 324 } } });
  page.focus('Data');
  assert.equal(read(page.elements.Om).at.lost, true);
  page.shown = false;
  assert.deepEqual({ lost: read(page.elements.Om).at.lost, bar: read(page.elements.Om).at.bar }, { lost: true, bar: null });
});

/** Throws after 100 reads: a lost deadline fails the test. A timeout could not, as the fake clock never yields to it. */
const capped = readOnce => {
  let reads = 0;
  return async (...args) => {
    if (++reads > 100) throw new Error('read 100 times: the wait has no end');
    return readOnce(...args);
  };
};

/** A clock that moves only when slept on. */
const clock = () => {
  let at = 0;
  return { now: () => at, sleep: async ms => { at += ms; } };
};

test('a finding that clears within the wait is none', async () => {
  const time = clock();
  const answers = ['covered', 'covered', null];
  assert.equal(await lastingFinding(capped(async () => answers.shift()), time), null);
  assert.equal(time.now(), 100);
});

test('a finding that never clears is returned once the wait is over', async () => {
  const time = clock();
  assert.equal(await lastingFinding(capped(async () => 'covered'), time), 'covered');
  assert.equal(time.now(), 1000);
});

test('a first read with no finding waits for nothing', async () => {
  const time = clock();
  assert.equal(await lastingFinding(capped(async () => null), time), null);
  assert.equal(time.now(), 0);
});

test('a covered control that loses focus to a clear one during the wait is a finding', async () => {
  const page = fakePage({ controls: { Om: { top: 17, bottom: 41 }, Data: { top: 300, bottom: 324 } } });
  page.focus('Om');
  const time = clock();
  const sleep = async ms => { page.focus('Data'); await time.sleep(ms); };
  assert.equal(await focusFinding(capped(async held => read(held)), { ...time, sleep }),
    'left «Om» under the stuck name bar, and focus then left it');
});

test('a covered control that the page scrolls clear during the wait is none', async () => {
  const box = { top: 17, bottom: 41 };
  const page = fakePage({ controls: { Om: box } });
  page.focus('Om');
  const time = clock();
  const sleep = async ms => { Object.assign(box, { top: 85, bottom: 109 }); await time.sleep(ms); };
  assert.equal(await focusFinding(capped(async held => read(held)), { ...time, sleep }), null);
});
