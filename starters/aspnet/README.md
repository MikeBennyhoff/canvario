# ASP.NET starter

A web app with one report page. It reads the repository's invented demo data (`examples/data`) and draws the report with BPS.Canvario. There is no database to install. The page has no script.

## Run it

1. Build the package feed once: run `tools\Pack-DevKit.ps1`. The starter uses packages made from this repository's source.
2. In this folder: `dotnet run`, then open the address it prints. `/` shows your page with the report in a frame. `/report` is the report itself.

## What is where

| File | What it is |
|---|---|
| `report.json` | The report: one recipe. Change it and reload the page. Check it with `canvasctl validate report.json`. |
| `MyDatabase.cs` | **The one file to change to use your own database.** As shipped it loads the demo CSV file in memory with DuckDB. |
| `Program.cs` | Two routes: your page (`/`) and the report (`/report`). The `CanvasSqlDialect.DuckDb` argument says which SQL flavor to write. |

## Use your own database

1. In `MyDatabase.cs`, replace the demo loading and the query function with your own driver (Npgsql, SqlClient, MySqlConnector...). Keep the rule: one dictionary per row, every value a string.
2. In `Program.cs`, change `CanvasSqlDialect.DuckDb` to `Postgres`, `SqlServer`, `MySql` or `Sqlite`.
3. In `report.json`, set `table` (and `schema` if you use one) to your table, and the column names in each block.
4. In `Starter.csproj`, remove the DuckDB package and the demo data line.

## Check list for an app that is not a toy

- Give the database account **read-only** rights on the tables the report uses.
- Keep the report route behind your own sign-in, as you would any page that shows business numbers.
- Keep the `sandbox` on the frame and the headers on `/report`. The page needs no script, so none is allowed.
