// A small web app with one report page, drawn by the canvasctl command.
// "/" is your page, with the report in a frame. "/report" is the report itself.
// Your database connection is in my-database.mjs; this file never sees it.
import { execFile } from 'node:child_process';
import fs from 'node:fs/promises';
import http from 'node:http';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { dialect, runQuery } from './my-database.mjs';

const recipe = path.join(path.dirname(fileURLToPath(import.meta.url)), 'report.json');
const canvasctlPath = process.env.CANVASCTL || 'canvasctl';
const port = Number(process.env.PORT || 3000);

const home = `<!doctype html><meta charset="utf-8"><title>My app</title>
<h1>My app</h1>
<iframe src="/report" sandbox style="width:100%;height:900px;border:1px solid #ccc"></iframe>
`;

// The report page carries no script. These headers keep it that way even if the page is changed later.
const reportHeaders = {
  'Content-Type': 'text/html; charset=utf-8',
  'Content-Security-Policy': "default-src 'none'; style-src 'unsafe-inline'; img-src data:",
  'X-Content-Type-Options': 'nosniff',
  'Cache-Control': 'no-store',
};

function canvasctl(args) {
  return new Promise((resolve, reject) => {
    execFile(canvasctlPath, args, { encoding: 'utf8', timeout: 60000, maxBuffer: 20 * 1024 * 1024 }, (error, stdout, stderr) => {
      if (!error) return resolve({ code: 0, stdout });
      if (error.code === 3) return resolve({ code: 3, stdout }); // run these queries too, then draw again
      reject(new Error(stdout + stderr || error.message));
    });
  });
}

// plan: which queries does the recipe need? Run them on your database. draw: turn the rows into the page.
async function reportHtml() {
  let { queries } = JSON.parse((await canvasctl(['plan', recipe, '--dialect', dialect])).stdout);
  const rows = {};
  const folder = await fs.mkdtemp(path.join(os.tmpdir(), 'canvario-'));
  try {
    const rowsPath = path.join(folder, 'rows.json');
    const pagePath = path.join(folder, 'page.html');
    for (let round = 0; round < 5; round++) {
      for (const query of queries) rows[query.id] = await runQuery(query.sql);
      await fs.writeFile(rowsPath, JSON.stringify(rows));
      const draw = await canvasctl(['draw', recipe, '--rows', rowsPath, '--dialect', dialect, '--out', pagePath]);
      if (draw.code === 0) return await fs.readFile(pagePath);
      queries = JSON.parse(draw.stdout).queries;
    }
    throw new Error('The report kept asking for more queries.');
  } finally {
    await fs.rm(folder, { recursive: true, force: true });
  }
}

function send(response, status, headers, body) {
  response.writeHead(status, headers);
  response.end(body);
}

const text = { 'Content-Type': 'text/plain; charset=utf-8' };

const server = http.createServer(async (request, response) => {
  const route = request.url.split('?')[0];
  if (route === '/') return send(response, 200, { 'Content-Type': 'text/html; charset=utf-8' }, home);
  if (route !== '/report') return send(response, 404, text, 'Not found');
  // Put your own sign-in check here before the page is returned.
  try {
    send(response, 200, reportHeaders, await reportHtml());
  } catch (error) {
    console.error('Report failed:', error.message); // the details stay on the server, never in the browser
    send(response, 500, text, 'The report could not be drawn. See the server window.');
  }
});

// 127.0.0.1: only this computer can open it. Add a sign-in before you let anyone else reach it.
server.listen(port, '127.0.0.1', () => console.log(`Open http://127.0.0.1:${port}/  (Ctrl+C stops it)`));
