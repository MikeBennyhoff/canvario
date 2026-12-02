// Loads report.json and returns the report page as HTML: from your database once lib/my-database.js has a
// query function, and from the repository's demo data until then.
import { execFile } from 'node:child_process';
import fs from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import { promisify } from 'node:util';
import { render } from 'bps-canvario';
import { runQuery } from './my-database.js';

// sqlserver, postgres, sqlite, duckdb or mysql: the flavor of SQL Canvario writes for YOUR database.
const dialect = 'postgres';

export async function reportHtml() {
  const recipePath = path.join(process.cwd(), 'report.json');
  if (!runQuery) return demoHtml(recipePath);
  return render(JSON.parse(await fs.readFile(recipePath, 'utf8')), runQuery, { dialect });
}

// Demo mode only: canvasctl reads a "data" folder beside the recipe, so both are copied to a temporary folder.
// Remove this function once you use your own database.
async function demoHtml(recipePath) {
  const folder = await fs.mkdtemp(path.join(os.tmpdir(), 'canvario-demo-'));
  try {
    await fs.cp(path.join(process.cwd(), '..', '..', 'examples', 'data'), path.join(folder, 'data'), { recursive: true });
    const recipe = path.join(folder, 'report.json');
    const page = path.join(folder, 'page.html');
    await fs.copyFile(recipePath, recipe);
    await promisify(execFile)(process.env.CANVASCTL || 'canvasctl', ['render', recipe, '--out', page]);
    return await fs.readFile(page, 'utf8');
  } finally {
    await fs.rm(folder, { recursive: true, force: true });
  }
}

// The page carries no script. These headers keep it that way even if the page is changed later.
export const reportHeaders = {
  'Content-Type': 'text/html; charset=utf-8',
  'Content-Security-Policy': "default-src 'none'; style-src 'unsafe-inline'; img-src data:",
  'X-Content-Type-Options': 'nosniff',
  'Cache-Control': 'no-store',
};
