import test from 'node:test';
import assert from 'node:assert/strict';
import { apply, consumedImageTargets, successfulImageRead, offloadConsumedImages } from './image-context.mjs';

const image = (offloaded = false) => ({ type: 'image', attachment: { attachmentId: 'fixture' }, ...(offloaded ? { offloaded } : {}) });
const result = (seq, content) => ({ seq, type: 'tool/result', data: { message: { content } } });
const response = (seq, kind = 'tool-calls', interrupted = false) => ({ seq, type: 'assistant/message', data: {
  interrupted, stream: [{ type: 'chunk', chunk: { type: 'finish', reason: { kind } } }],
} });
const session = events => ({ surface: { nodes: events.map(e => e.seq) }, eventAt: seq => events.find(e => e.seq === seq),
  deriveEventMessage: event => event.type === 'user/message' ? event.data : event.data.message });

test('only images before a successful response are offloaded, keeping every new inspection frame', () => {
  const rows = [result(1, [image(), image(true), image()]), response(2), result(3, Array.from({ length: 8 }, () => image()))];
  const before = JSON.stringify(rows);
  assert.deepEqual(consumedImageTargets(session(rows)), [{ seq: 1, imageIndexes: [0, 2] }]);
  assert.equal(JSON.stringify(rows), before);
});

test('failed, interrupted, incomplete and max-token responses do not consume images', () => {
  for (const row of [response(2, 'error'), response(2, 'aborted'), response(2, 'max-tokens'), response(2, 'stop', true),
    { seq: 2, type: 'assistant/attempt', data: {} }, { seq: 2, type: 'assistant/message', data: {} }]) {
    assert.equal(successfulImageRead(row), false);
    assert.deepEqual(consumedImageTargets(session([result(1, [image()]), row])), []);
  }
});

test('initial image and complete inspection batch become references only after success', () => {
  const first = { seq: 1, type: 'user/message', data: { content: [image()] } };
  const batch = result(2, Array.from({ length: 8 }, () => image()));
  assert.deepEqual(consumedImageTargets(session([first, batch])), []);
  assert.deepEqual(consumedImageTargets(session([first, batch, response(3, 'stop')])), [
    { seq: 1, imageIndexes: [0] }, { seq: 2, imageIndexes: [0, 1, 2, 3, 4, 5, 6, 7] },
  ]);
});

test('replace consumed pixels at their original surface position, leaving the log and other messages intact', () => {
  const old = result(1, [{type:'text', text:'原回包'}, image()]), recent = result(3,[image()]);
  const fixture = session([old, response(2), recent]), appended = [];
  fixture.append = (...args) => appended.push(args);
  offloadConsumedImages(fixture, {estimateMessage:()=>13});
  assert.deepEqual(appended.map(args=>args[0]), ['compaction/prune','tool/result']);
  assert.deepEqual(appended[1][2], {surfaceOp:{op:'replace',startSeq:1,endSeq:1},sourceEventSeqs:[1]});
  assert.match(appended[1][1].message.content[1].text,/原回包的 image_id/);
  assert.match(appended[1][1].message.content[1].text,/已在当时的模型请求中交付/);
  assert.match(appended[1][1].message.content[1].text,/不能因当前未附像素就推断当时没有收到图像/);
  assert.match(appended[1][1].message.content[1].text,/不代表图像内容或辨认结果/);
  assert.equal(old.data.message.content[1].type,'image');
  assert.equal(recent.data.message.content[0].type,'image');
});

test('the DSH hook offloads only the configured active session and continues the chain', () => {
  const fixture = session([result(1, [image()]), response(2)]);
  fixture.id = 'fixture';
  const appended = [];
  fixture.append = (...args) => appended.push(args);
  let hook;
  apply({
    on(name, callback, options) {
      assert.equal(name, 'agent/pre-step');
      assert.equal(options.prepend, true);
      hook = callback;
    },
    tokenMeter: { estimateMessage: () => 1 },
  }, { sessionId: 'fixture' });
  function step(session, aborted) {
    return hook({ agent: { session }, signal: { aborted } }, () => 'next');
  }
  assert.equal(step({ id: 'other' }, false), 'next');
  assert.equal(step(fixture, true), 'next');
  assert.equal(appended.length, 0);
  assert.equal(step(fixture, false), 'next');
  assert.equal(appended.length, 2);
});
