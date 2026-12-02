# Add reports to your own app

This page is for a developer who wants report pages inside an app they already have: a web app, a Windows app, or a server in any language. It takes about fifteen minutes with one of the starters.

## How it works

Every app does the same three steps. Only the last one differs.

| Step | What happens | Who does it |
|---|---|---|
| 1. Load a recipe | A report is one JSON file: which table, which blocks, which column to total and which to group by | Your app reads the file |
| 2. Run the queries | Canvario writes the SQL. Your own function runs it on your own database and hands back the rows | Your function, with your connection |
| 3. Show the page | Canvario returns one HTML page with no script in it | A frame in a web app, a WebView2 in a Windows app |

Three things follow from this design:

- **Your database connection stays in your code.** Canvario never opens a connection and never sees a connection string.
- **A recipe holds no SQL, no data and no secret.** It is safe to keep in source control and safe to let an AI tool write.
- **The page has no script.** It is plain HTML and inline styles, so it is safe to show in a locked-down frame.

## Pick your path

| Your app | Use | Start from |
|---|---|---|
| ASP.NET or any .NET server | The `BPS.Canvario` library | [`starters/aspnet`](../starters/aspnet/README.md) |
| Windows desktop (WPF, and the same idea for WinForms or WinUI) | The `BPS.Canvario` library and a WebView2 | [`starters/wpf`](../starters/wpf/README.md) |
| Next.js or any Node server | The `bps-canvario` npm wrapper | [`starters/nextjs`](../starters/nextjs/README.md) |
| Python, Go, Java, PHP or anything else | The `canvasctl` command: `plan`, then `draw` | [Any other language](#any-other-language) below |

All starters draw the same report from the invented demo data in [`../examples/data`](../examples/data), so there is no database to install.

## Install

The library and the tool need the [.NET 10 SDK](https://dotnet.microsoft.com/download). The npm wrapper also needs Node.js 18 or later (the Next.js starter needs 18.18).

For an app that is not .NET, this means the .NET 10 SDK must be installed wherever the app runs, the server you deploy to included, because the npm wrapper and the `plan` and `draw` commands all run `canvasctl`. Check that your host allows it; some serverless hosts do not.

```
dotnet add package BPS.Canvario
dotnet tool install --global BPS.Canvario.Tool
npm install bps-canvario
```

| Package | What it is |
|---|---|
| `BPS.Canvario` | The library: reads a recipe, writes the SQL, draws the page. It has no dependencies. |
| `BPS.Canvario.Tool` | The `canvasctl` command: checks a recipe, and plans and draws for other languages. |
| `bps-canvario` | A thin Node wrapper over `canvasctl`. It needs the tool installed. |

**Until the packages are on nuget.org and npm**, build them from this repository. One script makes a local folder with all three, and the starters already look there:

```
powershell -File tools\Pack-DevKit.ps1
dotnet add package BPS.Canvario --source artifacts\feed
dotnet tool install --global BPS.Canvario.Tool --add-source artifacts\feed
```

## Write and check a recipe

A small one, for a table named `sales` with the columns `Amount` and `Region`:

```json
{ "id": "sales", "title": "Sales", "warehouseId": "my-database", "table": "sales",
  "blocks": [
    { "id": "total", "type": "Kpi", "label": "Total sales",
      "query": { "measure": "Amount", "aggregate": "sum", "valueType": "money" } },
    { "id": "by-region", "type": "Bar", "title": "Sales by region",
      "query": { "measure": "Amount", "dimension": "Region", "aggregate": "sum", "sort": "Value", "sortDir": "Descending" } }
  ] }
```

`warehouseId` is a name of your choice for the data source; your app decides what it means. Add `"schema": "dbo"` if your tables sit in a schema.

Check a recipe after every change. The command prints each problem in plain words:

```
canvasctl validate report.json
```

[writing-recipes.md](writing-recipes.md) covers every block type and query field. [`../examples`](../examples) has one small recipe per idea. `canvasctl schema` prints the full JSON Schema, which most editors can use for completion.

## A .NET web app

The whole report route, from the ASP.NET starter:

```csharp
using System.Text.Json;
using System.Text.Json.Serialization;
using BPS.Canvario;

var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

app.MapGet("/report", async (CancellationToken ct) =>
{
    var recipe = JsonSerializer.Deserialize<CanvasRecipe>(File.ReadAllText("report.json"), jsonOptions)!;
    var problem = CanvasRecipeValidator.ValidateStructure(recipe.Blocks);
    if (problem is not null) return Results.Text("This report is not valid: " + problem, "text/plain", statusCode: 500);

    var html = await CanvasRecipeRenderer.RenderAsync(recipe, db.QueryAsync, ct, CanvasSqlDialect.Postgres);
    return Results.Content(html, "text/html; charset=utf-8");
});
```

`db.QueryAsync` is your query function (next section). The last argument is the SQL flavor of your database.

Show the report inside one of your own pages with a sandboxed frame:

```html
<iframe src="/report" sandbox style="width:100%;height:900px;border:0"></iframe>
```

## The query function

This is the one piece of code you write. Canvario calls it once for each query on the page.

```csharp
public async Task<List<Dictionary<string, object?>>> QueryAsync(string sql, CancellationToken ct)
{
    await using var conn = new NpgsqlConnection(_connectionString);   // your driver, your connection
    await conn.OpenAsync(ct);
    await using var cmd = conn.CreateCommand();
    cmd.CommandText = sql;
    await using var reader = await cmd.ExecuteReaderAsync(ct);
    var rows = new List<Dictionary<string, object?>>();
    while (await reader.ReadAsync(ct))
    {
        var row = new Dictionary<string, object?>(reader.FieldCount);
        for (var i = 0; i < reader.FieldCount; i++)
            row[reader.GetName(i)] = reader.IsDBNull(i) ? null : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture);
        rows.Add(row);
    }
    return rows;
}
```

The rules for what it returns:

| Rule | Why |
|---|---|
| One dictionary per row, column name to value | The library looks values up by the column names it asked for |
| **Every value a string, or a plain number** | A typed value the library does not know (a 128-bit integer, a typed decimal in some drivers) is read as 0. That gives a wrong figure with no error |
| Use the invariant culture when you convert | A comma as the decimal mark would be read wrongly |
| A database null stays `null` | Do not turn it into the text "null" |

Tell the library which SQL to write with the `CanvasSqlDialect` argument:

| Value | For |
|---|---|
| `SqlServer` (the default) | SQL Server, Azure SQL, Microsoft Fabric warehouses |
| `Postgres` | PostgreSQL |
| `MySql` | MySQL and MariaDB |
| `Sqlite` | SQLite |
| `DuckDb` | DuckDB |

The SQL is read-only: `SELECT` statements with totals and groupings. Table and column names from the recipe are accepted only when they are plain identifiers, and they are quoted for the dialect.

## A Windows app

Draw the page the same way, then show it in a WebView2 that has script turned off:

```csharp
var env = await CoreWebView2Environment.CreateAsync(null, dataFolder);
await Web.EnsureCoreWebView2Async(env);
Lockdown.Apply(Web.CoreWebView2, env);   // no script, no links, no network, no downloads

var html = await CanvasRecipeRenderer.RenderAsync(recipe, db.QueryAsync, default, CanvasSqlDialect.SqlServer);
Web.NavigateToString(html);
```

Copy `Lockdown.cs` from [`starters/wpf`](../starters/wpf) as it is. `NavigateToString` takes a page of up to 2 MB; write a larger page to a file and open that instead. To refresh, draw again and call `NavigateToString` again.

## A Node or Next.js app

```js
import { render } from 'bps-canvario';

const html = await render(recipe, async (sql) => {
  return await myDatabase.query(sql);   // an array of row objects
}, { dialect: 'postgres' });
```

`recipe` is an object or the path of a recipe file. A cell may be text, a number, a boolean, a `Date`, a `bigint` or null. The wrapper starts `canvasctl` for you; it finds it on the PATH, or at the full path in the `CANVASCTL` environment variable. Return the HTML from a route handler with the headers shown under [Show the page safely](#show-the-page-safely).

## Any other language

The same library runs inside the `canvasctl` command, so any language that can start a program and read JSON can draw a report. Your code keeps the database connection.

1. `canvasctl plan report.json --dialect postgres` prints the queries the recipe needs:

   ```json
   { "complete": false, "queries": [ { "id": "q211ce11c95b7", "sql": "SELECT SUM(\"Amount\") AS \"Amount\" FROM \"sales\";" } ] }
   ```

2. Your code runs each `sql` on your own database and writes one JSON file: query id to an array of row objects. Values are text, plain numbers or null.

   ```json
   { "q211ce11c95b7": [ { "Amount": "18250" } ] }
   ```

3. `canvasctl draw report.json --rows rows.json --dialect postgres --out page.html` writes the page. If it exits with code **3**, it printed more queries in the same JSON shape: a few blocks ask a second question after seeing the first answer. Run those, add their rows to the same file, and call `draw` again.

A complete Python version. Fill in `connect()` with your own database driver:

```python
import json, os, subprocess

CANVASCTL = os.environ.get("CANVASCTL", "canvasctl")
DIALECT = "postgres"   # sqlserver, postgres, sqlite, duckdb or mysql


def connect():
    """THE ONE FUNCTION TO CHANGE: return a connection from your database driver (psycopg, pyodbc...)."""
    raise NotImplementedError("connect to your database here")


def run_query(sql):
    """Run the SQL and return a list of row objects."""
    conn = connect()
    try:
        cur = conn.cursor()
        cur.execute(sql)
        names = [column[0] for column in cur.description]
        return [dict(zip(names, row)) for row in cur.fetchall()]
    finally:
        conn.close()


def draw_report(recipe_path, page_path, rows_path="rows.json"):
    # 1. Ask which queries the recipe needs.
    plan = subprocess.run([CANVASCTL, "plan", recipe_path, "--dialect", DIALECT],
                          capture_output=True, text=True, encoding="utf-8", check=True)
    queries = json.loads(plan.stdout)["queries"]
    rows = {}
    while True:
        # 2. Run them on your own database: query id -> list of rows.
        for q in queries:
            rows[q["id"]] = run_query(q["sql"])
        with open(rows_path, "w", encoding="utf-8") as f:
            json.dump(rows, f, default=str)
        # 3. Draw the page. Exit code 3 means it printed more queries to run.
        draw = subprocess.run([CANVASCTL, "draw", recipe_path, "--rows", rows_path, "--dialect", DIALECT, "--out", page_path],
                              capture_output=True, text=True, encoding="utf-8")
        if draw.returncode == 0:
            return
        if draw.returncode != 3:
            raise RuntimeError(draw.stdout + draw.stderr)
        queries = json.loads(draw.stdout)["queries"]


draw_report("report.json", "page.html")
```

`canvasctl` exit codes: 0 fine, 1 problems found, 2 wrong usage, 3 `draw` needs more queries.

## Show the page safely

The page needs no script, so do not allow any. That way a recipe you did not write yourself cannot make the page do anything.

| Where | Do this |
|---|---|
| Web app | Return the page from your own route and show it in `<iframe sandbox>` |
| Response headers on that route | `Content-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; img-src data:` and `X-Content-Type-Options: nosniff` |
| Windows app | WebView2 with `Lockdown.cs` from the WPF starter |

And for the app around it:

- Give the database account **read-only** rights on the tables the reports use.
- Keep the report route behind your own sign-in, like any page that shows business numbers.
- Never put a user's text into a recipe field without checking it is a real table or column name. The library refuses anything that is not a plain identifier; keep that refusal.
- Do not log the rows of a report or the connection string.

[threat-model.md](threat-model.md) has the reasoning.

## Let your AI coding tool do it

[ask-your-ai.md](ask-your-ai.md) has ready-made prompts to copy and paste, from "add Canvario to my app" to "check it is safe before I ship".

[agents-block.md](agents-block.md) is a short block of text to paste into your repository's `AGENTS.md` or your AI tool's rules file. It tells the tool how to add and change reports in your app: edit the recipe, run `canvasctl validate`, never write report HTML by hand. [`../llms.txt`](../llms.txt) is the same information as an index for tools that read that file.

## When something goes wrong

| What you see | Likely cause |
|---|---|
| A figure shows 0 but the database has a value | The query function returned a typed value. Return strings |
| "This report is not valid" | Run `canvasctl validate report.json` and fix what it prints. See [common-mistakes.md](common-mistakes.md) |
| A database error about a table or column | A name in the recipe does not match the database, or the dialect is wrong for your database |
| An empty frame in the browser | The frame's route returned an error. Open the route by itself to read it |
| `canvasctl` is not found (Node or Python) | Install the tool, or set `CANVASCTL` to the full path of the program |
