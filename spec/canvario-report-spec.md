# Canvario Report Spec

**Version 0.1 (draft).** Version 0.x may change without notice; breaking changes will be listed in `CHANGES.md` once it exists. The machine-readable shape is `canvario-recipe.schema.json` (generated from the reference implementation's types and checked by a test, so it cannot drift).

## 1. What this is

A **recipe** describes one report as data: which table to read, which blocks to show, and for each block which column to total and how to group it. A recipe never contains SQL and never contains data. Any program (an AI, an editor, a script) can write one; any implementation of this spec can draw it.

This spec defines:

1. the recipe file (sections 3 to 7),
2. when a recipe is acceptable (section 8) and the exact messages that explain a refusal,
3. how a recipe names its data (section 9),
4. what a safe implementation must do with untrusted files (section 11),
5. how to prove an implementation follows the spec (section 12).

How a page looks is **not** normative in v0.1. The reference implementation draws HTML (section 10) and its drawing is the model, not the requirement.

Words: MUST, SHOULD and MAY are used in their usual sense.

## 2. Files in this repository

| File | What |
|---|---|
| `spec/canvario-recipe.schema.json` | JSON Schema of a recipe |
| `examples/*.json` | 19 recipes that are valid and draw against `examples/data` (one per idea) |
| `examples/data`, `examples/sources.json` | invented sample data and its mapping |
| `conformance/cases.json` | the portable cases an implementation is checked against |
| `scoring/` | tasks that measure how well an AI writes recipes (see `docs/scoring.md`) |

## 3. The recipe file

A recipe file is UTF-8 JSON holding **one object** (the recipe). An implementation MAY also accept the *wrapper* `{ "name": ..., "category": ..., "blurb": ..., "recipe": { ... } }` that the reference product's gallery uses; in that case the recipe is the value of `recipe`. Writers SHOULD write the bare recipe.

Reading rules for the reference implementation (other implementations SHOULD match): property names are matched case-insensitively (camelCase is the written form); comments and trailing commas are tolerated; a property the reader does not know is ignored and reported as a **warning** (never an error), because a misspelled field silently does nothing.

A file larger than 2 MB is refused (section 11).

## 4. Recipe fields

| Field | Required | Meaning |
|---|---|---|
| `id` | yes | Identifier of the recipe. |
| `title` | yes | Heading of the page. |
| `subtitle` | no | Line under the heading. |
| `warehouseId` | yes | The **logical data source** this recipe reads (a name, never a connection). See section 9. |
| `table` | yes | The table every block reads, unless a block overrides it. |
| `blocks` | yes | The report: a list of at least one block (section 5). |
| `schema` | no | Schema of `table`. |
| `join` | no | One LEFT JOIN to a lookup table, applied to every block (section 7). |
| `filters` | no | Filters applied to every block (section 7). |
| `period` | no | One date range applied to every block, as `{ "column", "start", "endExclusive" }`. Same as one extra filter `column >= start AND column < endExclusive`. |
| `eyebrow` | no | Short uppercase label above the title. |
| `sourceLine` | no | Plain text naming the data source, shown beside the title. Never HTML. |
| `allowedRoles` | no | Roles allowed to view the report. **Carried only**: an implementation that does not enforce roles MUST NOT claim to. The reference viewer ignores it. |
| `sqlModelId` | no | Reserved for a host that expands a stored model. Not used by a standalone implementation. |
| `workspaceId` | no | Reserved for a host that reads a Power BI / Fabric semantic model. Not used by a standalone implementation. |
| `datasetId` | no | Same reservation as `workspaceId`; the two are set together. |

## 5. Blocks

A block has an `id` and a `type`. The types are `Row`, `Grid`, `Section`, `Kpi`, `Line`, `Bar`, `Table`, `Matrix`, `Text`.

| Type | Kind | What it shows |
|---|---|---|
| `Section`, `Row`, `Grid` | container | Holds `children` (more blocks). A `Section` stacks them under a title; a `Row` lays them side by side; a `Grid` lays them in `columns` columns. `renderAs` is `"section"` (default) or `"tag"` (a compact uppercase divider label). |
| `Text` | text | The `text` as plain text. With `href` it becomes a link (only `http`, `https`, `mailto` and relative targets are links; anything else is drawn as plain text). `renderAs: "nav"` gives a pill look. |
| `Kpi` | data | One number, or a strip of numbers, or a breakdown. |
| `Line` | data | A line over a `dimension` (needs a dimension). |
| `Bar` | data | Bars over a `dimension` (needs a dimension), or a treemap, pie or donut, or stacked bars. |
| `Table` | data | Rows grouped by `dimension`, optionally ranked. |
| `Matrix` | data | Reserved. A matrix naming `columnDimension` (a true two-way crosstab) is **not built** and is refused. |

Block fields (all optional except `id` and `type`): `title`, `subtitle` (charts), `caption` (a note under a data block), `children`, `columns` (grid), `text`, `href`, `label` (visible name of a single-measure `Kpi`), `renderAs`, `query`, `format`, and the per-block overrides `table`, `schema` and `blockJoin` (used only with a block `table`).

## 6. The leaf query (`query`)

A data block (`Kpi`, `Line`, `Bar`, `Table`, `Matrix`) carries a `query`: column names and an aggregate, never SQL. Column, table and schema names MUST be plain identifiers: a letter or underscore, then letters, digits or underscores, at most 128 characters.

Common fields:

| Field | Meaning |
|---|---|
| `measure` | The column to aggregate. Required unless a `Kpi` uses `measures` or a breakdown. |
| `dimension` | The GROUP BY column. Needed by `Line`, `Bar`, `Table`. |
| `aggregate` | `sum` (default), `count`, `avg`, `max`, `min`. |
| `sort`, `sortDir` | Column to order by (the measure's value is called `Value`); `Ascending` (default) or `Descending`. |
| `limit` | Keep the first N rows; must be a positive number. |
| `valueType` | `money` (scaled `$`, `K`, `M`) or `count` (integer with separators). |
| `valueScale` | `Kpi` only: multiplies dollar figures before formatting (use 1000 when the column already holds thousands). |
| `filters` | Extra filters for this block only, added to the recipe's. |

Presentations (`renderAs`), each falling back to the plain default **with a note** when the data cannot be drawn honestly (for example a treemap needs at most 8 categories and no negative values, and a pie or donut at most 6 categories, no negative value and a total above zero):

| Block | Values |
|---|---|
| `Bar` | `bar` (default), `treemap`, `pie`, `donut`; with `seriesDimension`: `stackedBars` (default), `heatCells` |
| `Kpi` | `value` (default), `sparkline` (needs `dimension`, runs a second query), `gauge` (needs `planMeasure` above zero, one measure and a value of zero or more); with a breakdown: `rows` (default), `proportionalBar` |
| `Table` | `table` (default), `callout` (a short ranked list: sort `Value` descending, `limit` 5 to 10), `rankedCards` |

More query fields, each used by one kind of block:

| Group | Fields |
|---|---|
| Kpi strip | `measures`: several columns, each aggregated the same way, in one card |
| Kpi breakdown | `breakdownDimension`, `breakdownCountColumn` (counted), `breakdownValueMeasure` (summed) |
| Kpi plan row | `planMeasure`, `planAggregate`, `planLabel`, `planDistinctByColumn` (guards against counting a repeated plan value once per category) |
| Kpi total row | `totalLabel` with at least one of `totalCountColumn` / `totalValueMeasure`, and `totalDistinctByColumn` |
| Stacked bar | `seriesDimension`: a second column whose values become stacked segments |
| Overlays on a bar | `overlayMeasure` (+ `overlayAggregate`, `overlayTable`, `overlaySchema`, `overlayJoin`), and a second right-axis 0 to 100 % line `overlay2Measure` (+ the same family) |
| Several tables in one bar | `seriesSources`: at least two `{ table, measure, seriesLabel, schema?, aggregate?, dimensionColumn?, join? }`, each with its own `seriesLabel`; `measure` on the leaf is then the literal `"ignored"` |
| Period movers (table) | `priorPeriodColumn` with `currentPeriodStart`, `currentPeriodEndExclusive`, `priorPeriodStart`, `priorPeriodEndExclusive`: the change per dimension value between two windows |
| Ranked cards | `sparklineDimension`, `segmentSources`, `marginMeasure` (+ `marginDenominator` `total` or `primary`, `marginTable`, `marginSchema`, `marginJoin`) |
| Kpi sparkline | `sparklineTable`, `sparklineSchema`, `sparklineJoin` |
| Several measures on a line or table | `seriesMeasures`: up to six `{ measure, label?, aggregate?, style? }`; `measure` on the leaf is then the literal `"ignored"`. `forecastFrom` (Line only) |

`seriesMeasures` (optional, on a `Line` or a `Table`): several measures over the same `dimension` buckets. A `Line` draws one line per entry with a legend; a `Table` gets one value column per entry. Each entry runs its own query of the ordinary one-measure shape over the same table, join and filters. `label` is the legend text or column heading (default: the column name in words). `style` (Line only) is `actual` (solid, the accent colour), `plan` (thin, gray) or `forecast` (dashed, amber, open points); any other value is refused. A bucket where an entry has no value (its aggregate is NULL) MUST stay missing: a gap in the line with no point, an empty table cell. It is never drawn or shown as zero. `seriesMeasures` cannot be combined with `renderAs` `callout` or `rankedCards`, or with `priorPeriodColumn`.

`forecastFrom` (optional, on a `Line` with `seriesMeasures`): the `dimension` value, as drawn on the axis, of the first forecast bucket. From halfway before that bucket to the right edge the chart is shaded and carries the word "Forecast", and the legend gains "Forecast period". It is presentation only: it changes no query and no value. When absent, no window is drawn. A value that matches no bucket draws no window and is reported in a note. A recipe without these two fields draws exactly as before.

`format` (optional, purely visual): `thresholds`, `thresholdColumnIndex`, `categoryColors`, `thresholdRule`. It never changes a number.

`highlights` (optional, on a `Bar` or `Line` block, not inside `query`): a list of `{ "label": "...", "color": "..." }` that colours named bars or points. `label` is the bar's or point's label as drawn (the `dimension` value), matched ignoring case. `color` is one of `yellow`, `orange`, `red`, `green`, `blue`, `gray`; hex codes and other names are refused. A highlight beats the default red on the largest bar. A highlighted line point is also drawn larger. At most 20 per block, and a label may appear only once. Highlights are drawn on a plain one-series bar or line only: on a treemap or stacked bars they are not drawn and the render says so in a note. A label that matches no bar or point is also reported in a note, never silently dropped. Example: `examples/17-bar-highlight.json`.

## 7. Filters, period and join

A **filter** is a closed range or a category test on one column, never an expression: `{ "column": "Amount", "min": "10000" }`, `{ "column": "StageName", "in": ["Closed Won"] }`. Fields: `column` (required), `min`, `max`, `maxExclusive` (use `max` or `maxExclusive`, not both), `in`, `notIn`, `notLike`, and `subquery` (`{ table, keyColumn, where: [...], schema? }`, a plain-filter list only). At least one test must be present. Values MUST be a plain number or an ISO date (`yyyy-MM-dd`, optionally with a time); anything else is refused.

A **join** is one LEFT JOIN from the recipe's table to a lookup table: `{ "table", "leftColumn", "rightColumn", "schema"? }`; `leftColumn` is on the recipe's own table and `rightColumn` on the joined one. Column names are written unqualified, so a name present on both tables is an ambiguous-column error: name a column that exists on one side only.

## 8. When a recipe is acceptable

A recipe is **accepted** or **refused**. A refusal comes with one or more plain-words messages naming the block. Three layers, in order:

1. **Shape.** The file is JSON; the root is an object; the recipe deserializes (an unknown `type` such as `Pie` is a *wrong shape*); `blocks` has at least one block; `warehouseId` is present.
2. **Structure** (decidable from the file alone, no data needed). The reference messages:
   - `<Type> leaf '<id>' needs a Query.`
   - `'<id>': matrix ColumnDimension (a true two-dimension crosstab) is not yet built.`
   - `'<id>': <Type> leaf needs a Dimension.` (Line, Bar, Table; a `seriesDimension` also satisfies it)
   - `'<id>': <Type> leaf needs query.measure` (a `Kpi` may use `measures` or `breakdownDimension` instead)
   - `'<id>': totalLabel is set but needs at least one of totalCountColumn/totalValueMeasure.`
   - An error inside a container names the inner block.
3. **Drawing.** Found only when the report is drawn against data: an identifier that is not a plain identifier (`... is not a valid identifier.`), a filter value that is not a number or ISO date (`... is not a valid filter value`), a filter with both `max` and `maxExclusive`, a non-positive `limit`, or a column or table that does not exist in the data (`The report could not be drawn: ...`).

Unknown fields are **warnings**, not refusals.

## 9. Naming the data: sources

`warehouseId` is a **logical source name**, not a connection. A recipe MUST NOT carry a server, a password, a path or a token. How a name becomes data is the implementation's business; the reference implementation reads CSV and JSON files:

- A `sources.json` beside the recipe: `{ "sources": { "sample-data": { "type": "csv", "folder": "data" } } }`. Only `"type": "csv"` exists in v0.1. The `folder` is relative to the file and MUST resolve **inside** the folder that holds `sources.json`; anything outside is refused.
- With no `sources.json`, a folder called `data` beside the recipe is used.
- Layout: `<folder>/<schema>/<table>.csv` (a header row) or `<table>.json` (an array of row objects), not both; columns named as in the recipe. Folder and file names use letters, digits and underscores only. (A recipe's `schema` is the folder name; its `table` is the file name.)
- Cells are read as typed values and shown as invariant text.

Live databases are outside v0.1.

## 10. Drawing (informative)

The reference implementation draws one self-contained HTML page. Requirements an implementation SHOULD meet, because pages are shared and re-shown by other tools:

- no script of any kind; no external resource fetched on load;
- every piece of recipe text and every data value is HTML-encoded;
- links only for `http`, `https`, `mailto` and relative targets;
- a presentation that cannot be drawn honestly falls back to the default and reports why.

The data-runner interface of the reference implementation is a function from a SELECT statement (T-SQL as the reference query builder writes it) to rows (a list of name-to-text maps). An implementation MAY evaluate the semantic query directly instead; v0.1 does not standardize the runner.

## 11. Untrusted files

Recipes, data folders and mapping files can come from anywhere, so an implementation MUST:

- cap the recipe file (the reference: 2 MB) and the drawn page (1.5 million characters);
- parse the recipe as data and never run any part of it;
- keep every data path inside the folder of the mapping file, and refuse anything else (including links that lead outside it);
- stop a draw that takes too long (the reference: 30 seconds);
- never put a recipe's text or a data value into a page without encoding it;
- never fetch, follow or run anything the recipe names, except as a plain link the reader chooses to click.

The viewer's own rules and the threat model are in `docs/threat-model.md`.

## 12. Conformance

**Level 1 (verdicts).** For every case in `conformance/cases.json`: an `expect: "ok"` recipe is accepted (and, if `expectWarning` is present, a warning contains that text), and an `expect: "problem"` recipe is refused with a message containing the case's `contains` text. Cases with `render: true` need the example `sources.json` and `data`. The reference implementation's tests run these cases.

**Reference drawings.** `examples/*.json` all draw with the reference implementation and none falls back to a plainer view. Their pages are the model for numbers and structure; matching them is encouraged, not required in v0.1.

## 13. Changing the spec

v0.x: anything may change. From v1.0: new optional fields only; an implementation MUST ignore a field it does not know and SHOULD warn. A field's meaning never changes.

## 14. Not in v0.1

Live database sources; a publish interface to other products; role enforcement; theming; a second spec for the drawn page. Say so in an issue if you need one.
