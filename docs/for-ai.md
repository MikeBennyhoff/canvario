# For an AI agent: how to write a Canvario report

You are asked to make or change a report. A report is **one JSON file** (a recipe). You never write SQL and you never write HTML. Follow this loop.

## The loop

1. **Find the data.** Look in the folder for `sources.json` and the `data` folder. The CSV files are `data/<schema>/<table>.csv`; the first row is the column names. A table may instead be `data/<schema>/<table>.json`, an array of row objects whose keys are the column names. Read the header of each file so you use real column names.
2. **Start from an example.** Open the closest file in `examples/` (they are numbered; `docs/writing-recipes.md` says which to pick). Copy it, then change the names.
3. **Write or edit the recipe file.** Keep every block's `id` unique. Use camelCase field names.
4. **Check it:** run `canvasctl validate --render <recipe.json>`.
   - `OK:` the recipe is valid and draws.
   - `PROBLEM:` fix it. The message names the block. Read `docs/common-mistakes.md` if it is not obvious.
   - `WARNING:` a field was ignored (usually a spelling mistake). Fix it, because an ignored field does nothing.
   - `NOTE:` a block was drawn plainer than you asked (for example a pie with too many categories). Fix it or accept it on purpose.
5. **Repeat until you get `OK:` and no WARNING or NOTE** you did not intend. Then tell the person what you changed, in plain words.

## Rules that save you time

- **Names must exist.** A column or table that does not exist in the data is the most common failure. Copy names from the CSV header, exactly.
- **One table per recipe**, unless a block names its own `table`. To combine two tables, use one `join` (see `examples/13-join.json`).
- **Use the example's field names.** Do not invent fields; an unknown field is ignored and only warned about.
- **Money and counts:** add `"valueType": "money"` for dollar amounts and `"valueType": "count"` for counts.
- **Part of a whole:** use a `Bar` with `"renderAs": "pie"` or `"donut"` (up to 6 categories, no negative value) or `"treemap"` (up to 8). A pie or donut that cannot be drawn honestly comes back as a plain bar with a `NOTE`.
- **Colour one bar or point:** add `"highlights": [{ "label": "Closed Won", "color": "yellow" }]` to the `Bar` or `Line` block (beside `query`, not inside it). The label is the bar's label as drawn. Colours: yellow, orange, red, green, blue, gray, never hex. If a person pasted a selection ("Selected part: bar \"Closed Won: 3.6M\""), the label is the text before the colon. Not drawn on a treemap or stacked bars; a label that matches nothing comes back as a `NOTE`.
- **Ranking:** a `Table` with `"sort": "Value"`, `"sortDir": "Descending"` and a `limit`.
- **Do not put connection details in the recipe.** `warehouseId` is only a name; `sources.json` says where the data is.
- **Do not edit `sources.json` or the data** unless you were asked to.
- **Never put HTML or script in any text field.** Text is shown as plain text.

## Changing an existing report

Change as little as you can. Keep the `id` of every block you do not touch. After the edit run the check again. If the check fails, put the old file back and try a smaller change.

## What to say when you are done

One or two plain sentences: what the report now shows and anything you could not do. Do not paste the JSON unless asked.


If your AI app supports MCP, `canvario-mcp` gives it these checks as tools (`validate_report`, `render_report_page`, `read_selection`, and more) so nothing has to be pasted: see [mcp.md](mcp.md).
