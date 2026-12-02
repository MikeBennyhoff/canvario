# BPS.Canvario

Turns a small JSON recipe into one self-contained HTML report page. No script runs in the page.

You give it a function that runs a SQL query and returns rows. It writes the queries, draws the page and hands you the HTML. Your database connection stays in your own code.

```csharp
using System.Text.Json;
using System.Text.Json.Serialization;
using BPS.Canvario;

var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };
var recipe = JsonSerializer.Deserialize<CanvasRecipe>(File.ReadAllText("report.json"), options)!;

// Your function: run the SQL on your own database, return one dictionary per row.
// Return every value as a string (or a plain number): that is what the renderer reads.
CanvasRecipeRenderer.QueryRunner run = async (sql, ct) => await MyDatabase.QueryAsync(sql, ct);

string html = await CanvasRecipeRenderer.RenderAsync(recipe, run, default, CanvasSqlDialect.Postgres);
```

`CanvasSqlDialect` picks the SQL flavor: `SqlServer` (the default), `Postgres`, `Sqlite`, `DuckDb` or `MySql`.

Check a recipe before you draw it with `CanvasRecipeValidator.ValidateStructure(recipe.Blocks)` and `CanvasRecipeLint.UnknownFields(json)`.

Licensed under Apache 2.0.
