import assert from 'node:assert/strict';
import { test } from 'node:test';
import { lastingFinding, underBar } from './stuck-bar.mjs';

const stuck = { top: 0, bottom: 77 };

test('a control inside the stuck bar is under it', () => {
  assert.equal(underBar({ top: 17, bottom: 41 }, stuck), true);
});

test('a control partly above the window and otherwise under the bar is under it', () => {
  assert.equal(underBar({ top: -10, bottom: 14 }, stuck), true);
});

test('a control wholly above the window is under it, as no part of it shows', () => {
  assert.equal(underBar({ top: -40, bottom: -16 }, stuck), true);
});

test('a control whose bottom reaches below the bar is not under it', () => {
  assert.equal(underBar({ top: 60, bottom: 78 }, stuck), false);
});

test('a control above a bar further down the page is not under it', () => {
  assert.equal(underBar({ top: 211, bottom: 235 }, { top: 1775, bottom: 1821 }), false);
});

test('a control partly above a bar further down is not under it', () => {
  assert.equal(underBar({ top: 90, bottom: 110 }, { top: 100, bottom: 177 }), false);
});

test('a box with no height is not under the bar', () => {
  assert.equal(underBar({ top: 10, bottom: 10 }, stuck), false);
});

/** A clock that moves only when slept on. */
const clock = () => {
  let at = 0;
  return { now: () => at, sleep: async ms => { at += ms; } };
};

test('a finding that clears within the wait is none', async () => {
  const time = clock();
  const answers = ['covered', 'covered', null];
  assert.equal(await lastingFinding(async () => answers.shift(), time), null);
  assert.equal(time.now(), 100);
});

test('a finding that never clears is returned once the wait is over', async () => {
  const time = clock();
  assert.equal(await lastingFinding(async () => 'covered', time), 'covered');
  assert.equal(time.now(), 1000);
});

test('a first read with no finding waits for nothing', async () => {
  const time = clock();
  assert.equal(await lastingFinding(async () => null, time), null);
  assert.equal(time.now(), 0);
});
