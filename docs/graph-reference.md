# Graph reference

What each graph is, how it is drawn, its limits, what it will not do, and a recipe you can copy. The limits come from the drawing code of the reference implementation. Other implementations may draw differently: `spec/canvario-report-spec.md` says the look of a page is not part of the standard.

The examples, the quoted messages and the main limit cases were run with `canvasctl`. Finer drawing details (sizes, colors, label cutting, layout) were read from the drawing code, and the pages were not checked by eye. Limits marked **(code only)** were not run at all.

## 1. Summary

| You draw | Block and key setting | Hard limits | Falls back to |
|---|---|---|---|
| [KPI number](#31-single-number) | `Kpi` | one value | "No data for this period." |
| [KPI strip](#32-strip) | `Kpi` + `measures` | no limit in the code | none |
| [KPI with plan and total](#33-plan-and-total-rows) | `planMeasure`, `totalLabel` | "% to plan" needs a single number | none |
| [KPI sparkline](#34-sparkline) | `renderAs: sparkline` + `dimension` | 2 or more trend points | number only, with a note |
| [KPI gauge](#35-gauge) | `renderAs: gauge` + `planMeasure` | value 0 or more, plan above 0, one measure | number only, with a note |
| [KPI breakdown](#36-breakdown-card) | `breakdownDimension` | no row limit | none |
| [Proportional bar](#36-breakdown-card) | breakdown + `renderAs: proportionalBar` | 8 categories, no negative, total above 0 | rows only, with a note |
| [Bar](#4-bar) | `Bar` | no category limit | "No data for this period." |
| [Treemap](#5-treemap) | `renderAs: treemap` | 8 categories, no negative | bar, with a note |
| [Pie and donut](#6-pie-and-donut) | `renderAs: pie` or `donut` | 6 categories, no negative, total above 0 | bar, with a note |
| [Stacked bars](#7-stacked-bars) | `seriesDimension` | negatives are not drawn; `limit` is ignored | none |
| [Heat cells](#8-heat-cells) | `renderAs: heatCells` | 300 cells, no negative | stacked bars, with a note |
| [Overlay lines](#9-bar-with-overlay-lines) | `overlayMeasure`, `overlay2Measure` | 2 lines; the second is 0 to 100 only | none |
| [Multi-source bar](#10-multi-source-bar) | `seriesSources` | 2 or more sources; `sort` and `limit` ignored | refused |
| [Line](#11-line) | `Line` | 2 or more points | "No data for this period." |
| [Multi-measure line](#12-multi-measure-line-with-forecast) | `seriesMeasures` | 6 lines, 2 or more buckets | "No data for this period." |
| [Table](#13-table) | `Table` | 2 columns (or up to 7 with `seriesMeasures`); 25 rows shown, the rest folded | none |
| [Callout](#14-callout) | `Table` + `renderAs: callout` | 15 rows, every value a number | table, with a note |
| [Ranked cards](#15-ranked-cards) | `Table` + `renderAs: rankedCards` | no row limit, no fold | "No data for this period." |
| [Period movers](#16-period-movers) | `Table` + `priorPeriodColumn` | two date ranges; not on MySQL | "No data for this period." |
| [Containers and text](#17-containers-and-text) | `Section`, `Row`, `Grid`, `Text` | no limit in the code | none |
| [Matrix](#18-matrix-not-built) | `Matrix` | the two-way crosstab is **not built** | refused |

Limits that apply to every report:

| Limit | Value |
|---|---|
| Recipe file | 2 MB **(code only)** |
| Drawn page | 1,500,000 characters. Message: `The drawn page is too large to show; reduce the number of rows or blocks.` (seen with a 20,000-bar chart and a 30,000-row table) |
| Drawing time | 30 seconds **(code only)** |
| One data file | 100 MB **(code only)** |
| Highlights | 20 per block |

## 2. Rules that apply to every graph

**Running the examples.** Save an example as a `.json` file in the `examples` folder (beside `sources.json`), then run `canvasctl validate --render <file>`. Data can be CSV files or JSON files holding an array of row objects, both under a source of type `csv`.

**Three kinds of message.** `PROBLEM` means the report is refused or cannot be drawn. `WARNING` means a field was not recognized and was ignored. `NOTE (drawn plainer than asked)` means the page was drawn, but not as asked. A clean run does **not** prove that every setting was used: many settings that do not apply to a block are ignored without any message. They are listed in each section.

**Query basics.**

- `aggregate` is `sum` (default), `count`, `avg`, `max` or `min`. Anything else is refused.
- Column, table and schema names are letters, digits and underscores, starting with a letter or underscore, at most 128 characters.
- Rows are ordered by the `dimension`, ascending, unless you say otherwise. `"sort": "Value"` orders by the total.
- `limit` keeps the first N rows **after sorting**. Without `"sort": "Value"` and `"sortDir": "Descending"`, a limit of 5 is the first five names, not the five biggest. `0` or less is refused.
- `sort` on a third column also groups by that column, which can split one category into several rows **(code only)**.
- A filter is a number or ISO date range (`min`, `max`, `maxExclusive`), a list (`in`, `notIn`), a pattern exclusion (`notLike`) or a `subquery`. List values are 1 to 100 printable characters. `period` is one date range for the whole report.
- There is one `join` (a LEFT JOIN). A column name that exists in both tables fails with `Binder Error: Ambiguous reference to column name`. If the lookup table repeats a key, totals are multiplied, and the command-line check does not look for this **(code only)**.

**Labels.** An empty or missing category shows as `(blank)`. A label that looks like a decimal number is rounded to one decimal, so the categories `2.25` and `2.3` both read `2.3`. Text with leading zeros such as `00123` is kept. Chart axis labels are cut after 14 characters with an ellipsis; the full text is in the hover tooltip.

**Missing values.** Outside `seriesMeasures`, a missing total is drawn as **zero** in charts, and as an empty cell in a plain table.

**Number formats.**

| Where | How a number reads |
|---|---|
| KPI and table with `valueType: money` | `$12`, `$5.5K`, `$1.35M`, `-$5.5K`. Dollars only. There is no billions step (`$20000.00M`) |
| KPI with `valueType: count` | `13,007,300` |
| KPI with no `valueType` | `13007300` (no separators) |
| Table with no `valueType` | `1,118,750` |
| Bar, line, pie | `K`, `M`, `B`. `valueType` is **ignored**: no `$` |
| Treemap, stacked bars, heat cells, sparkline tooltip | `K` only (1,500,000 reads `1500K`) |

**What no graph does.** No script, zoom, drill-down or click filtering. No axis titles. No chosen number of decimals or currency. No calculated columns or ratios between columns. No date grouping (a date column gives one point per date; to group by month you need a month column). No "top N plus Other". No chosen colors except `highlights`, `format.categoryColors` and table thresholds.

## 3. KPI cards

### 3.1 Single number

**Use it** for one headline figure. **Drawn as** a card: the title (if any), the label, a large value, then the caption.

**Required:** `query.measure`. **Optional:** `label` (visible name; default is the column name in words), `title` (extra heading above), `caption`, `query.aggregate`, `query.valueType` (`money` or `count`), `query.valueScale` (multiplier, for data stored in thousands), `query.filters`, `format.thresholdRule`.

**Limits and edge cases**

- A `sum`, `avg`, `min` or `max` over no rows shows `No data for this period.` with no note. A `count` over no rows shows `0`.
- Negative values are shown with a minus sign.
- `format.thresholdRule` needs a host that supplies the rules. The command line gives the note `asked for threshold but drew none: no threshold rules were supplied to this render`.

**Will not do:** the block `subtitle` is ignored on every KPI. `dimension`, `sort` and `limit` do nothing unless the card is a sparkline or breakdown. A `valueType` other than `money` or `count` is ignored on the main number. `highlights` are refused.

```json
{
  "id": "ref-kpi", "title": "One number", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
  "blocks": [
    { "id": "total", "type": "Kpi", "label": "Pipeline", "caption": "All opportunities",
      "query": { "measure": "Amount", "aggregate": "sum", "valueType": "money" } }
  ]
}
```

### 3.2 Strip

**Use it** for a few related totals in one card. **Drawn as** stacked label and value pairs.

**Required:** `query.measures` (a list of columns). **Optional:** `aggregate`, `valueType`, `title`, `caption`, `renderAs: sparkline` with `dimension` (one small trend per line).

**Limits:** no limit in the code on the number of lines; the card just grows taller. One aggregate and one `valueType` apply to every line.

**Will not do:** `label` is ignored. There is no "% to plan" line (a `planMeasure` only adds a Plan row). No gauge. A strip sparkline that cannot be drawn is left out with no note.

```json
{
  "id": "ref-strip", "title": "Several totals", "warehouseId": "sample-data", "schema": "salesforce", "table": "OpportunityLineItem",
  "blocks": [
    { "id": "strip", "type": "Kpi", "title": "Line items",
      "query": { "measures": ["Quantity", "TotalPrice"], "aggregate": "sum", "valueType": "count" } }
  ]
}
```

### 3.3 Plan and total rows

**Use it** to compare the number with a target, and to add a second figure under it.

**Fields:** `planMeasure`, `planAggregate` (default `sum`), `planLabel`, `planDistinctByColumn` (count a repeated plan value once per value of that column); `totalLabel`, `totalCountColumn`, `totalValueMeasure`, `totalDistinctByColumn`.

**Drawn as** "▲ 100% to plan" (green at 100 or more, red below) under the number, then a bordered Plan row and a bordered Total row.

**Limits**

- A plan of zero shows a dash instead of a percentage.
- Percentages above 999 read `>999% to plan`; below -999 they read `<-999`.
- `totalLabel` with neither total column is refused: `totalLabel is set but needs at least one of totalCountColumn/totalValueMeasure.`
- **Plan and total rows show `$` unless `valueType` is `count` or `percent`,** even when the main number is not money. Set `valueType` for non-money data.
- Counts in a Total row have no thousands separators.

**Will not do:** it does not know whether "above plan" is good (for a cost, green is still "above"). The filters on the card apply to the plan too.

```json
{
  "id": "ref-plan", "title": "Number against a comparison", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
  "blocks": [
    { "id": "k", "type": "Kpi", "label": "Largest deal",
      "query": { "measure": "Amount", "aggregate": "max", "valueType": "money",
        "planMeasure": "Amount", "planAggregate": "avg", "planLabel": "Average deal",
        "totalLabel": "All deals", "totalCountColumn": "Id", "totalValueMeasure": "Amount" } }
  ]
}
```

### 3.4 Sparkline

**Use it** to show the direction behind a number. **Drawn as** a small unlabeled line (72 by 26 units) under the value, with the first and last point in the hover text.

**Required:** `renderAs: "sparkline"` and `dimension` (the time column). **Optional:** `sparklineTable`, `sparklineSchema`, `sparklineJoin` to read the trend from another table.

**Limits**

- Without `dimension`: note `asked for sparkline but drew value: no trend column (query.dimension) was given, so no trend was queried`.
- With one point: note `asked for sparkline but drew value: the trend has fewer than 2 points`.
- The line is scaled from its own minimum to maximum, **not from zero**, so small changes look large.
- `limit` and `sort` apply to the trend. A limit of 3 keeps the first three dates.

**Will not do:** no axis, gridlines or printed values. The headline is the total of all rows, not the last trend point.

```json
{
  "id": "ref-spark", "title": "Number with a trend", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
  "blocks": [
    { "id": "k", "type": "Kpi", "label": "Pipeline",
      "query": { "measure": "Amount", "dimension": "CloseDate", "renderAs": "sparkline", "valueType": "money" } }
  ]
}
```

### 3.5 Gauge

**Use it** for one number against one comparison figure. **Drawn as** a half-circle dial with three equal red, amber and green bands and a needle, then "Actual" and the plan label with their values. The dial ends at 1.15 times the larger of the two.

**Required:** `renderAs: "gauge"`, one `measure`, `planMeasure`. **Optional:** `planLabel`, `valueType`, `title`, `caption`.

**Limits:** needs an actual value of 0 or more and a plan above 0. Otherwise the plain card is drawn with the note `asked for gauge but drew value: needs a positive value and a positive plan value` (an actual of exactly 0 is accepted). A strip always gets this note.

**Will not do:** the bands are thirds of the dial. They are **not** tied to the plan and do not mean good or bad. There is no plan mark and no percentage. `label`, the Total row and threshold status are not shown. Without `valueType`, both figures show `$`.

```json
{
  "id": "ref-gauge", "title": "Gauge", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
  "blocks": [
    { "id": "g", "type": "Kpi", "title": "Largest deal against average deal",
      "query": { "measure": "Amount", "aggregate": "max", "valueType": "money", "renderAs": "gauge",
        "planMeasure": "Amount", "planAggregate": "avg", "planLabel": "Average" } }
  ]
}
```

### 3.6 Breakdown card

**Use it** for one row per category inside a card. **Drawn as** the sum of the rows in large type, then for each category a colored dot, name, count and value.

**Required:** `breakdownDimension`, `breakdownCountColumn`, `breakdownValueMeasure`. A missing one gives, for example, `kpi breakdown leaf needs a BreakdownCountColumn.`

**Optional:** `valueType` (`money`, `count`, `percent`), `valueScale`, the plan and total fields, `renderAs: "proportionalBar"`, `dimension` (adds a small trend to each row), `format.categoryColors` (label to `good`, `warn`, `danger`, `neutral` or a CSS color; an unreadable value turns gray), `title`, `caption`.

**Limits**

- No limit on rows and no fold. A long list makes a tall card.
- Rows are in alphabetical order, except that Green, Yellow, Red, Unknown and Black come first in that order.
- The proportional bar needs at most 8 categories, no negative value and a total above zero. Notes: `asked for proportionalBar but drew rows: more than 8 categories`, `...: a value is negative`, or `...: the data cannot be shown as a proportional bar`.
- **Values show `$` unless `valueType` is `count` or `percent`.**
- No rows: `No data for this period.`, no note.

**Will not do:** the value column is always summed and the count column always counted (`aggregate` does not change them). The headline is always the sum of the rows, so it is meaningless for percentages. `label` and `subtitle` are ignored. `sort` and `limit` do not change the rows.

```json
{
  "id": "ref-breakdown", "title": "Card by category", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
  "blocks": [
    { "id": "stages", "type": "Kpi", "title": "Pipeline by stage",
      "query": { "breakdownDimension": "StageName", "breakdownCountColumn": "Id", "breakdownValueMeasure": "Amount",
        "valueType": "money", "dimension": "CloseDate", "renderAs": "proportionalBar" },
      "format": { "categoryColors": { "Closed Won": "good", "Closed Lost": "danger" } } }
  ]
}
```

## 4. Bar

**Use it** to compare categories. **Drawn as** vertical bars with a y axis and gridlines. The largest bar (or bars, on a tie) is red; the rest are the accent color.

**Required:** `query.measure`, `query.dimension`. **Optional:** `aggregate`, `sort`, `sortDir`, `limit`, `title`, `subtitle`, `caption`, `highlights`.

**Limits**

- No limit on categories. Each bar takes at least 36 units of drawing width and the chart is scaled to fit its card, so many bars make everything small. 30 bars give a drawing 1,128 units wide.
- Up to 8 bars: every value is printed. More than 8: only the largest, plus a "Hover any point or bar" hint.
- More than 16 bars: axis labels are tilted.
- Negative values are drawn below the zero line. A missing value is drawn as zero (a 1-unit sliver).
- No rows: `No data for this period.` and the note `asked for values but drew none: the chart has no values: check the filter and the period`.
- All zero: note `asked for values but drew all zero: every value is zero: check the column and the filter`.

**Highlights:** `{ "label": "...", "color": "..." }` with `yellow`, `orange`, `red`, `green`, `blue` or `gray`. Refused: another color (`highlight colour 'pink' is not one of ...`), more than 20, the same label twice. A label that matches nothing gives a note.

**Will not do:** no horizontal bars, no side-by-side (clustered) bars. An unknown `renderAs` value (a typo such as `piee`), or `heatCells` without `seriesDimension` or an overlay, draws a plain bar with **no note**.

```json
{
  "id": "ref-bar", "title": "Bar", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
  "blocks": [
    { "id": "b", "type": "Bar", "title": "Amount by stage", "subtitle": "Sum of Amount",
      "query": { "measure": "Amount", "dimension": "StageName", "sort": "Value", "sortDir": "Descending" },
      "highlights": [ { "label": "Negotiation", "color": "yellow" } ] }
  ]
}
```

## 5. Treemap

**Use it** for parts of a whole. **Drawn as** rectangles: the largest fills the left side at full height, the others are stacked on the right with heights in proportion.

**Required:** a `Bar` with `renderAs: "treemap"`.

**Limits**

- At most 8 categories and no negative value. Notes: `asked for treemap but drew bar: more than 8 categories` and `...: a value is negative (area cannot show a negative)`.
- If `limit` is set and the number of rows reaches it, a bar is drawn: `...: the limit of 6 may have cut rows, so the shares would not be shares of the whole; remove the limit to draw a treemap`. This happens even when there are exactly that many categories.
- All zero: `No data for this period.` with the "every value is zero" note.
- No rows: the "no values" note plus `...: the data cannot be shown as a treemap`.
- Text in a tile depends on its height: percent, name and value; or one line; or color only. The hover text always has all three. A very small share keeps a minimum sliver, so its height is not exactly in proportion.

**Will not do:** no nesting, no highlights (note: `a treemap does not draw highlights; use a bar chart`). `sort` is ignored: tiles are always largest first. With `overlayMeasure` or `seriesDimension` the treemap request is ignored with **no note**.

```json
{
  "id": "ref-treemap", "title": "Treemap", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
  "blocks": [
    { "id": "t", "type": "Bar", "title": "Share of amount by stage",
      "query": { "measure": "Amount", "dimension": "StageName", "renderAs": "treemap" } }
  ]
}
```

## 6. Pie and donut

**Use them** for a few shares of a whole. **Drawn as** slices, largest first, clockwise from the top, with a legend of name, percent and value. A donut shows the total in the middle.

**Required:** a `Bar` with `renderAs: "pie"` or `"donut"`.

**Limits**

- At most 6 categories, no negative value, total above zero. Notes: `asked for pie but drew bar: more than 6 categories (slices that small cannot be read)`, `...: a value is negative (a share cannot be negative)`, `...: the values add up to zero`, `...: there are no values`.
- The same `limit` rule as the treemap applies.
- A category worth zero has no slice but stays in the legend. A single category is a full circle.

**Will not do:** no highlights (note given). `sort` is ignored. No printed labels on slices. No "Other" slice. With an overlay or `seriesDimension` the request is ignored with no note.

```json
{
  "id": "ref-pie", "title": "Pie and donut", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
  "blocks": [
    { "id": "d", "type": "Bar", "title": "Donut", "query": { "measure": "Amount", "dimension": "StageName", "renderAs": "donut" } },
    { "id": "p", "type": "Bar", "title": "Pie", "query": { "measure": "Amount", "dimension": "StageName", "renderAs": "pie" } }
  ]
}
```

## 7. Stacked bars

**Use them** to split each category into parts. **Drawn as** stacked segments with a legend beside the title. There is **no y axis and no gridlines**.

**Required:** `measure`, `dimension`, `seriesDimension`. **Optional:** `aggregate`, `sort`, `sortDir`, overlays, `title`, `subtitle`, `caption`.

**Limits**

- No limit on categories or segments. Five colors are used for ordinary names, so the sixth series repeats the first color. Series named green or good, yellow, amber or warn, red or bad or danger get those colors (red is hatched).
- Up to 12 categories: values are printed inside segments tall enough to hold them, and a total above each stack with two or more segments. Above 12: no printed values, only hover text. Above 16: labels are tilted.
- **Negative values are not drawn.** Note: `asked for stackedBars but drew stackedBars: negative values are not drawn`.
- The tallest stack is never scaled below 1, so data such as fractions between 0 and 1 draws as short bars.
- A category and series with no rows counts as zero.
- No rows: `No data for this period.` with the "no values" note.

**Will not do**

- **`limit` is ignored, with no message.**
- `sort: "Value"` orders by single segments, not by the stack total.
- No 100 percent stacking, no highlights (note given).

```json
{
  "id": "ref-stacked", "title": "Stacked bars", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
  "blocks": [
    { "id": "s", "type": "Bar", "title": "Amount by stage, split by owner",
      "query": { "measure": "Amount", "dimension": "StageName", "seriesDimension": "OwnerId" } }
  ]
}
```

## 8. Heat cells

**Use them** when stacked bars have too many parts to compare. **Drawn as** a table: one row per series, one column per category, darker blue for larger values across the whole grid, plus a Total row and column.

**Required:** `seriesDimension` and `renderAs: "heatCells"`.

**Limits:** at most 300 cells (categories times series) and no negative value. Notes: `asked for heatCells but drew stackedBars: more than 300 cells` and `...: a value is negative (the heat scale has no negative side)`.

**Will not do:** overlay lines are left out with no note. `highlights` are not drawn (note given). `limit` is ignored. No other color scale. The Total row adds the cells, so it is meaningless for `avg`, `min` or `max`.

An overlay without `seriesDimension` plus `heatCells` draws a one-row grid and drops the overlay, also with no note.

```json
{
  "id": "ref-heat", "title": "Heat cells", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
  "blocks": [
    { "id": "h", "type": "Bar", "title": "Amount by stage and owner",
      "query": { "measure": "Amount", "dimension": "StageName", "seriesDimension": "OwnerId", "renderAs": "heatCells" } }
  ]
}
```

## 9. Bar with overlay lines

**Use it** to put a second figure, such as a target or a count, over the same categories. **Drawn as** bars with a dashed line (first overlay) on the **same scale as the bars**, and a solid line (second overlay) on a right-hand 0% to 100% axis.

**Fields:** `overlayMeasure`, `overlayAggregate` (default `sum`), `overlayTable`, `overlaySchema`, `overlayJoin`; the same set with `overlay2` (its aggregate defaults to `avg`). Works with plain and stacked bars.

**Limits and traps**

- At most two lines.
- Once an overlay is added, a plain bar is drawn the stacked way: no y axis or gridlines, no red largest bar, values printed only up to 12 categories, negative bars dropped (with a note).
- The first overlay shares the bar scale. A count over money totals lies flat on the bottom. Negative overlay values fall below the axis.
- The second overlay must already be a percentage from 0 to 100. Other values are drawn **far outside the chart with no note**.
- A category with no overlay row is drawn as **zero**.
- `limit` applies to the bars only. The overlay values are read for every category, so a bar that is shown gets its own value.
- The legend uses the raw column name.

**Will not do:** `highlights` are not drawn on a bar with an overlay (note: `asked for highlights but drew not drawn: highlights are drawn only on a plain one-series bar or line chart`). Treemap, pie and donut requests are ignored.

```json
{
  "id": "ref-overlay", "title": "Bars and a line", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
  "blocks": [
    { "id": "o", "type": "Bar", "title": "Total amount (bars) and largest deal (line)",
      "query": { "measure": "Amount", "dimension": "StageName", "overlayMeasure": "Amount", "overlayAggregate": "max" } }
  ]
}
```

## 10. Multi-source bar

**Use it** when each stacked part comes from a different table. **Drawn as** stacked bars (or heat cells), with series in the order you list them.

**Required:** `"measure": "ignored"`, `dimension`, `seriesSources` with two or more `{ table, measure, seriesLabel }`. **Optional per source:** `schema`, `aggregate`, `dimensionColumn` (the source's own name for the grouping column), `join`.

**Refusals:** `seriesSources leaf needs at least 2 sources ...`, `seriesSources leaf's own measure is unused — set it to "ignored" ...`, `seriesSources is mutually exclusive with seriesDimension ...`, two sources with one `seriesLabel` (`seriesSources uses seriesLabel 'A' twice; give each source its own label.`), and, without `dimension`, `Bar leaf needs a Dimension.` (even if every source has `dimensionColumn`). On a `Line`, `seriesSources` is not supported and the message is a database error about a column named `ignored`.

**Limits:** no limit in the code on the number of sources; colors repeat after five. A source with no rows for a category counts as zero. The stacked bar rules for negatives and labels apply.

**Will not do**

- `sort`, `sortDir` and `limit` are ignored: categories are in ascending order.
- The recipe `join` is not applied to the sources; give each source its own.
- Recipe filters apply to **every** source, so each source needs those columns.
- A block `table` does not change where the sources read; it is where an overlay line with no `overlayTable` reads from.

```json
{
  "id": "ref-sources", "title": "Parts from two tables", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
  "blocks": [
    { "id": "m", "type": "Bar", "title": "Record counts by stage",
      "query": { "measure": "ignored", "dimension": "StageName",
        "seriesSources": [
          { "table": "Opportunity", "measure": "Id", "aggregate": "count", "seriesLabel": "Opportunities" },
          { "table": "OpportunityLineItem", "measure": "TotalPrice", "aggregate": "count", "seriesLabel": "Line items",
            "join": { "table": "Opportunity", "leftColumn": "OpportunityId", "rightColumn": "Id" } }
        ] } }
  ]
}
```

## 11. Line

**Use it** for one measure over an ordered dimension, usually time. **Drawn as** one line with points, a y axis that always includes zero, and gridlines.

**Required:** `measure`, `dimension`. **Optional:** `aggregate`, `sort`, `limit`, `title`, `subtitle`, `caption`, `highlights` (a marked point is larger).

**Limits**

- Needs 2 points. With exactly one point the page says `No data for this period.`, although there is data, and the note says why: `asked for line but drew no line: there is only one point, and a line needs at least two; use a Bar or a Kpi`.
- No rows: the same text, with the "no values" note.
- Up to 8 points: values are printed. More than 8: hover only.
- More than 16 points: fixed-width drawing with about six axis labels.
- No upper limit; a long series becomes a dense line.
- Negative values are drawn below zero. **A missing value is drawn as zero,** not as a gap (use `seriesMeasures` to get gaps).
- Points are evenly spaced. Missing dates are not filled in and do not leave space.

**Will not do:** `seriesDimension`, overlays and `renderAs` are ignored with no message. `seriesDimension` without `dimension` passes the structure check and then fails with `line/bar leaf needs a Dimension.` `forecastFrom` without `seriesMeasures` gives a note.

```json
{
  "id": "ref-line", "title": "Line", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
  "blocks": [
    { "id": "l", "type": "Line", "title": "Amount by close date", "query": { "measure": "Amount", "dimension": "CloseDate" } }
  ]
}
```

## 12. Multi-measure line with forecast

**Use it** for actual, plan and forecast on one axis. **Drawn as** up to six lines: `actual` is solid, `plan` thin gray, `forecast` dashed amber with open points. A shaded area labeled "Forecast" starts at `forecastFrom`.

**Required:** `"measure": "ignored"`, `dimension`, `seriesMeasures` as `{ measure, label?, aggregate?, style? }`. **Optional:** `forecastFrom` (a dimension value exactly as shown on the axis; case does not matter), `title`, `subtitle`.

**Limits and refusals**

- `seriesMeasures takes at most 6 measures.`
- `seriesMeasures style 'dotted' is not one of: actual, plan, forecast.`
- `seriesMeasures is for a Line or a Table leaf.`
- `forecastFrom` that matches nothing: `asked for forecastFrom but drew no forecast window: no bucket on the axis is '2030-01'`.
- A missing value is a gap, never zero.
- Needs 2 or more buckets and at least one value. One bucket shows `No data for this period.` with no note.
- Printed values: the last actual point, and forecast points while there are 8 or fewer.
- More than 12 buckets: wide drawing with about six axis labels.
- Axis order follows the first measure. If a later measure adds buckets and no `sort` is set, all buckets are put back in order.

**Will not do:** `highlights` are not drawn (note given). No forecast is calculated: the forecast values must already be in your data. No second axis. `limit` is applied to each measure on its own.

The sample data has no plan or forecast columns, so this example uses three totals of the same column only to show the three styles.

```json
{
  "id": "ref-multiline", "title": "Three lines", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
  "blocks": [
    { "id": "m", "type": "Line", "title": "Line styles", "subtitle": "Total, average and largest deal by close date",
      "query": { "measure": "ignored", "dimension": "CloseDate", "forecastFrom": "2026-07-31",
        "seriesMeasures": [
          { "measure": "Amount", "label": "Total", "style": "actual" },
          { "measure": "Amount", "label": "Average", "aggregate": "avg", "style": "plan" },
          { "measure": "Amount", "label": "Largest", "aggregate": "max", "style": "forecast" }
        ] } }
  ]
}
```

## 13. Table

**Use it** for exact figures. **Drawn as** a dimension column and a column headed `Value`.

**Required:** `measure`, `dimension`. **Optional:** `aggregate`, `sort`, `sortDir`, `limit`, `valueType`, `title`, `caption`, `format.thresholds` (`{ "at": number, "cssClass": "rpt-thresh-good" | "rpt-thresh-warn" | "rpt-thresh-bad" }`: the highest `at` a row reaches wins and colors its left edge), `format.thresholdColumnIndex` (default 1).

**Several value columns:** use `seriesMeasures` (up to 6) with `"measure": "ignored"`. Headings are the labels or the column names in words, and a missing value is an empty cell.

**Limits**

- No row limit. The first 25 rows show; the rest are folded under `Show 5 more rows (of 30 total)`. Very large tables hit the page size limit.
- No rows: `No data for this period.`, **with no note**.
- The first column does not wrap; a long label makes the table scroll sideways.

**Will not do:** the headings of a one-measure table cannot be renamed (raw column name and `Value`). `subtitle`, `valueScale` and `highlights` do not apply (`highlights` are refused). No totals row, no sorting by the reader, no second dimension.

```json
{
  "id": "ref-table", "title": "Table", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
  "blocks": [
    { "id": "t", "type": "Table", "title": "Accounts by amount",
      "query": { "measure": "Amount", "dimension": "AccountId", "sort": "Value", "sortDir": "Descending", "valueType": "money" },
      "format": { "thresholds": [ { "at": 0, "cssClass": "rpt-thresh-warn" }, { "at": 1000000, "cssClass": "rpt-thresh-good" } ] } }
  ]
}
```

## 14. Callout

**Use it** for a short ranked list. **Drawn as** numbered rows with name and value.

**Required:** a `Table` with `renderAs: "callout"`. Set `"sort": "Value"`, `"sortDir": "Descending"` and a `limit`: the callout numbers the rows in the order they arrive and does not re-sort.

**Limits**

- At most 15 rows. Over that: `asked for callout but drew table: more than 15 rows`.
- Every value must be a number. A missing value gives `asked for callout but drew table: the value column is not numeric`.
- With **no rows** you get the same "not numeric" note, which is misleading; the page says `No data for this period.`
- Every positive value gets a green ▲ and every negative a red ▼, **including plain totals that are not changes**. Zero gets no arrow.

**Will not do:** thresholds are not applied. It cannot be combined with `seriesMeasures` (refused).

```json
{
  "id": "ref-callout", "title": "Callout", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
  "blocks": [
    { "id": "c", "type": "Table", "title": "Five biggest accounts",
      "query": { "measure": "Amount", "dimension": "AccountId", "sort": "Value", "sortDir": "Descending", "limit": 5,
        "renderAs": "callout", "valueType": "money" } }
  ]
}
```

## 15. Ranked cards

**Use them** for a ranking with a bar and a trend per row. **Drawn as** rows of name, optional sparkline, proportional bar, optional margin percent, and value.

**Required:** a `Table` with `renderAs: "rankedCards"`. **Optional:** `sparklineDimension`, `segmentSources`, `marginMeasure`, `marginDenominator` (`total` or `primary`), `marginTable`, `marginSchema`, `marginJoin`, `valueType`.

**The most important rule:** the rows are fetched first (using `sort` and `limit`) and only then ranked by value. **A `limit` without `"sort": "Value", "sortDir": "Descending"` gives the first N names, ranked among themselves, not the top N.**

**Limits**

- No row limit and no fold.
- The longest bar is the largest value without its sign. A negative row gets a bar too; only the printed value shows the minus.
- A sparkline needs 2 points; otherwise that row has none, with no note. Dates with no rows count as zero.
- Long names are cut with an ellipsis, with no hover text to recover them.
- No rows: `No data for this period.`, no note.

**Segments:** each entry of `segmentSources` adds a colored part to every bar. The first part is the block's own measure. There is **no legend**; the part name is only in the hover text. The value shown is the total of the parts, but rows stay ranked by the first part. `limit` and `sort` choose the cards only: segment values are read for every row.

**Margin:** the percent is the margin column divided by the row total (or the first part). The margin column is aggregated with the block's `aggregate`, not always summed. `limit` does not cut the margin lookup.

**Will not do:** `subtitle` and thresholds are ignored. `highlights` are refused.

```json
{
  "id": "ref-cards", "title": "Ranked cards", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
  "blocks": [
    { "id": "c", "type": "Table", "title": "Top eight accounts",
      "query": { "measure": "Amount", "dimension": "AccountId", "sort": "Value", "sortDir": "Descending", "limit": 8,
        "renderAs": "rankedCards", "sparklineDimension": "CloseDate", "valueType": "money" } }
  ]
}
```

## 16. Period movers

**Use it** to list what changed most between two date ranges. **Drawn as** a table (or callout) whose value is current minus prior for each category.

**Required:** a `Table` with `priorPeriodColumn`, `currentPeriodStart`, `currentPeriodEndExclusive`, `priorPeriodStart`, `priorPeriodEndExclusive`. A missing one gives `ranked-delta leaf needs PriorPeriodColumn plus all four of ...`.

The queries are written for SQL Server by default, and the built-in CSV and JSON data runner draws them too. With another database, use `canvasctl plan --dialect <name>`, run the queries yourself, then `canvasctl draw`. The example below was run with `validate --render` on the sample data. It was not run on SQL Server or PostgreSQL. MySQL is refused because it has no full outer join **(code only)**.

**Limits**

- Rows are ordered by the **size** of the change, either direction. The default is ascending, which lists the **smallest** changes first. Set `"sortDir": "Descending"` for the biggest movers. `sort` is ignored.
- A category present in only one range counts the other as zero.
- No rows: `No data for this period.`

**Will not do:** no percent change, no showing both periods' values, no automatic date arithmetic. `renderAs: "rankedCards"` is ignored (a table is drawn, no note). On a `Bar` the period fields are ignored and ordinary totals are drawn, with no note. Do not also set a `period` on the same column.

```json
{
  "id": "ref-movers", "title": "Biggest movers", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
  "blocks": [
    { "id": "m", "type": "Table", "title": "Second half against first half of 2026",
      "query": { "measure": "Amount", "dimension": "AccountId", "valueType": "money", "renderAs": "callout",
        "priorPeriodColumn": "CloseDate",
        "currentPeriodStart": "2026-07-01", "currentPeriodEndExclusive": "2027-01-01",
        "priorPeriodStart": "2026-01-01", "priorPeriodEndExclusive": "2026-07-01",
        "sortDir": "Descending", "limit": 5 } }
  ]
}
```

## 17. Containers and text

| Block | What it does |
|---|---|
| `Section` | Stacks its `children` under an optional `title` |
| `Row` | Places children side by side; they wrap when each would be narrower than about 220 pixels |
| `Grid` | Children in `columns` equal columns; without `columns`, as many as fit. On narrow phones the fixed count is dropped |
| `Text` | One paragraph of plain `text`; with `href` a link |

**Options:** `renderAs: "tag"` on a container turns its title into a small uppercase divider. `renderAs: "nav"` on a linked `Text` asks for a pill look.

**Limits:** no limit in the code on children or nesting. `columns: 0` is accepted and produces invalid page styling. Block ids are not checked for duplicates.

**Will not do:** no Markdown or HTML (tags show as text, line breaks collapse). A `Text` block's `title` is ignored, and an empty `text` draws nothing. `subtitle` and `caption` on containers are ignored. A link that is not `http`, `https`, `mailto` or relative is shown as plain text with no note. No fixed widths, tabs or page breaks.

The code of the pill and the ranked-card divider uses two style values the page never defines, so the pill border and the divider lines may not appear **(code only)**.

```json
{
  "id": "ref-layout", "title": "Layout", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
  "blocks": [
    { "id": "top", "type": "Section", "title": "Headline", "children": [
      { "id": "row", "type": "Row", "children": [
        { "id": "k1", "type": "Kpi", "label": "Pipeline", "query": { "measure": "Amount", "valueType": "money" } },
        { "id": "k2", "type": "Kpi", "label": "Opportunities", "query": { "measure": "Id", "aggregate": "count", "valueType": "count" } }
      ] }
    ] },
    { "id": "detail", "type": "Section", "title": "Detail", "renderAs": "tag", "children": [
      { "id": "grid", "type": "Grid", "columns": 2, "children": [
        { "id": "bar", "type": "Bar", "title": "By stage", "query": { "measure": "Amount", "dimension": "StageName" } },
        { "id": "line", "type": "Line", "title": "By close date", "query": { "measure": "Amount", "dimension": "CloseDate" } }
      ] },
      { "id": "note", "type": "Text", "text": "Invented sample data." },
      { "id": "link", "type": "Text", "text": "About this data", "href": "https://example.com", "renderAs": "nav" }
    ] }
  ]
}
```

## 18. Matrix (not built)

A two-way crosstab (`columnDimension`) is **not built**. On a `Matrix` or a `Table` it is refused: `matrix ColumnDimension (a true two-dimension crosstab) is not yet built.`

A `Matrix` block **without** `columnDimension` is accepted and draws as an ordinary one-dimension table. Without `dimension` it fails when drawn. Use `Table` instead.

For a two-way view today, use [heat cells](#8-heat-cells).

There is also no scatter, area, bubble, map, waterfall, funnel, histogram or combined pivot graph. An unknown block type such as `"type": "Pie"` is refused: `The recipe has a wrong shape: ...`.
