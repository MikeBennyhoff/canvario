# Publishing a Canvario report to readers

Canvario itself is free and makes files. **Putting a report in front of readers (Echo) or running it on a schedule (Tempo) needs BPS Data-Studio-MCP**, running on your own PC with its registered data and its sign-in. The viewer never writes to that system itself, and neither does a recipe: your AI hands the file to Data-Studio-MCP, which does the work with its own checks.

## The steps

1. **Write and check the report** with any AI and the viewer (`docs/for-ai.md`). Its `warehouseId` is a data-source *name*. To publish real figures the table and column names in the file must be the real ones in your warehouse.
2. **Import it.** Ask your AI (with Data-Studio-MCP connected) to run `import_canvas_recipe` on the file. It previews first: the name, where it would run, the table, the number of blocks and any warnings. Nothing is saved until you confirm. Use its `warehouseId` argument to map the file's data-source name to one of your registered warehouses.
3. **Draw it** with `render_canvas_recipe` and look at the picture. The page is drawn by Data-Studio-MCP against your real warehouse, so the figures are the warehouse's, not the CSV sample you may have previewed with in the viewer.
4. **Share it** with `publish_answer_page` (it previews too), then give readers access with `grant_report_access`. Who may see a page is decided there, never in the file.

## The other direction: look at a saved report in the viewer first

A report saved in Data-Studio-MCP can be written out as a Canvario file, so you can open it in the viewer, ask an AI for changes, and import it back. Ask your AI to call `get_canvas_recipe` with `outPath` set to a **new** `.json` file in an allowed folder. It writes the recipe (never data rows) and, when the folder has none, a `sources.json` that points the report's data source at a `data` folder beside it. It never overwrites a file that is already there, and a report restricted to certain roles is not written for someone who may not read it.

The viewer reads CSV files, not the warehouse, so it needs the data beside the report. To fill the `data` folder from the warehouse, ask your AI to call `export_canvas_data` (staff or Business Analyst only, and only while connected to that client):

- It first **previews**: the tables, the columns and the row counts, writing nothing. Then `confirm:true` writes one CSV per table under the folder's `data` folder.
- It writes **only the columns the report reads** (never every column of a table). A restricted column, or a column tagged personal, or one whose name looks personal and has not been tagged, stops the whole export and nothing is written.
- A table with more than 50,000 rows is **refused, not cut**: a cut table would draw wrong totals with no error. The whole export is limited to 20 MB.
- One client per folder: a marker file records the client, and another client's rows are never written there.
- **The folder now holds customer data.** Keep it confidential; do not email it or put it in a shared folder.
- **A synced folder is refused.** A folder inside OneDrive, SharePoint, Dropbox, Google Drive, iCloud or similar would copy the data off the machine by itself, so the export will not write there.
- **Declined objects stop it.** A warehouse, table or column declined on the approvals page stops the export, even though declines do not touch the raw read tools.
- **The values are scanned before anything is written.** A column holding email addresses, phone numbers, national-ID numbers or card numbers (card numbers must pass the Luhn check) stops the whole export, by column name and count, never the value. Tagging a column "internal" does not skip this scan. The preview cannot see values, so this refusal arrives on the confirm.
- **Every export is recorded** (when, who, client, report, folder, tables with columns and row counts, never values). `list_canvas_exports` shows it (staff or Business Analyst); `get_audit_log` shows the calls themselves.
- **Approval, where you want it.** `approve_canvas_export` marks a saved report approved for data export, tied to the exact report text and the client, so any edit lapses it. It stops `export_canvas_data` only where the install's export-approval setting is `true`; the default is off.
- **Checksums.** The marker records a SHA-256 for every CSV; the viewer says "DATA CHANGED since it was exported" when a file no longer matches (it still opens, because a person may edit a CSV on purpose).
- **It expires.** The marker records an expiry (14 days). The viewer says "customer data exported ... meant to be deleted by ..." and, once past, "EXPIRED". `purge_canvas_exports` (staff or Business Analyst) lists expired exports under a folder and, on `confirm:true`, deletes only each one's `data` folder and marker. It never runs by itself, never touches the report file, and an export with no expiry recorded is listed and left alone.
- It writes the data only. Write the report file into the same folder with `get_canvas_recipe` and `outPath`, then open it in the viewer.

## Good to know

- **Same checks as a normal save.** Import goes through `save_canvas_recipe`: the same licence, role, structure checks and recipe history. A recipe restricted by role cannot be overwritten by someone without that role.
- **What readers get is a drawn page**, kept as it was drawn (frozen). Echo applies its own limits to a shared page: about 200 KB, no table over 100 data rows, no script, no external links. The viewer's pages already contain no script and no external links; trim a long table with `limit`.
- **Who publishes:** the account Data-Studio-MCP is signed in as, with that account's tier. The viewer shows nothing about this and takes no part.
- **Running a report on a schedule** (Tempo) uses the saved recipe through the existing schedule tools; it is not part of the steps above and needs a data source Tempo can reach. See Data-Studio-MCP's own guide.
- **Sample data is not a registered warehouse.** The name `sample-data` draws in the viewer (from CSV files) and in Data-Studio-MCP's dashboard gallery, but **`render_canvas_recipe` refuses it** (`unknown_warehouse`). To try a Canvario example end to end, import it with `warehouseId` set to a registered warehouse that holds the same tables. A warehouse built from the same invented sales data works: the import then saves, draws and publishes like any report.
- **Echo listing:** granting access to a Canvas report may say it appears once a reader copy has been written. Publishing a page does store it for readers, but check that it opens for a reader before telling anyone it is there.
- **Nothing is automatic.** Import does not draw, share or schedule anything, and none of the later steps happens without you confirming it.

## If something is refused

| You see | Meaning |
|---|---|
| `forbidden_path` | The file is outside the folders Data-Studio-MCP may read. Put it under one of them (the message lists them). |
| `bad_recipe` / `bad_input` | The same message `canvasctl validate` gives: fix the file. |
| `not_sync_admin` | This install mirrors a shared recipe registry and your account may not save to it. |
| `forbidden` | The recipe is restricted to a role your account does not hold. |

## Getting a report into the viewer in one call

An AI that has your Data-Studio-MCP tools can use `export_canvas_report`: it writes a saved report into a folder you name (and its data, if you ask for it, under the same rules as `export_canvas_data`), or a gallery report with the sample data. It previews first, launches nothing, and tells you which file to open.
