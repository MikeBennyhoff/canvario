'use strict';
// Pure-logic tests need nothing installed. The loop test runs only when CANVASCTL points at a built canvasctl and CANVARIO_EXAMPLES at canvario\examples.
const test = require('node:test');
const assert = require('node:assert');
const path = require('node:path');
const { _cell, DIALECTS, plan, draw, render, CanvasctlError } = require('../index.js');

test('cells become text, plain numbers, booleans or null', () => {
  assert.strictEqual(_cell(null), null);
  assert.strictEqual(_cell(undefined), null);
  assert.strictEqual(_cell(5n), '5');
  assert.strictEqual(_cell(new Date('2026-03-04T00:00:00Z')), '2026-03-04');
  assert.strictEqual(_cell(new Date('2026-03-04T05:06:07Z')), '2026-03-04 05:06:07');
  assert.strictEqual(_cell(12.5), 12.5);
  assert.throws(() => _cell({ a: 1 }), CanvasctlError);
});

test('an unknown dialect is refused before anything runs', async () => {
  await assert.rejects(() => plan({}, { dialect: 'oracle' }), /Unknown dialect/);
  assert.ok(DIALECTS.includes('postgres'));
});

test('a missing canvasctl says how to install it', async () => {
  await assert.rejects(() => plan('x.json', { canvasctl: path.join(__dirname, 'no-such-canvasctl.exe') }), /was not found/);
});

const live = process.env.CANVASCTL && process.env.CANVARIO_EXAMPLES;
test('plan, run the queries, draw (needs canvasctl)', { skip: !live }, async () => {
  const recipe = path.join(process.env.CANVARIO_EXAMPLES, '01-kpi-total.json');
  const p = await plan(recipe);
  assert.ok(p.queries.length > 0 && !p.complete);
  const first = await draw(recipe, {});
  assert.strictEqual(first.complete, false);
  assert.ok(first.queries.length > 0);
  // a runner that answers every query with one row of totals: enough to prove the loop and the page
  const html = await render(recipe, async () => [{ Value: 42 }]);
  assert.ok(html.startsWith('<!DOCTYPE html>') || html.includes('<html'));
});
