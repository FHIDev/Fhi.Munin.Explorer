import assert from 'node:assert/strict';
import { test } from 'node:test';
import { findingIn, lastingFinding, underBar } from './stuck-bar.mjs';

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
