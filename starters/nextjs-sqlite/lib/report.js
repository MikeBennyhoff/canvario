// Loads report.json, lets Canvario plan its queries, runs them on your database, returns the page as HTML.
import fs from 'node:fs';
import path from 'node:path';
import { render } from 'bps-canvario';
import { runQuery } from './my-database.js';

// sqlserver, postgres, sqlite, duckdb or mysql: the flavor of SQL Canvario writes.
const dialect = 'sqlite';

export async function reportHtml() {
  const recipe = JSON.parse(fs.readFileSync(path.join(process.cwd(), 'report.json'), 'utf8'));
  return render(recipe, runQuery, { dialect });
}

// The page carries no script. These headers keep it that way even if the page is changed later.
export const reportHeaders = {
  'Content-Type': 'text/html; charset=utf-8',
  'Content-Security-Policy': "default-src 'none'; style-src 'unsafe-inline'; img-src data:",
  'X-Content-Type-Options': 'nosniff',
  'Cache-Control': 'no-store',
};
