'use strict';
// bps-canvario: a thin wrapper over the canvasctl command (dotnet tool BPS.Canvario.Tool).
// INVARIANT: no database in here and no network; your code runs the SQL on your own database.
// INVARIANT: canvasctl is started with execFile (no shell); recipe and rows go through files in a private temp folder that is removed afterwards.
const { execFile } = require('node:child_process');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

const MAX_ROUNDS = 5;
const DIALECTS = ['sqlserver', 'postgres', 'sqlite', 'duckdb', 'mysql'];

class CanvasctlError extends Error {
  constructor(message, code) { super(message); this.name = 'CanvasctlError'; this.code = code; }
}

function command(opts) {
  return (opts && opts.canvasctl) || process.env.CANVASCTL || 'canvasctl';
}

function run(opts, args) {
  return new Promise((resolve) => {
    execFile(command(opts), args, { maxBuffer: 64 * 1024 * 1024, windowsHide: true }, (err, stdout, stderr) => {
      if (err && err.code === 'ENOENT') {
        resolve({ code: -1, stdout: '', stderr: 'canvasctl was not found. Install it with: dotnet tool install --global BPS.Canvario.Tool (or pass { canvasctl: "<full path>" }).' });
      } else {
        resolve({ code: err ? (typeof err.code === 'number' ? err.code : 1) : 0, stdout, stderr });
      }
    });
  });
}

function checkDialect(opts) {
  const d = opts && opts.dialect;
  if (d === undefined) return [];
  if (!DIALECTS.includes(String(d).toLowerCase())) throw new CanvasctlError(`Unknown dialect '${d}'. Use ${DIALECTS.join(', ')}.`, 2);
  return ['--dialect', String(d).toLowerCase()];
}

/** One cell as the renderer wants it: text, a plain number, true/false or null. */
function cell(v) {
  if (v === null || v === undefined) return null;
  if (typeof v === 'bigint') return v.toString();
  if (v instanceof Date) {
    const iso = v.toISOString();
    return iso.endsWith('T00:00:00.000Z') ? iso.slice(0, 10) : iso.slice(0, 19).replace('T', ' ');
  }
  if (typeof v === 'string' || typeof v === 'number' || typeof v === 'boolean') return v;
  throw new CanvasctlError('A result cell must be text, a number, true/false, a Date, a bigint or null.', 2);
}

function cleanRows(rows) {
  return rows.map((r) => Object.fromEntries(Object.entries(r).map(([k, v]) => [k, cell(v)])));
}

async function withTemp(fn) {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'canvario-'));
  try { return await fn(dir); } finally { fs.rmSync(dir, { recursive: true, force: true }); }
}

/** A recipe is a path to a .json file, or an object (written to a temp file for the command). */
function recipeFile(recipe, dir) {
  if (typeof recipe === 'string') return recipe;
  const file = path.join(dir, 'recipe.json');
  fs.writeFileSync(file, JSON.stringify(recipe));
  return file;
}

function fail(r, what) {
  const msg = (r.stderr || r.stdout || '').trim() || `${what} failed (exit ${r.code}).`;
  return new CanvasctlError(msg, r.code);
}

/** The SQL queries the recipe needs: { complete, queries: [{ id, sql }], warnings }. Pass `rows` to get the queries still missing. */
async function plan(recipe, opts = {}) {
  return withTemp(async (dir) => {
    const args = ['plan', recipeFile(recipe, dir), ...checkDialect(opts)];
    if (opts.rows) { const f = path.join(dir, 'rows.json'); fs.writeFileSync(f, JSON.stringify(opts.rows)); args.push('--rows', f); }
    const r = await run(opts, args);
    if (r.code !== 0) throw fail(r, 'plan');
    return JSON.parse(r.stdout);
  });
}

/** Draws the page from rows ({ queryId: [row objects] }): { complete: true, html } or { complete: false, queries } when more queries are needed. */
async function draw(recipe, rows, opts = {}) {
  return withTemp(async (dir) => {
    const rowsFile = path.join(dir, 'rows.json');
    fs.writeFileSync(rowsFile, JSON.stringify(rows));
    const r = await run(opts, ['draw', recipeFile(recipe, dir), '--rows', rowsFile, ...checkDialect(opts)]);
    if (r.code === 0) return { complete: true, html: r.stdout };
    if (r.code === 3) { const j = JSON.parse(r.stdout); return { complete: false, queries: j.queries, warnings: j.warnings }; }
    throw fail(r, 'draw');
  });
}

/**
 * The whole loop in one call: plan, run each query with runQuery(sql) on your own database, draw.
 * runQuery returns an array of row objects. Returns the page as an HTML string.
 */
async function render(recipe, runQuery, opts = {}) {
  const rows = {};
  let p = await plan(recipe, opts);
  for (let round = 1; round <= MAX_ROUNDS; round += 1) {
    for (const q of p.queries) rows[q.id] = cleanRows(await runQuery(q.sql));
    const d = await draw(recipe, rows, opts);
    if (d.complete) return d.html;
    p = d;
  }
  throw new CanvasctlError(`The page was still not complete after ${MAX_ROUNDS} rounds of queries.`, 3);
}

module.exports = { plan, draw, render, CanvasctlError, DIALECTS, _cell: cell };
