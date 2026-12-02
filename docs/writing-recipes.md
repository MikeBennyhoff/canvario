# Writing a recipe

A recipe says which table to read and which blocks to show. For each block it names a column to total and a column to group by. The full field list is in `spec/canvario-report-spec.md`; this page is the practical version.

## 1. Pick the block by the question

| You want to show | Use | Example |
|---|---|---|
| One headline number | `Kpi` | `01-kpi-total.json` |
| A count with a condition (deals won) | `Kpi` with a `filters` entry in the query | `02-kpi-count-filtered.json` |
| Several totals in one card | `Kpi` with `measures` | `03-kpi-strip.json` |
| A card with one row per category | `Kpi` with `breakdownDimension` | `04-kpi-breakdown.json` |
| A number with a trend line | `Kpi` with `renderAs: sparkline` and a `dimension` | `16-kpi-sparkline.json` |
| Compare categories | `Bar` | `05-bar-by-stage.json` |
| Part of a whole (up to 8 categories) | `Bar` with `renderAs: treemap` | `06-bar-treemap.json` |
| Shares of a whole as a pie or donut (up to 6 categories) | `Bar` with `renderAs: pie` or `donut` | `18-bar-pie.json` |
| Mark one bar or point ("make this bar yellow") | `highlights: [{ "label": "<the bar's label>", "color": "yellow" }]` on a `Bar` or `Line` | `17-bar-highlight.json` |
| Categories split into segments | `Bar` with `seriesDimension` | `07-bar-stacked.json` |
| Bars and a line on the same categories | `Bar` with `overlayMeasure` | `14-bar-with-overlay.json` |
| A trend over time | `Line` | `08-line-by-month.json` |
| A ranked list with all numbers | `Table` with `sort`, `sortDir`, `limit` | `09-table-top-accounts.json` |
| A short top-five list | `Table` with `renderAs: callout` | `10-table-callout.json` |
| Ranked cards with bars | `Table` with `renderAs: rankedCards` | `15-ranked-cards.json` |
| Group things on one page | `Section`, `Row`, `Grid`, `Text` | `11-layout-sections.json` |
| Only one period, or only big deals | recipe-level `period` and `filters` | `12-filters-and-period.json` |
| A column that lives on a second table | one `join` | `13-join.json` |

## 2. The skeleton

```json
{
  "id": "my-report",
  "title": "My report",
  "warehouseId": "sample-data",
  "schema": "salesforce",
  "table": "Opportunity",
  "blocks": [
    { "id": "total", "type": "Kpi", "label": "Pipeline",
      "query": { "measure": "Amount", "aggregate": "sum", "valueType": "money" } }
  ]
}
```

`warehouseId` is the name of the data source (see `sources.json`). `schema` and `table` are the folder and file name of the CSV (`data/salesforce/Opportunity.csv`). A table can also be a JSON file holding an array of row objects (`data/support/Tickets.json`); use one or the other for a table, not both.

## 3. How a query reads

> "**Sum** of `Amount`, **grouped by** `StageName`, biggest first, top ten."

```json
"query": { "measure": "Amount", "aggregate": "sum", "dimension": "StageName", "sort": "Value", "sortDir": "Descending", "limit": 10 }
```

- `measure`: the column you total. `aggregate`: `sum`, `count`, `avg`, `max` or `min`. To count rows, use `"aggregate": "count"` on any column such as `Id`.
- `dimension`: the column you group by. A `Kpi` has none.
- `sort`: `"Value"` means the total you calculated. Any other column name sorts by that column.

## 4. Filters in one minute

- A range: `{ "column": "Amount", "min": "10000" }`. Values are plain numbers or dates like `2026-01-31`, nothing else.
- Categories: `{ "column": "StageName", "in": ["Closed Won"] }` or `"notIn"`.
- For the whole report put `filters` and `period` at the top; for one block put `filters` inside its `query`.

## 5. Check your work

```
canvasctl validate --render my-report.json
```

Fix every `PROBLEM`, `WARNING` and unintended `NOTE`. Then open the file in the viewer to see it.

## 6. Making it better

- Give every block a `title` that says what it shows ("Amount by stage"), not the column name.
- Put the headline numbers first (Kpi), then the charts, then the detail table.
- Do not put more than about eight blocks on one report; a report that tries to say everything says nothing.
- Never use a raw column name as a label; add `label` to a Kpi and `title` to every chart or table.
