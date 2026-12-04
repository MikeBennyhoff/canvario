# Canvario

**An open way to describe a report, a library that draws it inside your own app, and a free Windows viewer that shows it.**

A report is one JSON file, a *recipe*: which table to read, which blocks to show, and for each block which column to total and which to group by. A recipe never contains SQL, never contains data and never contains a password. Any AI, editor or script can write one. Any program that follows the spec can draw it.

> **Status: v0.1, a draft.** The spec may change without notice until v1.0. See `spec/canvario-report-spec.md`.

## Download the editor

**Canvario – The Open Canvas Editor** for Windows 11 (64-bit) is on the [Releases page](https://github.com/MikeBennyhoff/canvario/releases). Take either file from the newest release:

| File | What it is |
|---|---|
| `Canvario-Setup-<version>.exe` | The installer. Installs for your own account; no administrator needed. |
| `Canvario-<version>-win-x64.zip` | The same app as a plain folder. Unzip anywhere and run `Canvario.exe`. |

Nothing else has to be installed. From version 0.1.1 the app and the installer are **signed** by Bennyhoff Products And Services LLC. Windows may still show "Windows protected your PC" on a new release: choose **More info**, check the publisher name, then **Run anyway**. Each release is built by GitHub from the source in this repository and comes with checksums (`docs/signing.md` says how to check a download). `docs/viewer.md` is the guide to the app.

If the Releases page is empty, no version has been released yet; build it from source as shown next.

## Try it from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download). The viewer also needs Windows 11 (it uses the WebView2 runtime that ships with it).

```
dotnet run --project src/Canvario.Cli -- validate --render examples/01-kpi-total.json
dotnet run --project src/Canvario.Viewer -- examples/05-bar-by-stage.json
```

The first command checks a recipe and draws it. The second opens it in the viewer: edit the file in any editor, or ask an AI to, and the viewer offers the new version behind a banner. A bad save never blanks the page you are looking at. The viewer also keeps a history you can go back through, saves PDFs and prints (`docs/viewer.md`). `docs/signing.md` says how the releases are signed.

## Add reports to your own app

The library writes the SQL, your own function runs it on your own database, and you get back one HTML page with no script in it. Your connection stays in your code.

```csharp
var html = await CanvasRecipeRenderer.RenderAsync(recipe, db.QueryAsync, ct, CanvasSqlDialect.Postgres);
```

| Your app | Start from |
|---|---|
| ASP.NET or any .NET server | [`starters/aspnet`](starters/aspnet/README.md) |
| Windows desktop (WPF with WebView2) | [`starters/wpf`](starters/wpf/README.md) |
| Python | [`starters/python`](starters/python/README.md) |
| Node.js | [`starters/node`](starters/node/README.md) |
| Any other language | the `canvasctl plan` and `draw` commands |

**[docs/add-to-your-app.md](docs/add-to-your-app.md) is the developer guide**: install, the query function, the SQL dialects (SQL Server, PostgreSQL, MySQL, SQLite, DuckDB), showing the page safely, and a complete Python example.

The packages are on nuget.org: [`BPS.Canvario`](https://www.nuget.org/packages/BPS.Canvario) (the library) and [`BPS.Canvario.Tool`](https://www.nuget.org/packages/BPS.Canvario.Tool) (`canvasctl`).

## What is in here

| Folder | What |
|---|---|
| `spec/` | the Canvario Report Spec and its JSON Schema |
| `examples/` | 19 recipes, one per idea, with invented sample data to draw them against |
| `starters/` | small working apps that draw a report from the demo data: ASP.NET, WPF, Python and Node.js |
| `conformance/` | portable cases that say when a recipe is accepted or refused, with the exact messages |
| `docs/` | the developer guide, for an AI agent, writing recipes, common mistakes, scoring, threat model |
| `scoring/` | 30 tasks that measure how well an AI writes recipes, and the reference answers |
| `src/` | the library (`BPS.Canvario`), `canvasctl` (the command line), `canvario-mcp` (a small MCP server for AI apps, see `docs/mcp.md`), the viewer and the CSV source |
| `tests/` | the test suite, which also runs the conformance cases, the examples and the scoring set |

## Building with an AI coding tool?

**[docs/ask-your-ai.md](docs/ask-your-ai.md) has prompts to copy and paste**: add Canvario to my app, make a new report, change a report, find out why a number is wrong, switch to my real database, and check it is safe before shipping.

## For an AI agent

Give it `docs/for-ai.md` and let it run `canvasctl validate --render <recipe.json>` after every change. `docs/scoring.md` explains how to measure how well a given model does and how to report it fairly.

## Data

A recipe names its data source by a *logical name* and never holds a connection.

- **The viewer and `canvasctl validate --render`** read CSV and JSON files (`examples/data` shows the layout). A small `sources.json` beside the recipe says where the files are.
- **Your own app** reads a live database through the query function you write (see the developer guide above).

## Contributing

Pull requests are welcome; every change is reviewed. Sign off your commits (`git commit -s`): see `CONTRIBUTING.md`. Found a security problem? See `SECURITY.md` and please do not open a public issue.

## License and credit

Apache-2.0 (see `LICENSE` and `NOTICE`). Made by [BPS](https://bps-corp.com) (Bennyhoff Products and Services). The sample data is invented and is not any person's or company's.
