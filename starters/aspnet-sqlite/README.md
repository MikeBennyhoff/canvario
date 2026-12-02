# ASP.NET starter (SQLite)

A web app with one report page. It reads sample data from a SQLite file and draws the report with BPS.Canvario. The page has no script.

## Run it

1. Build the package feed once (until `BPS.Canvario` is on nuget.org): run `canvario\tools\Pack-DevKit.ps1`.
2. In this folder: `dotnet run`, then open the address it prints. `/` shows your page with the report in a frame. `/report` is the report itself.

## What is where

| File | What it is |
|---|---|
| `report.json` | The report: one recipe. Change it and reload the page. Check it with `canvasctl validate report.json`. |
| `MyDatabase.cs` | **The one file to change to use your own database.** It runs the SQL Canvario writes and returns the rows. Your connection lives here only. |
| `Program.cs` | Two routes: your page (`/`) and the report (`/report`). The `CanvasSqlDialect.Sqlite` argument says which SQL flavor to write. |
| `seed.sql` | Invented sample data. The app creates `sample.db` from it the first time it runs. |

## Use your own database

1. In `MyDatabase.cs`, replace the SQLite connection with yours (Npgsql, SqlClient, MySqlConnector...). Keep the rule: one dictionary per row, every value a string.
2. In `Program.cs`, change `CanvasSqlDialect.Sqlite` to `Postgres`, `SqlServer` or `MySql`.
3. In `report.json`, set `table` (and `schema` if you use one) to your table, and the column names in each block.

## Check list for an app that is not a toy

- Give the database account **read-only** rights on the tables the report uses.
- Keep the report route behind your own sign-in, as you would any page that shows business numbers.
- Keep the `sandbox` on the frame and the headers on `/report`. The page needs no script, so none is allowed.
