# bps-canvario

Draw Canvario reports from Node. A thin wrapper over the `canvasctl` command: it plans the SQL, you run it on your own database, it draws the page. No database driver and no network inside.

Needs `canvasctl` (`dotnet tool install BPS.Canvario.Tool`), on the PATH or named by the `CANVASCTL` environment variable (a full path).

```js
const { render } = require('bps-canvario');

const html = await render(recipe, async (sql) => {
  return await myDatabase.query(sql);   // an array of row objects
}, { dialect: 'postgres' });
```

`recipe` is an object or the path of a recipe `.json` file. Cells may be text, numbers, booleans, `Date`, `bigint` or null.

Lower level: `plan(recipe, { dialect })` returns `{ complete, queries: [{ id, sql }] }`; `draw(recipe, rows, { dialect })` returns `{ complete: true, html }`, or `{ complete: false, queries }` when more queries are needed. `rows` is `{ queryId: [row, ...] }`.

Dialects: `sqlserver` (default), `postgres`, `sqlite`, `duckdb`, `mysql`. Not yet on npm: `canvario/tools/Pack-DevKit.ps1` builds a local `.tgz`.
