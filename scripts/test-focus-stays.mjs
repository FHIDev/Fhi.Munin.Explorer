// node --test scripts/test-focus-stays.mjs: after a focus-out from the list picker, the module tells the reader leaving
// from a window or tab switch and from a press on the picker's button that Safari leaves unfocused (Fhi.Metadata-9huq2.52).
import assert from 'node:assert/strict';
import { beforeEach, test } from 'node:test';

class FakeElement {
  constructor(id, children = []) { this.id = id; this.children = children; }
  contains(node) { return node === this || this.children.some(child => child.contains(node)); }
  dispatchEvent() {}
}
globalThis.HTMLElement = FakeElement;
globalThis.FocusEvent ??= class { constructor(type) { this.type = type; } };
globalThis.window ??= { addEventListener() {}, removeEventListener() {} };

const body = new FakeElement('');
const elements = new Map();
const listeners = new Map();
let windowFocused = true;
globalThis.document = {
  body,
  activeElement: body,
  hasFocus: () => windowFocused,
  getElementById: id => elements.get(id) ?? null,
  addEventListener(type, fn) { listeners.set(type, [...(listeners.get(type) ?? []), fn]); },
  removeEventListener(type, fn) { listeners.set(type, (listeners.get(type) ?? []).filter(f => f !== fn)); },
};
const deliver = (type, target, pointerId = 1) => (listeners.get(type) ?? []).slice().forEach(fn => fn({ type, target, pointerId }));

const MODULE = new URL('../src/Fhi.Munin.Explorer/wwwroot/explorer-interop.js', import.meta.url);
const module = await import(MODULE);
const { focusStays } = module;
module.watchPresses();

let button;
let search;
let label;
let outside;
beforeEach(() => {
  elements.clear();
  button = new FakeElement('picker-button');
  search = new FakeElement('picker-search');
  label = new FakeElement('picker-label');
  outside = new FakeElement('page-link');
  elements.set('picker-root', new FakeElement('picker-root', [label, button, search]));
  elements.set('picker-button', button);
  windowFocused = true;
  document.activeElement = body;
  deliver('pointerup', outside);
  deliver('pointerdown', outside);
});

test('FocusStays_WhenFocusMovedToTheRestOfThePage_ThenItIsLeaving', () => {
  document.activeElement = outside;
  assert.equal(focusStays('picker-root', 'picker-button'), false);
});

test('FocusStays_WhenFocusIsBackInsideThePicker_ThenItStays', () => {
  document.activeElement = search;
  assert.equal(focusStays('picker-root', 'picker-button'), true);
});

test('FocusStays_WhenTheWindowLostFocus_ThenItStays', () => {
  // Alt+Tab or another tab: the field keeps focus in the page, but the page no longer has it.
  windowFocused = false;
  document.activeElement = search;
  assert.equal(focusStays('picker-root', 'picker-button'), true);
  document.activeElement = body;
  assert.equal(focusStays('picker-root', 'picker-button'), true);
});

test('FocusStays_WhenFocusIsOnNothingAfterAPressOnTheButton_ThenItStays', () => {
  // Safari leaves a pressed button unfocused: the press says where the reader is.
  deliver('pointerdown', button);
  assert.equal(focusStays('picker-root', 'picker-button'), true);
});

test('FocusStays_WhenFocusMovedToThePageAfterAPressOnTheButton_ThenItIsLeaving', () => {
  // A screen reader activates the button with a click, then moves on with no press on the page: focus says where they went.
  deliver('click', button);
  document.activeElement = outside;
  assert.equal(focusStays('picker-root', 'picker-button'), false);
});

test('FocusStays_WhenAPointerPressOnTheButtonSentFocusToAFocusableAncestor_ThenItStays', () => {
  // Safari gives a pressed button's focus to its nearest focusable ancestor, in VariableExplorer the list tab panel.
  const tabPanel = new FakeElement('tab-panel', [elements.get('picker-root')]);
  deliver('pointerdown', button);
  document.activeElement = tabPanel;
  assert.equal(focusStays('picker-root', 'picker-button'), true);
});

test('FocusStays_WhenAPressOnTheButtonIsReleasedElsewhere_ThenThePickerIsAskedAgainAndItIsLeaving', () => {
  // Pressed on the button, dragged off, released on the page: no click reaches the button, so nothing else closes it.
  const root = elements.get('picker-root');
  const asked = [];
  root.dispatchEvent = event => asked.push(event.type);
  const tabPanel = new FakeElement('tab-panel', [root]);
  deliver('pointerdown', button);
  document.activeElement = tabPanel;
  assert.equal(focusStays('picker-root', 'picker-button'), true);
  deliver('pointerup', outside);
  assert.deepEqual(asked, ['focusout']);
  assert.equal(focusStays('picker-root', 'picker-button'), false);
  deliver('pointerup', outside);
  assert.deepEqual(asked, ['focusout'], 'asked once per held press');
});

test('FocusStays_WhenAHeldTouchOnTheButtonIsCancelled_ThenThePickerIsAskedAgain', () => {
  // A touch that turns into a scroll ends in pointercancel, not pointerup; another finger's release is not this press.
  const root = elements.get('picker-root');
  const asked = [];
  root.dispatchEvent = event => asked.push(event.type);
  deliver('pointerdown', button, 7);
  document.activeElement = new FakeElement('tab-panel', [root]);
  assert.equal(focusStays('picker-root', 'picker-button'), true);
  deliver('pointerup', outside, 8);
  assert.deepEqual(asked, []);
  deliver('pointercancel', button, 7);
  assert.deepEqual(asked, ['focusout']);
});

test('FocusStays_WhenAPressOnTheButtonIsReleasedOnIt_ThenThePickerIsNotAskedAgain', () => {
  const root = elements.get('picker-root');
  const asked = [];
  root.dispatchEvent = event => asked.push(event.type);
  deliver('pointerdown', button);
  document.activeElement = new FakeElement('tab-panel', [root]);
  focusStays('picker-root', 'picker-button');
  deliver('pointerup', button);
  assert.deepEqual(asked, []);
});

test('FocusStays_WhenShiftTabFromTheButtonReachedAFocusableAncestor_ThenItIsLeaving', () => {
  const tabPanel = new FakeElement('tab-panel', [elements.get('picker-root')]);
  deliver('keydown', button);
  document.activeElement = tabPanel;
  assert.equal(focusStays('picker-root', 'picker-button'), false);
});

test('FocusStays_WhenAPointerPressElsewhereSentFocusToAnAncestor_ThenItIsLeaving', () => {
  const tabPanel = new FakeElement('tab-panel', [elements.get('picker-root')]);
  deliver('pointerdown', outside);
  document.activeElement = tabPanel;
  assert.equal(focusStays('picker-root', 'picker-button'), false);
});

test('FocusStays_WhenFocusIsOnNothingAfterAPressOnThePickersOtherText_ThenItIsLeaving', () => {
  // Only the button's press counts: a press on its label would otherwise leave the panel open with focus nowhere.
  deliver('pointerdown', label);
  assert.equal(focusStays('picker-root', 'picker-button'), false);
});

test('FocusStays_WhenFocusIsOnNothingAfterAPressOutside_ThenItIsLeaving', () => {
  deliver('pointerdown', outside);
  assert.equal(focusStays('picker-root', 'picker-button'), false);
});

test('FocusStays_WhenThePickerIsGone_ThenItIsLeaving', () => {
  elements.delete('picker-root');
  windowFocused = false;
  assert.equal(focusStays('picker-root', 'picker-button'), false);
});
