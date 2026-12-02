# Windows 11 starter (WPF, SQLite)

A desktop window that shows one report from a SQLite file, drawn by BPS.Canvario inside a locked-down WebView2. A Refresh button draws it again.

## Run it

1. Build the package feed once (until `BPS.Canvario` is on nuget.org): run `canvario\tools\Pack-DevKit.ps1`.
2. In this folder: `dotnet run`. Needs Windows 11 and the WebView2 runtime (already on Windows 11).

To save a picture of the page and close (a check that it works): `CanvarioStarterWpf.exe --screenshot <file.png>`.

## What is where

| File | What it is |
|---|---|
| `report.json` | The report: one recipe. Check it with `canvasctl validate report.json`. |
| `MyDatabase.cs` | **The one file to change to use your own database.** It runs the SQL Canvario writes and returns the rows. |
| `MainWindow.xaml.cs` | Starts the web view, draws the report, handles Refresh. The `CanvasSqlDialect.Sqlite` argument says which SQL flavor to write. |
| `Lockdown.cs` | Copied from the Canvario viewer. No script, no links, no network, no downloads, no permissions in the page. **Do not loosen it.** |
| `seed.sql` | Invented sample data. The app creates `sample.db` from it the first time it runs. |

## Use your own database

1. In `MyDatabase.cs`, replace the SQLite connection with yours. Keep the rule: one dictionary per row, every value a string.
2. In `MainWindow.xaml.cs`, change `CanvasSqlDialect.Sqlite` to `Postgres`, `SqlServer` or `MySql`.
3. In `report.json`, set `table` (and `schema`) and the column names in each block.

## Notes

- A page is shown with `NavigateToString`, which takes up to 2 MB. A report with very many rows in a table can pass that; use a `limit` in the recipe.
- The database account should be **read-only** on the tables the report uses.
- Windows only, so this project is not in the main solution file.
