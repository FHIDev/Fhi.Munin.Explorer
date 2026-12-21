// Held-out: Safari gives a pressed button's focus to its nearest focusable ancestor, the list tab panel (tabindex 0)
// that contains the picker's root. A pointer press on the button that lands there must stay; Shift+Tab there leaves.
import assert from 'node:assert/strict';
import { beforeEach, test } from 'node:test';

class FakeElement {
  constructor(id, children = [], attributes = {}) {
    this.id = id; this.children = children; this.attributes = attributes; this.tabIndex = attributes.tabindex ?? -1;
  }
  contains(node) { return node === this || this.children.some(child => child.contains(node)); }
  getAttribute(name) { return this.attributes[name] ?? null; }
  hasAttribute(name) { return name in this.attributes; }
}
globalThis.HTMLElement = FakeElement;
globalThis.window ??= { addEventListener() {}, removeEventListener() {} };

const body = new FakeElement('');
const elements = new Map();
const listeners = new Map();
globalThis.document = {
  body,
  activeElement: body,
  hasFocus: () => true,
  getElementById: id => elements.get(id) ?? null,
  addEventListener(type, fn) { listeners.set(type, [...(listeners.get(type) ?? []), fn]); },
  removeEventListener(type, fn) { listeners.set(type, (listeners.get(type) ?? []).filter(f => f !== fn)); },
};
const deliver = (type, target) => (listeners.get(type) ?? []).slice().forEach(fn => fn({ type, target }));

const module = await import(new URL('../src/Fhi.Munin.Explorer/wwwroot/explorer-interop.js', import.meta.url));
const { focusStays } = module;
module.watchPresses();

let button;
let panel;
let outside;
beforeEach(() => {
  elements.clear();
  button = new FakeElement('picker-button');
  const root = new FakeElement('picker-root', [button]);
  panel = new FakeElement('list-tab-panel', [root], { tabindex: 0 });
  outside = new FakeElement('page-link');
  elements.set('picker-root', root);
  elements.set('picker-button', button);
  document.activeElement = body;
  deliver('pointerdown', outside);
});

test('FocusStays_WhenAPointerPressOnTheButtonSentFocusToTheTabPanelAroundThePicker_ThenItStays', () => {
  deliver('pointerdown', button);
  document.activeElement = panel;
  assert.equal(focusStays('picker-root', 'picker-button'), true);
});

test('FocusStays_WhenShiftTabFromTheButtonMovedFocusToTheTabPanelAroundThePicker_ThenItIsLeaving', () => {
  deliver('keydown', button);
  document.activeElement = panel;
  assert.equal(focusStays('picker-root', 'picker-button'), false);
});
