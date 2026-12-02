// Proof that the starter draws its report: the route handler is called directly (no browser, no server).
// Needs `npm install` first and canvasctl (on the PATH, or CANVASCTL set to its full path).
import test from 'node:test';
import assert from 'node:assert';
import { GET } from '../app/report/route.js';

test('the report route returns the page with its blocks and the safe headers', async () => {
  const res = await GET();
  assert.strictEqual(res.status, 200);
  assert.match(res.headers.get('content-security-policy'), /default-src 'none'/);
  assert.strictEqual(res.headers.get('x-content-type-options'), 'nosniff');
  const html = await res.text();
  for (const id of ['total', 'rows', 'by-region', 'by-month', 'top-products']) assert.ok(html.includes(id), `block ${id} is on the page`);
  assert.ok(!/<script/i.test(html), 'the page has no script');
});
