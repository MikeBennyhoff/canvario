# AGENTS.md block for an app that uses Canvario

Copy everything between the two lines into your repository's `AGENTS.md` (or `CLAUDE.md`, or your AI tool's rules file). It tells an AI coding tool how to add and change reports in your app. Nothing in it is specific to one tool.

---

## Reports (Canvario)

This app draws reports with the `BPS.Canvario` package. A report is ONE JSON file (a "recipe"). The library writes the SQL, runs it through this app's own database function, and returns one self-contained HTML page with no script in it.

**Do**
- Add or change a report by editing its recipe file only. Never write report HTML or chart code by hand.
- Check a recipe after every change: `canvasctl validate <recipe.json>`. Fix every problem it prints before moving on. (Install once: `dotnet tool install BPS.Canvario.Tool`.)
- Print the full recipe format with `canvasctl schema`.
- Use only column and table names that exist in the database, spelled exactly. Look at the real schema first.
- Keep the database connection in ONE place (the query function, `MyDatabase.cs` in the starters). The recipe never holds a connection string, a password or a key.

**Recipe in one screen**

```json
{ "id": "sales", "title": "Sales", "warehouseId": "my-database", "schema": "dbo", "table": "sales",
  "blocks": [
    { "id": "total", "type": "Kpi", "label": "Total sales", "query": { "measure": "Amount", "aggregate": "sum", "valueType": "money" } },
    { "id": "by-region", "type": "Bar", "title": "By region", "query": { "measure": "Amount", "dimension": "Region", "aggregate": "sum", "sort": "Value", "sortDir": "Descending" } }
  ] }
```

Block types: `Kpi` (one number, a strip with `measures`, or a breakdown), `Bar`, `Line`, `Table`; layout `Section`, `Row`, `Grid` (hold `children`), and `Text`. Every block has a unique `id`. `aggregate` is `sum`, `count`, `avg`, `max` or `min`. A `Bar`, `Line` or `Table` needs a `dimension`. Filters: `{ "column": "Amount", "min": "10000" }`, `{ "column": "Region", "in": ["East"] }`. Dates: `period` with `start` and `endExclusive`.

**Draw the page (C#)**

```csharp
var recipe = JsonSerializer.Deserialize<CanvasRecipe>(File.ReadAllText("report.json"),
    new JsonSerializerOptions { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } })!;
string html = await CanvasRecipeRenderer.RenderAsync(recipe, db.QueryAsync, ct, CanvasSqlDialect.Postgres);
```

`CanvasSqlDialect` is `SqlServer` (default), `Postgres`, `Sqlite`, `DuckDb` or `MySql`: the SQL flavor of this app's database.

**The query function** takes `(string sql, CancellationToken ct)` and returns `Task<List<Dictionary<string, object?>>>`: one dictionary per row, column name to value. **Return every value as a string** (`Convert.ToString(value, CultureInfo.InvariantCulture)`), or a plain number. Anything else (a 128-bit integer, a typed decimal in some drivers) is read as 0 and gives a wrong figure with no error.

**Draw the page (Node, Python or any other language)**: the same library runs inside the `canvasctl` command, so the app does three steps and keeps its own database connection:

1. `canvasctl plan report.json --dialect postgres` prints JSON: `{ "complete": false, "queries": [ { "id": "q1a2b...", "sql": "SELECT ..." } ] }`.
2. Your code runs each `sql` on your own database and writes one JSON object, query id to an array of row objects: `{ "q1a2b...": [ { "Region": "East", "Value": "1200" } ] }`. Values are text, plain numbers or null.
3. `canvasctl draw report.json --rows rows.json --dialect postgres --out page.html` writes the page. If it exits with code **3**, it printed more queries (a block asks a second question after seeing the first answer's rows): run those too, add their rows to the same file, and call `draw` again.

Node has a wrapper that does the loop: `npm install bps-canvario`, then `const html = await render(recipe, async (sql) => rows, { dialect: 'postgres' })` where `rows` is an array of row objects. In Python, run the two commands with `subprocess` and read the JSON. Dialects: `sqlserver` (default), `postgres`, `sqlite`, `duckdb`, `mysql`. See `starters/nextjs-sqlite`.

**Show the page**
- Windows 11 app: a WebView2 with script off and navigation blocked; copy `Lockdown.cs` from `starters/wpf-sqlite`. Show it with `NavigateToString(html)`.
- Web app: return the HTML from your own route and show it in an `<iframe sandbox>`, with `Content-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; img-src data:`. See `starters/aspnet-sqlite`.
- Next.js or another Node server: return the HTML from a route handler with the same headers and show it in an `<iframe sandbox>`. See `starters/nextjs-sqlite`.

**Never**
- Never put a user's text into a recipe field without checking it is a real column or table name. The library refuses anything that is not a plain identifier, so keep that refusal.
- Never allow script in the page, and never loosen the lockdown or the headers to make something work.
- Never log the rows of a report, or the connection string.
- Give the database account read-only rights on the tables the reports use.

---
