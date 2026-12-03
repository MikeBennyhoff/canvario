# Python starter

A web app with one report page. It reads the repository's invented demo data (`examples/data`) and draws the report with the `canvasctl` command. There is no database to install. The page has no script.

## Run it

Needs Python 3.9 or later and the [.NET 10 SDK](https://dotnet.microsoft.com/download), which `canvasctl` runs on. The SDK is needed wherever the app runs, the server you deploy to included.

1. Install the command: `dotnet tool install --global BPS.Canvario.Tool`
2. In this folder: `pip install -r requirements.txt`
3. `python app.py`, then open the address it prints. `/` shows your page with the report in a frame. `/report` is the report itself.

If `canvasctl` is not found, set the environment variable `CANVASCTL` to the full path of the program.

## What is where

| File | What it is |
|---|---|
| `report.json` | The report: one recipe. Change it and reload the page. Check it with `canvasctl validate report.json`. |
| `my_database.py` | **The one file to change to use your own database.** As shipped it loads the demo CSV file in memory with DuckDB. |
| `app.py` | Two pages (`/` and `/report`) and the loop: `canvasctl plan`, run the queries, `canvasctl draw`. |

## Use your own database

1. In `my_database.py`, replace the demo with your own driver (psycopg, pyodbc...). Keep the rule: one dictionary per row, every value text or `None`.
2. Set `DIALECT` in the same file to `postgres`, `sqlserver`, `mysql` or `sqlite`.
3. In `report.json`, set `table` (and `schema` if you use one) to your table, and the column names in each block.
4. In `requirements.txt`, remove DuckDB and add your driver.

## Check list for an app that is not a toy

- Give the database account **read-only** rights on the tables the report uses.
- Keep the report route behind your own sign-in, as you would any page that shows business numbers.
- Keep the `sandbox` on the frame and the headers on `/report`. The page needs no script, so none is allowed.
- `http.server` is for trying things out. In a real app, move the `/report` route into your own web framework.
