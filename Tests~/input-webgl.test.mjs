import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { runInNewContext } from 'node:vm';

function fixture() {
  const library = {};
  const window = new EventTarget();
  const document = Object.assign(new EventTarget(), { body: {}, hidden: false, hasFocus: () => true });
  const canvas = Object.assign(new EventTarget(), { focus() { document.activeElement = canvas; } });
  const pad = { buttons: [], connected: true, axes: [0, 0] };
  const ctx = { window, document, navigator: { getGamepads: () => [pad] }, LibraryManager: { library },
    mergeInto: Object.assign, UTF8ToString: x => x, Module: { canvas } };
  runInNewContext(readFileSync(new URL('../Runtime/Plugins/WebGL/VhrInput.jslib', import.meta.url), 'utf8'), ctx);
  ctx.vhrInputState = library.$vhrInputState;
  library.VhrInputBind('ArrowLeft:14,ArrowRight:15,ArrowUp:12,ArrowDown:13,Space:0,KeyE:2,Escape:1,KeyP:9');
  canvas.dispatchEvent(new Event('pointerdown'));
  const key = (code, down = true) => window.dispatchEvent(Object.assign(
    new Event(down ? 'keydown' : 'keyup', { cancelable: true }), { code }));
  return { window, document, canvas, pad, key, read: library.VhrInputRead, dispose: library.VhrInputDispose };
}

test('physical arrows, release, brief taps, focus handoff and cleanup', () => {
  const { window, document, canvas, key, read, dispose } = fixture();
  assert.equal(document.activeElement, canvas);
  assert.equal(key('ArrowLeft'), false);
  key('ArrowUp');
  assert.equal(read(), 5);
  key('ArrowLeft', false);
  assert.equal(read(), 4);
  window.dispatchEvent(new Event('blur'));
  assert.equal(read(), 0);
  key('Space');
  key('Space', false);
  assert.equal(read(), 16);
  assert.equal(read(), 0);
  document.activeElement = { tagName: 'INPUT' };
  assert.equal(key('KeyE'), true);
  canvas.dispatchEvent(new Event('pointerdown'));
  assert.equal(read(), 0);
  dispose();
  assert.equal(key('ArrowLeft'), true);
  assert.equal(read(), 0);
});

test('first connected gamepad maps directional stick and a simultaneous action', () => {
  const { pad, read } = fixture();
  pad.axes[0] = -.49;
  assert.equal(read(), 0);
  pad.axes[0] = -.8;
  pad.buttons[0] = { pressed: true };
  assert.equal(read(), 17);
  pad.connected = false;
  assert.equal(read(), 0);
});
