# Next.js starter (SQLite)

A Next.js app with one report page. It reads sample data from a SQLite file and draws the report with Canvario. The report page has no script. The same steps work in any Node server, and in Python by running the two `canvasctl` commands.

## How it works

Canvario never touches your database. Three steps, all in your code:

1. `canvasctl plan` lists the SQL the report needs.
2. Your code runs that SQL on your own database.
3. `canvasctl draw` turns the rows into the page.

The `bps-canvario` npm package does the loop for you: `render(recipe, runQuery, { dialect })`.

## Run it

Needs Node.js 22.5 or later (SQLite is built in) and the `canvasctl` command.

`canvasctl` needs the [.NET 10 SDK](https://dotnet.microsoft.com/download) wherever the app runs: your own computer and the server you deploy to. Check that your host lets you install it; some serverless hosts do not.

1. Build the local package folder once (until the packages are published): run `tools\Pack-DevKit.ps1`.
2. Install the command: `dotnet tool install BPS.Canvario.Tool --add-source artifacts\feed --global`. If you install it into a folder instead, set the environment variable `CANVASCTL` to the full path of `canvasctl.exe`.
3. In this folder: `npm install`, then `npm run dev`, and open the address it prints. `/` is your page with the report in a frame. `/report` is the report itself.
4. `npm test` checks that `/report` returns the page.

## What is where

| File | What it is |
|---|---|
| `report.json` | The report: one recipe. Change it and reload. Check it with `canvasctl validate report.json`. |
| `lib/my-database.js` | **The one file to change to use your own database.** It runs the SQL and returns the rows. Your connection lives here only. |
| `lib/report.js` | Loads the recipe, draws it, and holds the `dialect` (`sqlite` here) and the page headers. |
| `app/report/route.js` | The report route. Put your own sign-in check here. |
| `app/page.js` | Your page, with the report in a frame. |
| `seed.sql` | Invented sample data. The app creates `sample.db` from it the first time it runs. |

## Use your own database

1. In `lib/my-database.js`, replace the SQLite connection with yours (`pg`, `mysql2`, `mssql`...). Keep the rule: an array of row objects, each value text, a number or null.
2. In `lib/report.js`, change `dialect` to `postgres`, `sqlserver` or `mysql`.
3. In `report.json`, set `table` (and `schema` if you use one) and the column names in each block.

## Check list for an app that is not a toy

- Give the database account **read-only** rights on the tables the report uses.
- Keep the `/report` route behind your own sign-in, as you would any page that shows business numbers.
- Keep `sandbox` on the frame and the headers on `/report`. The page needs no script, so none is allowed.
