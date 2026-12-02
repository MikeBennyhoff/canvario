# Windows 11 starter (WPF)

A desktop window that shows one report from the repository's invented demo data (`examples/data`), drawn by BPS.Canvario inside a locked-down WebView2. A Refresh button draws it again. There is no database to install.

## Run it

1. Build the package feed once: run `tools\Pack-DevKit.ps1`. The starter uses packages made from this repository's source.
2. In this folder: `dotnet run`. Needs Windows 11 and the WebView2 runtime (already on Windows 11).

To save a picture of the page and close (a check that it works): `CanvarioStarterWpf.exe --screenshot <file.png>`.

## What is where

| File | What it is |
|---|---|
| `report.json` | The report: one recipe. Check it with `canvasctl validate report.json`. |
| `MyDatabase.cs` | **The one file to change to use your own database.** As shipped it loads the demo CSV file in memory with DuckDB. |
| `MainWindow.xaml.cs` | Starts the web view, draws the report, handles Refresh. The `CanvasSqlDialect.DuckDb` argument says which SQL flavor to write. |
| `Lockdown.cs` | Copied from the Canvario viewer. No script, no links, no network, no downloads, no permissions in the page. **Do not loosen it.** |

## Use your own database

1. In `MyDatabase.cs`, replace the demo loading and the query function with your own driver. Keep the rule: one dictionary per row, every value a string.
2. In `MainWindow.xaml.cs`, change `CanvasSqlDialect.DuckDb` to `Postgres`, `SqlServer`, `MySql` or `Sqlite`.
3. In `report.json`, set `table` (and `schema`) and the column names in each block.
4. In `Starter.csproj`, remove the DuckDB package and the demo data line.

## Notes

- A page is shown with `NavigateToString`, which takes up to 2 MB. A report with very many rows in a table can pass that; use a `limit` in the recipe.
- The database account should be **read-only** on the tables the report uses.
- Windows only, so this project is not in the main solution file.
