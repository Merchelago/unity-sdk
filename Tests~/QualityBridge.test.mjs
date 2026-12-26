import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { runInNewContext } from 'node:vm';
const source = readFileSync(new URL('../Runtime/Plugins/WebGL/VhrQualityBridge.jslib', import.meta.url), 'utf8');

function bridge(origin, referrer = '') {
  const events = [];
  const library = {};
  const window = {
    parent: { postMessage: (data, target) => events.push({ data: JSON.parse(JSON.stringify(data)), target }) },
    location: { ancestorOrigins: [origin] },
  };
  const document = { referrer, visibilityState: 'visible' };
  const context = { window, document, mergeInto: Object.assign, LibraryManager: { library }, URL, UTF8ToString: s => s };
  runInNewContext(source, context);
  runInNewContext(readFileSync(new URL('../Runtime/Plugins/WebGL/VhrJourney.jslib', import.meta.url), 'utf8'), context);
  context.vhrQualitySend = library.$vhrQualitySend;
  return { events, document, sample: library.VhrQuality_Sample, error: library.VhrQuality_Error, signal: library.VhrJourneySignal };
}

test('journey messages target the exact VHR parent only', () => {
  const api = bridge(undefined, 'https://vhrgames.ru/game/test');
  api.signal('enter', 'workshop', 0);
  assert.deepEqual(api.events, [{ target:'https://vhrgames.ru', data:{ type:'vhr:sdk:journey', kind:'enter', key:'workshop', value:0 } }]);
  const untrusted = bridge('https://unrelated.example', 'https://vhrgames.ru/');
  untrusted.signal('win','workshop',0);
  assert.equal(untrusted.events.length,0);
});

test('sends bounded performance counters to the immediate host', () => {
  const api = bridge('https://vhrgames.ru');
  api.sample(58, 240, 680);
  api.sample(60, -1, 0);
  assert.deepEqual(api.events, [
    { target:'https://vhrgames.ru', data:{ type:'vhr:sdk:performance', fps:58, memoryMb:240, sceneLoadMs:680 } },
    { target:'https://vhrgames.ru', data:{ type:'vhr:sdk:performance', fps:60, memoryMb:null, sceneLoadMs:null } },
  ]);
});

test('excludes hidden frames and invalid FPS', () => {
  const api = bridge('https://vhrgames.ru');
  for (const fps of [0, -1, 501, 10.1, NaN, undefined]) api.sample(fps, 500, 300);
  api.document.visibilityState = 'hidden';
  api.sample(30, 200, 200);
  assert.equal(api.events.length, 0);
});

test('no messages to unrelated origins, blank documents or insecure production origins', () => {
  for (const origin of ['https://vhrgames.ru.example.net', '', 'https://notvhrgames.ru', 'http://vhrgames.ru', 'null']) {
    const api = bridge(origin);
    api.sample(33, 250, 50);
    api.error(0, 'c0ffee00');
    assert.equal(api.events.length, 0);
  }
});

test('referrer fallback only discloses a stack group and type', () => {
  const api = bridge(null, 'https://www.vhrgames.ru/game/demo?foo=bar');
  api.error(1, 'user message');
  api.error(2, 'file.txt');
  api.error(0.1, 'c0ffee00');
  api.error(0, 'c0ffee00');
  assert.deepEqual(api.events, [{ target:'https://www.vhrgames.ru',
    data:{ type:'vhr:sdk:error', category:'exception', code:'c0ffee00' } }]);
});
