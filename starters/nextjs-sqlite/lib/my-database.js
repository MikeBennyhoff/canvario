// THE ONE FILE TO CHANGE to use your own database.
// Canvario writes SQL; runQuery runs it and returns the rows. Your connection lives here and nowhere else.
// Rules for the rows: an array of objects, column name -> value; a value is text, a number or null.
// To use another database: replace the connection and the query call, and change `dialect` in lib/report.js.
import fs from 'node:fs';
import path from 'node:path';

// node:sqlite is built into Node 22.5 and later. It is loaded this way so the Next.js bundler leaves it alone.
const { DatabaseSync } = process.getBuiltinModule('node:sqlite');

let db;

function open() {
  if (db) return db;
  const folder = process.cwd();
  const file = path.join(folder, 'sample.db');
  const fresh = !fs.existsSync(file);
  db = new DatabaseSync(file);
  // Sample data only: creates sample.db from seed.sql the first time.
  if (fresh) db.exec(fs.readFileSync(path.join(folder, 'seed.sql'), 'utf8'));
  return db;
}

/** Called once for every query on the page. */
export async function runQuery(sql) {
  return open().prepare(sql).all();
}
