# Ask your AI to add reports to your app

This page is for people who build with an AI coding tool (Claude Code, Cursor, GitHub Copilot, Windsurf and others) and want it to do the work. You do not need to know how Canvario works inside. Copy a prompt, fill in the parts in `[brackets]`, and paste it into your tool.

If you would rather read how it works first, see [add-to-your-app.md](add-to-your-app.md).

## Before you start: two things that make the AI much better at this

**1. Tell it where Canvario is.** The prompts below already point the AI at this repository, `https://github.com/MikeBennyhoff/canvario`, so it can read the docs and the starters itself.

**2. Give it the rules once.** Copy the block in [agents-block.md](agents-block.md) into your project's `AGENTS.md` file (or `CLAUDE.md`, or your tool's rules file). After that, the AI follows the same rules in every chat, and your later prompts can be one sentence. The first prompt below does this for you.

**One thing to know if your app is not .NET** (Next.js, Node, Python and others): the drawing is done by a small program, `canvasctl`, which needs the [.NET 10 SDK](https://dotnet.microsoft.com/download) installed wherever your app runs. That means your own computer **and** the server you deploy to. Check that your host lets you install it before you build on this; some serverless hosts do not.

## Prompt 1: add Canvario to my app

Use this once, at the start.

```text
I want to add report pages to this app using Canvario, an open-source library.

Read these first, in the Canvario repository at https://github.com/MikeBennyhoff/canvario:
- llms.txt
- docs/add-to-your-app.md
- docs/agents-block.md
- the starter that is closest to my app, in the starters folder

About my app:
- It is a [Next.js / ASP.NET / WPF / Python Flask / other] app.
- My database is [PostgreSQL / SQL Server / MySQL / SQLite / DuckDB].
- The table I want a report on is [table name]. Look at the real schema before you use any column name.

Please do this, in order, and stop to show me after step 4:
1. Copy the block from docs/agents-block.md into this project's AGENTS.md (create the file if it is missing).
2. Install Canvario the way docs/add-to-your-app.md says for my kind of app.
3. Write ONE query function that runs a SQL string on my existing database connection and returns the rows. Reuse the connection code this app already has. Return every value as text or a plain number.
4. Write a first recipe file, report.json, with one total and one chart for my table. Check it with "canvasctl validate report.json" and fix everything it prints.
5. Add a route or screen that draws the report and shows it the safe way for my kind of app (a sandboxed iframe with the headers from the guide, or a locked-down WebView2).
6. Run the app and confirm the report page loads. Tell me the address or screen to open.

Rules: never write report HTML or chart code by hand; never put a connection string, password or key in the recipe; do not turn on script in the report page; put the report behind the same sign-in as the rest of my app.
```

## Prompt 2: make a new report

```text
Add a new Canvario report called [name] for the table [table name].

It should show:
- [a big number: total sales this year]
- [a chart: sales by region, biggest first]
- [a table: top 10 customers by sales]

Look at the real table schema first and use only column names that exist, spelled exactly. Write it as a new recipe file next to the existing one, check it with "canvasctl validate", fix every PROBLEM and WARNING, and add it to the app the same way the existing report is shown. Do not write SQL or HTML yourself; the recipe is the only file that describes the report.
```

Describe what you want to see in plain words. You do not need to know the block types; the AI picks them.

## Prompt 3: change a report

```text
In the Canvario recipe [report.json], [change the bar chart to show the top 5 only / add a line chart of sales by month / only count orders over 1000 / rename the title to "Weekly sales"].

Edit the recipe file only. Then run "canvasctl validate" on it and fix anything it prints. Tell me in one or two sentences what you changed.
```

## Prompt 4: a number looks wrong

```text
The Canvario report [report.json] shows [0 / a number that is too high / a number that does not match my other screen] for [which tile or chart].

Find out why before you change anything:
1. Run "canvasctl plan [report.json] --dialect [my dialect]" and show me the SQL for that block.
2. Run that SQL on my database and show me the result.
3. Check my query function: does it return every value as text or a plain number? A typed value the library does not know is read as 0.
4. Check the recipe: is it the right column, the right aggregate (sum, count, avg, max, min) and the right filters?

Tell me which of these is the cause, then fix only that.
```

## Prompt 5: move from the demo data to my real database

Use this if you started from one of the starters.

```text
This app was started from the Canvario [aspnet / wpf / nextjs] starter and still shows the demo data.

Switch it to my real database: [PostgreSQL / SQL Server / MySQL], using the connection this project already has in [file or setting name]. Do not paste a connection string into the code or the recipe; read it from the same place the rest of the app does.

1. Write the query function (MyDatabase.cs or lib/my-database.js) with my database driver. Keep the rule: one row object per row, every value text or a plain number.
2. Change the dialect setting to match my database.
3. Update report.json: the table, the schema if I use one, and the column names, from the real schema.
4. Run "canvasctl validate report.json", then run the app and confirm the page draws.
5. Remove what only the demo needed: the DuckDB package and demo data line (.NET), or the demo function in lib/report.js (Next.js).
```

## Prompt 6: check that it is safe before I ship

```text
Review how this app uses Canvario against the "Show the page safely" section of docs/add-to-your-app.md in the Canvario repository at https://github.com/MikeBennyhoff/canvario. Do not change anything yet. Report on each of these as OK or NOT OK, with the file and line:

1. The report page is shown in a sandboxed iframe, or a WebView2 with script turned off and navigation blocked.
2. The report route sends the Content-Security-Policy and X-Content-Type-Options headers from the guide.
3. The report route is behind the same sign-in as the rest of the app.
4. The database account the query function uses has read-only rights.
5. No connection string, password or key is in any recipe file or in source control.
6. Nothing a user types goes into a recipe field without being checked against a list of real table and column names.
7. Report rows and connection strings are not written to logs.

Then list the fixes you recommend, smallest first, and wait for my go-ahead.
```

## Tips for good results

| Do | Why |
|---|---|
| Name your database and your framework in the first prompt | The AI then picks the right starter and the right SQL dialect |
| Tell it to look at the real schema first | A column name that does not exist is the most common failure |
| Ask for one report at a time | Small steps are easy to check and easy to undo |
| Let it run `canvasctl validate` after every change | The command tells the AI exactly what is wrong, in plain words |
| Say what you want to **see**, not how to build it | "Sales by region, biggest first" is enough |
| Ask it to stop and show you before big steps | You stay in control of what goes into your app |

| Do not | Why |
|---|---|
| Let it write report HTML or chart code by hand | The recipe is the report. Hand-written pages skip every check |
| Let it turn on script or loosen the frame to "make it work" | The page needs no script. If something does not show, the cause is somewhere else |
| Paste a connection string or password into the chat or a recipe | The connection belongs in your app's own settings |
| Accept "it works" without opening the page | Ask for the address and look at the numbers yourself |

## If the AI gets stuck

- **It says the package cannot be found.** The packages may not be published yet. Tell it: "Build the packages from the Canvario repository with tools\Pack-DevKit.ps1 and install from that folder, as docs/add-to-your-app.md says."
- **It keeps guessing column names.** Paste the table's column list into the chat, or tell it the command that prints your schema.
- **It wants to write its own chart code.** Tell it: "Use a Canvario recipe only. Read docs/writing-recipes.md and pick the closest file in the examples folder."
- **The page is blank.** Ask it to open the report route by itself (not inside the frame) and read you the error.

For AI tools that can use an MCP server, [mcp.md](mcp.md) describes a small helper that lets the tool check and draw recipes directly.
