# Common mistakes and what to do

The messages below are the real ones, captured from the reference implementation. The ones that come from the Canvario library are checked by `conformance/cases.json`, so they cannot go stale. A message that comes from the database (it says `Binder Error` or `Catalog Error`) is only an example: it differs by source.

## The recipe is refused

| You wrote | The message | Fix |
|---|---|---|
| A data block with no `query` | `Kpi leaf 'k' needs a Query.` | Add `"query": { "measure": "..." }`. Only `Text` and containers have no query. |
| A `Line`, `Bar` or `Table` with no `dimension` | `'l': Line leaf needs a Dimension.` | Add `"dimension": "<column to group by>"`. |
| A `Bar` or `Table` with no `measure` | `'b': Bar leaf needs query.measure` | Add `"measure": "<column to total>"`. A `Kpi` may use `measures` or `breakdownDimension` instead. |
| `totalLabel` without a total | `'k': totalLabel is set but needs at least one of totalCountColumn/totalValueMeasure.` | Add `totalCountColumn` or `totalValueMeasure`, or remove `totalLabel`. |
| A `Matrix` with `columnDimension` | `'m': matrix ColumnDimension (a true two-dimension crosstab) is not yet built.` | Use a `Table`, or a stacked `Bar` with `seriesDimension`. |
| `"type": "Pie"` (or any unknown type) | `The recipe has a wrong shape: ...` | A pie is not a block type. Use `Bar` with `renderAs: pie`, `donut` or `treemap` for part of a whole. Types: Row, Grid, Section, Kpi, Line, Bar, Table, Matrix, Text. |
| `"blocks": []` | `The recipe needs a "blocks" list with at least one block.` | Add a block. |
| No `warehouseId` | `The recipe needs a "warehouseId" naming its data source.` | Add the source name from `sources.json`. |
| A broken file (a missing comma, a quote) | `The file is not valid JSON: ...` | Fix the JSON at the position the message gives. |
| A field that is an array where an object belongs (or the reverse) | `The recipe has a wrong shape: ...` | Compare with the example. |

## The recipe is accepted but cannot be drawn

| You wrote | The message | Fix |
|---|---|---|
| SQL or punctuation in a column name (`"Amount); DROP TABLE x"`) | `... is not a valid identifier.` | A name is letters, digits and underscores only, starting with a letter or underscore. |
| A filter value that is an expression (`"1 OR 1=1"`) | `... is not a valid filter value` | Use a plain number or an ISO date (`2026-01-31`). |
| `max` and `maxExclusive` on one filter | `filter on 'Amount' sets both Max and MaxExclusive` | Use one of them. |
| `"limit": -5` or `0` | `limit must be a positive number (got -5).` | Use a positive number, or leave `limit` out. |
| An aggregate that does not exist (`median`) | `block 'b' (Kpi): aggregate 'median' is not allowed — must be one of sum, count, avg, max, min.` | Use one of the five. |
| One entry in `seriesSources` | `seriesSources leaf needs at least 2 sources ...` | Use at least two, or leave it out and use `measure` and `table` directly. |
| A misspelled column (`"Ammount"`) | `The report could not be drawn: ...` and the database's own message | Copy the name from the CSV header. |
| A table that does not exist, or the wrong `schema` | `The report could not be drawn: Catalog Error: Table with name Opportunity does not exist!` | `schema` is the folder under `data`; `table` is the file name without `.csv`. |
| A column that exists on both joined tables (`Id`) | `Binder Error: Ambiguous reference to column name "Id" ...` | Use a column that exists on one table only. |
| Totalling a text column (`sum` of `StageName`) | `Binder Error: No function matches ... sum(VARCHAR)` | Total a number column, or use `"aggregate": "count"`. |

## Accepted, drawn, and wrong: the quiet ones

These give no error, which is why they are dangerous.

- **A misspelled field.** `canvasctl` prints `WARNING`: the field is ignored and does nothing. `"colour"` or `"aggregrate"` are typical. (Field names are not case-sensitive, so `"sortdir"` is fine.)
- **A presentation that fell back.** A treemap over more than 8 categories, or with negative values, is drawn as plain bars. `canvasctl` prints `NOTE (drawn plainer than asked)`. Reduce the categories (a `limit`, a filter) or choose bars on purpose.
- **A KPI that shows the wrong total.** A filter on the block restricts only that block; a filter at the top restricts every block. Check which one you meant.
- **Counting the wrong thing.** `sum` of an `Id` column is meaningless; use `"aggregate": "count"`.
- **Money shown as a bare number.** Add `"valueType": "money"`. If the column already holds thousands of dollars, add `"valueScale": 1000` on a `Kpi`.
- **A repeated plan figure counted many times** (`planMeasure` with a breakdown): set `planDistinctByColumn` to the column the plan value is constant per.
- **Names that look right but are not** (`StageName` vs `Stage`): the drawing check catches a missing column, but only `validate --render` runs it. A plain `validate` does not need the data and so cannot see this.

## When you are stuck

Go back to the nearest file in `examples/` and change one thing at a time, checking after each change.
