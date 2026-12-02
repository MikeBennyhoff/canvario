# canvario-mcp: let an AI app work on a report without copy and paste

`canvario-mcp` is a small program that speaks the Model Context Protocol (MCP) over standard input and output. An AI app that supports MCP (Claude Desktop, Cursor and others) can start it and call seven tools. It is **not** a chat inside the viewer: the AI app is where you talk; this program only lets that app check and read about Canvario reports.

It starts no other program, opens no network connection, holds no connection details, and never returns data rows or SQL.

## The tools

| Tool | What it does |
|---|---|
| `validate_report` | Checks a report file exactly as the viewer does and answers `OK` or lists the problems in plain words, plus notes such as "this chart is empty". The AI should call it after every edit. |
| `render_report_page` | Draws the report and saves one self-contained `.html` page (no script, no other file). The page must be saved in the report's folder or the temp folder. Nothing is written if the report has problems. |
| `get_instructions` | The rules for writing a report (shape, query, colouring one bar, what never to do), with the report file named first. |
| `read_selection` | What you have selected in the viewer right now (block ids, bars or rows by label, your note), read from `.canvario/<report file name>.selection.json`. |
| `list_examples` / `get_example` | The shipped example reports, one line each, and the text of one to copy. |
| `get_schema` | The JSON Schema of a report, generated from the same code the viewer uses. |

A report path must be the full path of an existing `.json` file. Files over 2 MB are refused, like the viewer does.

## Install

1. Build it once (needs the .NET 10 SDK): `dotnet publish canvario/src/Canvario.Mcp/Canvario.Mcp.csproj -c Release -r win-x64 --self-contained false -o C:\Tools\canvario-mcp`. The folder holds `canvario-mcp.exe` and the examples.
2. In your AI app's MCP settings add a server that runs that exe, by its full path. For Claude Desktop (`claude_desktop_config.json`):

```json
{
  "mcpServers": {
    "canvario": {
      "command": "C:\\Tools\\canvario-mcp\\canvario-mcp.exe",
      "env": { "CANVARIO_MCP_FOLDERS": "C:\\Reports;D:\\Work\\Canvario" }
    }
  }
}
```

   **`CANVARIO_MCP_FOLDERS` is required.** It lists the folders (full paths, separated by semicolons) the server may read reports from. With none set the server reads nothing, and a file outside the listed folders is refused. A .json file that is not a report gets a flat "does not look like a Canvario report" and none of its content is echoed.

3. Restart the AI app. Ask it, for example: "Open the report C:\reports\stage.json, read what I selected in the viewer, make that bar yellow, and check it with validate_report."

## How it fits with the viewer

Keep the viewer open on the same file. When the AI saves the file, the viewer offers the new version behind its blue bar; nothing changes on your screen until you press **Load it**. Use **Select area** first so `read_selection` can tell the AI which bar you mean.

## What it will not do

- It does not edit your report: the AI app does that, with its own file tools. This program only checks, draws and reads.
- It does not publish, schedule or share anything. For that, see [publishing.md](publishing.md).
- It does not read your data or run queries. `validate_report` checks that the data files the report needs can be found beside it, and draws the page the same way the viewer does.
