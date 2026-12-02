namespace BPS.Canvario;

/// <summary>The semantic Canvas recipe model: measures and dimensions by name, never concrete data.
/// <see cref="CanvasRecipeRenderer"/> resolves it into the <see cref="CanvasBlock"/> tree that <see cref="CanvasPage"/> draws.
/// INVARIANT: a leaf names a column + aggregate against ONE table; no semantic-layer name mapping. Extend only for a real recipe.
/// NEVER: add Filters/TimeRange/Compare speculatively; every new field is optional and null = old behavior.
/// SEE: docs/decisions/canvas-library.md</summary>
public enum CanvasRecipeBlockType { Row, Grid, Section, Kpi, Line, Bar, Table, Matrix, Text }

public sealed record CanvasRecipe(
    string Id,
    string Title,
    string? Subtitle,
    /// <summary>Name of the data source the queries run against (the host maps it to a connection); one binding per recipe.</summary>
    string WarehouseId,
    /// <summary>SQL table every leaf queries; one table per recipe (a block can override it).</summary>
    string Table,
    IReadOnlyList<CanvasRecipeBlock> Blocks,
    /// <summary>Optional schema of the table (e.g. "gas"); null = the warehouse connection's default.
    /// WHY: there is no single default schema across warehouses (one warehouse keeps its tables under "sales", another under "dbo").</summary>
    string? Schema = null,
    /// <summary>Optional ONE dimension-table LEFT JOIN applied to EVERY leaf (fact + one lookup for a label or grouping).
    /// INVARIANT: columns are referenced unqualified; a name on both tables is a real ambiguous-column SQL error. Null = no join.</summary>
    CanvasRecipeJoin? Join = null,
    /// <summary>Optional WHERE filters applied to EVERY leaf; recipe-wide, not per block. Null/empty = unfiltered.
    /// INVARIANT: closed numeric/date RANGE per column, not an expression language.
    /// WHY: without it a chart for "June 2024" silently showed all-time totals, unlike the period-scoped text answer.</summary>
    IReadOnlyList<CanvasRecipeFilter>? Filters = null,
    /// <summary>Sugar for one recipe-wide period: takes a <c>{start, endExclusive}</c> pair and merges into
    /// <see cref="Filters"/> as one half-open range (<c>Column &gt;= Start AND Column &lt; EndExclusive</c>). Null = no period.
    /// INVARIANT: only right for a real date/datetime column; an integer yyyymmdd key needs an inclusive Filters entry.</summary>
    CanvasRecipePeriod? Period = null,
    /// <summary>App-level roles (e.g. "VP") allowed to view the recipe and its snapshots. Null/empty = everyone.
    /// INVARIANT: a hard gate, checked by the caller (user_roles) at get/list/render and the dashboard; this library only carries it.
    /// NEVER: source it from semantic-model RLS roles; a warehouse recipe has no model and a viewer may have no Fabric access.</summary>
    IReadOnlyList<string>? AllowedRoles = null,
    /// <summary>Short uppercase label above the masthead title (e.g. "BPS · Sales Pulse Mockup"). Null = no eyebrow.</summary>
    string? Eyebrow = null,
    /// <summary>Line naming the data source, shown beside the title; a literal "\n" splits lines. Plain text, never HTML.</summary>
    string? SourceLine = null,
    /// <summary>Id of a stored SQL model whose measures and dimensions the leaves name. The host expands the recipe against that model before
    /// rendering (table, join, filters); this library never sees the model. Null = an ordinary table recipe.</summary>
    string? SqlModelId = null,
    /// <summary>Power BI / Fabric workspace of a semantic model whose published measures the leaves name. Reserved for a host that reads the model;
    /// a standalone implementation does not use it. Set together with <see cref="DatasetId"/>; null = an ordinary table recipe.</summary>
    string? WorkspaceId = null,
    /// <summary>Id of the semantic model (dataset) in <see cref="WorkspaceId"/>. Same reservation as <see cref="WorkspaceId"/>.</summary>
    string? DatasetId = null);

/// <summary>One recipe-wide range filter: <c>Column BETWEEN Min AND Max</c> (either bound may be omitted, not both).
/// NEVER: arbitrary SQL text; values are plain numeric or date literals (<see cref="CanvasSqlQueryBuilder.ValidateFilterValue"/>).</summary>
public sealed record CanvasRecipeFilter(
    string Column,
    string? Min = null,
    string? Max = null,
    /// <summary>Exclusive upper bound (<c>Column &lt; MaxExclusive</c>); use for a half-open period end. At most one of Max/MaxExclusive.</summary>
    string? MaxExclusive = null,
    /// <summary>Categorical match: <c>Column IN (...)</c>, quoted by <see cref="CanvasSqlQueryBuilder.BuildWhereClause"/>.</summary>
    IReadOnlyList<string>? In = null,
    /// <summary>Categorical exclusion: <c>Column NOT IN (...)</c>.</summary>
    IReadOnlyList<string>? NotIn = null,
    /// <summary>Pattern exclusion: <c>Column NOT LIKE '...'</c>, one clause per pattern.</summary>
    IReadOnlyList<string>? NotLike = null,
    /// <summary>Keep rows whose <see cref="Column"/> is in a lookup table's key list filtered by <see cref="CanvasFilterSubquery.Where"/>:
    /// <c>Column IN (SELECT KeyColumn FROM Table WHERE ...)</c>. For a condition on a table the recipe does not join.</summary>
    CanvasFilterSubquery? Subquery = null,
    /// <summary>NotIn / NotLike also keep the rows where <see cref="Column"/> is NULL (NULL "is not X"). Set for a SQL model's exclusions, which mean that.
    /// Off, the exclusion is plain SQL and a NULL row is dropped.</summary>
    bool KeepNull = false);

/// <summary>The lookup side of a <see cref="CanvasRecipeFilter.Subquery"/>. INVARIANT: <see cref="Where"/> holds plain filters only; a filter inside it may not carry a Subquery.</summary>
public sealed record CanvasFilterSubquery(string Table, string KeyColumn, IReadOnlyList<CanvasRecipeFilter> Where, string? Schema = null);

/// <summary>Sugar for <see cref="CanvasRecipe.Period"/>: a half-open date range on one column, same validation as <see cref="CanvasRecipeFilter"/>.</summary>
public sealed record CanvasRecipePeriod(string Column, string Start, string EndExclusive);

/// <summary>One dimension-table LEFT JOIN for every leaf: <c>LEFT JOIN [Schema].[Table] ON [recipe.Table].[LeftColumn] = [Table].[RightColumn]</c>.
/// LeftColumn is on the recipe's own table, RightColumn on THIS table; named separately because a foreign key and its key rarely share a name.</summary>
public sealed record CanvasRecipeJoin(
    string Table,
    string LeftColumn,
    string RightColumn,
    /// <summary>Schema of the JOINED table; null = the recipe's own Schema (not the warehouse default). Set only when it differs.</summary>
    string? Schema = null);

/// <summary>One bar or point to colour: its label as drawn, and a colour name.</summary>
public sealed record CanvasRecipeHighlight(string Label, string Color);

/// <summary>The colour names a recipe may use for <see cref="CanvasRecipeBlock.Highlights"/>.</summary>
public static class CanvasHighlight
{
    public static readonly IReadOnlyList<string> Colors = ["yellow", "orange", "red", "green", "blue", "gray"];
    public const int MaxPerBlock = 20;
}

public sealed record CanvasRecipeBlock(
    string Id,
    CanvasRecipeBlockType Type,
    /// <summary>row/grid/section only.</summary>
    IReadOnlyList<CanvasRecipeBlock>? Children = null,
    /// <summary>grid only.</summary>
    int? Columns = null,
    string? Title = null,
    /// <summary>Short line under the block title; rendered for chart blocks (Line/Bar) only. Null = none.</summary>
    string? Subtitle = null,
    /// <summary>kpi/line/bar/table/matrix only — the leaf's semantic query.</summary>
    CanvasLeafQuery? Query = null,
    /// <summary>data leaves only — presentation hints (thresholds).</summary>
    CanvasLeafFormat? Format = null,
    /// <summary>text only.</summary>
    string? Text = null,
    /// <summary>Data leaves (Kpi, Bar, Line, Table): static note under the value(s)/rows/chart or a breakdown footnote. Presentational only. Null = none.</summary>
    string? Caption = null,
    /// <summary>Row/Grid/Section only: "section" (default) or "tag", a compact uppercase divider label. Same Title either way.
    /// INVARIANT: no CanRender guardrail; a title always renders either way, so there is nothing to fall back from.</summary>
    string RenderAs = "section",
    /// <summary>Data leaves: per-block override of <see cref="CanvasRecipe.Table"/>. Null = the recipe's table.
    /// INVARIANT: each block still runs its own single-table query; this never combines tables into one query or one chart series.
    /// SEE: <see cref="CanvasLeafQuery.SeriesSources"/> for one chart over several tables.</summary>
    string? Table = null,
    /// <summary>Schema of the <see cref="Table"/> override; only meaningful with it. Null = the recipe's Schema
    /// (a caller who sets Table but not Schema most likely means the same schema).</summary>
    string? Schema = null,
    /// <summary>Block-level LEFT JOIN, used only when this block's own Table override is set. The recipe-wide Join still applies to every other block.</summary>
    CanvasRecipeJoin? BlockJoin = null,
    /// <summary>Text leaf only: turns the block into a real hyperlink; the ONLY way to link out of a Canvas page.
    /// Best target: the durable <c>/dashboard/reports/by-name/{clientKey}/{recipeName}</c> route, not an ephemeral snapshot id.
    /// RenderAs "nav" on this block or its parent Row gives a pill/tab look. Null = plain paragraph.</summary>
    string? Href = null,
    /// <summary>Kpi only: visible name of a single-measure KPI, instead of the humanized column name.
    /// <see cref="Title"/> stays an extra heading above it. Ignored on a multi-measure strip. Null = humanized column name.</summary>
    string? Label = null,
    /// <summary>Bar and Line only (plain, one series): colour named bars or points. Each entry matches the bar's or point's label (the Dimension value as drawn, ignoring case)
    /// and gives it one of <see cref="CanvasHighlight.Colors"/>. A highlight beats the "largest bar in red" default. Null = none.
    /// INVARIANT: colours are names, never hex (the page maps each name to a theme variable). A chart drawn as a treemap or stacked bars ignores highlights and says so in the render notes.</summary>
    IReadOnlyList<CanvasRecipeHighlight>? Highlights = null)
{
    public bool IsContainer => Type is CanvasRecipeBlockType.Row or CanvasRecipeBlockType.Grid or CanvasRecipeBlockType.Section;
    public bool IsDataLeaf => Type is CanvasRecipeBlockType.Kpi or CanvasRecipeBlockType.Line
        or CanvasRecipeBlockType.Bar or CanvasRecipeBlockType.Table or CanvasRecipeBlockType.Matrix;
}

/// <summary>A semantic query carried by a data leaf: column names + an aggregate, never SQL (<see cref="CanvasSqlQueryBuilder"/> builds the SELECT).</summary>
public sealed record CanvasLeafQuery(
    /// <summary>The column to aggregate. Ignored when <see cref="Measures"/> is set.</summary>
    string Measure,
    /// <summary>GROUP BY column for line/bar/table/matrix. Null for a single-row kpi, except flat-Kpi sparkline where it is the trend's x-axis.</summary>
    string? Dimension = null,
    /// <summary>"sum" (default) | "count" | "avg" | "max" | "min".</summary>
    string Aggregate = "sum",
    /// <summary>Alternate presentation of the SAME query and data; never changes what is queried, so restricted-column, filter
    /// and role checks still apply. Each mode silently falls back to its default when the data cannot be drawn honestly.
    ///   - Plain Bar: "bar" (default) | "treemap" | "pie" | "donut"; treemap falls back on a negative value or over 8 categories (TreemapChart.CanRender), pie and donut on a negative value, a zero total or over 6 categories (PieChart.CanRender).
    ///   - Stacked/combo Bar (SeriesDimension): "stackedBars" (default) | "heatCells", the same pivot as a heat-shaded crosstab
    ///     (HeatMatrixChart.CanRender); Overlay/Overlay2 lines are ignored there on purpose.
    ///   - Kpi breakdown: "rows" (default) | "proportionalBar", one thin bar ABOVE the rows, never replacing them (ProportionalBar.CanRender; over 8 categories or negative = rows only).
    ///   - Flat Kpi: "value" (default) | "sparkline"; needs Dimension, runs a SECOND query over the same Measure/Aggregate
    ///     (BuildSeries), omitted under 2 points (SparklineChart.CanRender).
    ///   - Table/Matrix: "table" (default) | "callout", the pre-ranked 2-column (dimension, Value) rows as a short numbered list;
    ///     set Sort:"Value", SortDir:"Descending", Limit 5-10 (RankedCallout.CanRender); "rankedCards" is described on SparklineDimension.
    /// WHY: Power BI guidance here says no pie/donut (use treemap) and the matrix had no Canvas equivalent.</summary>
    string RenderAs = "bar",
    /// <summary>Column to ORDER BY. Defaults to <see cref="Dimension"/> when set.</summary>
    string? Sort = null,
    string SortDir = "Ascending",
    int? Limit = null,
    /// <summary>Kpi only: multiplies every DOLLAR figure this leaf produces by this factor before formatting; 1 = no change.
    /// Set 1000 when the column already holds thousands of dollars (416.3 = $416,300) so FormatMoney's $/K/M scaling is not applied twice.
    /// INVARIANT: applies to flat Kpi values/PrimaryValue, Plan/Total and breakdown category Value; NEVER to Count; not to Line/Bar/Table/Matrix.</summary>
    double ValueScale = 1,
    /// <summary>Kpi (flat/breakdown/Plan/Total) and Table/Matrix: how to format displayed values.
    /// "money" = FormatMoney $/K/M scaling ("$1.35M"); "count" = integer with thousands separators, no $.
    /// Null keeps the bare number on a Kpi; a Table/Matrix still gets thousands separators but no $.
    /// WHY: opt-in per leaf; a measure named "Amount" or "Volume" is no reliable signal for which format is right.</summary>
    string? ValueType = null,
    /// <summary>kpi only: a STRIP of several columns, each aggregated the same way, as stacked label/value lines in one card. Takes over from <see cref="Measure"/>.</summary>
    IReadOnlyList<string>? Measures = null,
    /// <summary>matrix only: the second GROUP BY column (columns of the crosstab).</summary>
    string? ColumnDimension = null,
    /// <summary>bar only: second GROUP BY column whose distinct values become STACKED segments per dimension bucket
    /// (e.g. Status splitting Revenue into Green/Yellow/Red). Null = plain single-series bar.</summary>
    string? SeriesDimension = null,
    /// <summary>bar only: second measure (by <see cref="OverlayAggregate"/>) over the SAME Dimension buckets, drawn as a line over the bars.
    /// Independent of SeriesDimension.</summary>
    string? OverlayMeasure = null,
    string OverlayAggregate = "sum",
    /// <summary>Optional table to query <see cref="OverlayMeasure"/> against (e.g. a small FactBudget). Null = the leaf's own table.
    /// <see cref="OverlaySchema"/>/<see cref="OverlayJoin"/> are that table's own schema/join.</summary>
    string? OverlayTable = null,
    string? OverlaySchema = null,
    CanvasRecipeJoin? OverlayJoin = null,
    /// <summary>bar only: a SECOND overlay line on its own right-side axis scaled 0-100% (e.g. a margin % line beside a $ Budget line).
    /// Same dimension buckets as the bars.</summary>
    string? Overlay2Measure = null,
    string Overlay2Aggregate = "avg",
    /// <summary>Table/schema/join override for THIS overlay, independent of the first overlay's. Null = the leaf's own table.</summary>
    string? Overlay2Table = null,
    string? Overlay2Schema = null,
    CanvasRecipeJoin? Overlay2Join = null,
    /// <summary>kpi only: groups a count + a $ measure by this column into per-category breakdown ROWS in one card (e.g. Green 946 $14.00M),
    /// instead of the flat label/value strip.</summary>
    string? BreakdownDimension = null,
    /// <summary>kpi breakdown only: column COUNTed (always a row count, never summed) per category.</summary>
    string? BreakdownCountColumn = null,
    /// <summary>kpi breakdown only: column SUMmed per category — the $ half of each row.</summary>
    string? BreakdownValueMeasure = null,
    /// <summary>kpi (flat or breakdown): one comparison figure (e.g. total Plan/Budget ARR) over the WHOLE filtered table, no grouping.
    /// INVARIANT: rendered differently by design. Flat kpi = an automatic "X% to plan" subtitle PLUS Plan as its own bordered row.
    /// Breakdown kpi = ONE subtitle line above the rows ("X% to plan · Budget $Y"), no separate row. Never part of the per-category rows.</summary>
    string? PlanMeasure = null,
    string PlanAggregate = "sum",
    /// <summary>Display label for the Plan row/subtitle (e.g. "Budget"); null = humanized <see cref="PlanMeasure"/> column name.</summary>
    string? PlanLabel = null,
    /// <summary>Fan-out guard for PlanMeasure, which sums the WHOLE raw table with no GROUP BY.
    /// Set to the column PlanMeasure is constant PER (e.g. "MonthLabel") and the query dedupes (that column, PlanMeasure) pairs first.
    /// Null = original un-deduped SUM; correct when PlanMeasure really is one row per fact.
    /// WHY: a BreakdownDimension repeats the same Budget once per category, so a plain SUM triple-counts it; ValueScale cannot fix that.</summary>
    string? PlanDistinctByColumn = null,
    /// <summary>kpi only: a SECOND independent aggregate row beside Plan (e.g. "Total accounts: 143, $2.20M").
    /// INVARIANT: at least one of <see cref="TotalCountColumn"/>/<see cref="TotalValueMeasure"/> must be set.</summary>
    string? TotalLabel = null,
    /// <summary>Total row only: column COUNTed (always a row count) over the whole filtered table, no grouping.</summary>
    string? TotalCountColumn = null,
    /// <summary>Total row only: column SUMmed over the whole filtered table, no grouping — the $ half of the Total row.</summary>
    string? TotalValueMeasure = null,
    /// <summary>Same fan-out fix as <see cref="PlanDistinctByColumn"/> for <see cref="TotalValueMeasure"/>; TotalCountColumn needs none.</summary>
    string? TotalDistinctByColumn = null,
    /// <summary>Table/Matrix only, "top movers": the date column BOTH windows below are scoped over. Setting it plus all four
    /// *PeriodStart/*PeriodEndExclusive fields turns BuildTable into a period-over-period DELTA per <see cref="Dimension"/> value
    /// (Measure over Current minus the same over Prior), ranked by absolute delta; <see cref="Sort"/> is ignored on this path.
    /// SortDir defaults "Ascending" (smallest movers first); set "Descending" for biggest movers. Null = ordinary single-window path.
    /// NEVER: also set CanvasRecipe.Period on this column; recipe.Filters (non-date) still apply to both windows.
    /// WHY: separate from Period/Filters because a second window in that merge could double-apply the current filter to the prior range.</summary>
    string? PriorPeriodColumn = null,
    /// <summary>The "now" window's inclusive start (plain number or ISO date/datetime); see <see cref="PriorPeriodColumn"/>.</summary>
    string? CurrentPeriodStart = null,
    /// <summary>The "now" window's exclusive end; see <see cref="PriorPeriodColumn"/>.</summary>
    string? CurrentPeriodEndExclusive = null,
    /// <summary>The comparison window's inclusive start; pass literal dates, this schema does not compute the shift.</summary>
    string? PriorPeriodStart = null,
    /// <summary>The comparison window's exclusive end; see <see cref="PriorPeriodColumn"/>.</summary>
    string? PriorPeriodEndExclusive = null,
    /// <summary>Table leaf, RenderAs "rankedCards" only: one card per Dimension value, ranked by Measure/Aggregate descending,
    /// with a proportional bar (longest = 100%) and the value. Set this to the trend's x-axis column (e.g. "MonthLabel") to add a sparkline;
    /// omit it for bar + value only. Reuses the Kpi breakdown's per-row sparkline pivot (Dimension = category, this = time axis).</summary>
    string? SparklineDimension = null,
    /// <summary>Bar only: ONE chart whose own series come from DIFFERENT tables (e.g. stacked Online+Store revenue), in ONE SQL statement:
    /// a UNION ALL of one pre-aggregated branch per source (<see cref="CanvasSqlQueryBuilder.BuildUnionSeries"/>).
    /// Each source names its own table/measure/aggregate; <see cref="Dimension"/> is the shared trend axis unless a source sets DimensionColumn.
    /// INVARIANT: at least 2 sources (one source = an ordinary Bar); mutually exclusive with <see cref="SeriesDimension"/>;
    /// <see cref="Measure"/> is unused and must be the literal "ignored". Violations throw a named error, never silently wrong.
    /// Overlay/Overlay2 ARE supported, queried against THIS leaf's own recipe/block table (still required). Null = single-table Bar.
    /// SEE: get_canvas_render_pattern("seriesSources") and ("multiTable"), the separate-visuals mechanism it is confused with.</summary>
    IReadOnlyList<CanvasSeriesSource>? SeriesSources = null,
    /// <summary>Table leaf, rankedCards only: splits each row's bar into two or more stacked segments (e.g. Online vs Store revenue).
    /// Reuses <see cref="CanvasSeriesSource"/>, but each source runs its OWN BuildTable-shaped query grouped by <see cref="Dimension"/>
    /// and is matched back to the primary rows by that label; a missing label contributes 0.
    /// INVARIANT: the leaf's own Measure/Aggregate/Table is the FIRST segment, so a 2-source list means 2 segments total. Null = single fill.</summary>
    IReadOnlyList<CanvasSeriesSource>? SegmentSources = null,
    /// <summary>Table leaf, rankedCards only: adds a colored margin-% column (green &gt;=0, red &lt;0) computed as
    /// SUM(MarginMeasure) / denominator * 100 per Dimension value, from its own query. Table/Schema/Join default to this leaf's
    /// unless <see cref="MarginTable"/> is set. Null = no margin column.</summary>
    string? MarginMeasure = null,
    /// <summary>Margin denominator: "total" (default; primary + every SegmentSources value, the row's full bar) or "primary"
    /// (only the leaf's own Measure, e.g. Gross Profit / Product Sales). Ignored when MarginMeasure is null.</summary>
    string MarginDenominator = "total",
    /// <summary>Overrides the table <see cref="MarginMeasure"/> is queried against; null = this leaf's own Table.</summary>
    string? MarginTable = null,
    string? MarginSchema = null,
    CanvasRecipeJoin? MarginJoin = null,
    /// <summary>Flat Kpi sparkline only: table the trend query runs against; null = the leaf's own Table.
    /// WHY: a headline from a single-row *Comparison view (vw_SalesComparison) has no month column to group by, so the trend
    /// reads a per-month source (vw_SalesSummary) while the headline keeps the view; same idea as MarginTable.</summary>
    string? SparklineTable = null,
    string? SparklineSchema = null,
    CanvasRecipeJoin? SparklineJoin = null,
    /// <summary>Extra WHERE filters for THIS leaf only, ANDed with <see cref="CanvasRecipe.Filters"/> (e.g. a Deals Won KPI on <c>StageName in ["Closed Won"]</c>).
    /// WHY: a leaf's own <c>filters</c> deserialize here; dropped silently, such a KPI would show the unfiltered total. Null = none.</summary>
    IReadOnlyList<CanvasRecipeFilter>? Filters = null,
    /// <summary>Line and Table only: several measures over the SAME <see cref="Dimension"/> buckets. Line = one line per entry with a legend; Table = one value column per entry.
    /// Each entry runs its own query of the ordinary one-measure shape (same table, join and filters). <see cref="Measure"/> is unused and may be the literal "ignored".
    /// INVARIANT: a bucket where an entry's aggregate is NULL stays missing (a gap in the line, an empty cell); it is never drawn or shown as zero.
    /// Not combined with RenderAs "callout"/"rankedCards" or PriorPeriodColumn (a named error). Null or empty = the ordinary one-measure Line or Table, unchanged.</summary>
    IReadOnlyList<CanvasSeriesMeasure>? SeriesMeasures = null,
    /// <summary>Line with <see cref="SeriesMeasures"/> only: the Dimension value, as drawn on the axis, of the FIRST forecast bucket. From there to the right edge the chart is shaded and labelled "Forecast".
    /// INVARIANT: presentation only; it never changes what is queried, and no value is computed from it. Null = no forecast window.
    /// A value that matches no bucket draws no window and leaves a render note.</summary>
    string? ForecastFrom = null);

/// <summary>One measure of a <see cref="CanvasLeafQuery.SeriesMeasures"/> Line or Table.</summary>
public sealed record CanvasSeriesMeasure(
    string Measure,
    /// <summary>Legend text or column heading; null = the humanized column name.</summary>
    string? Label = null,
    /// <summary>"sum" (default) | "count" | "avg" | "max" | "min".</summary>
    string Aggregate = "sum",
    /// <summary>Line only, one of <see cref="CanvasSeriesStyle.Styles"/>: "actual" (solid, accent colour), "plan" (thin, gray), "forecast" (dashed, amber, open points). Ignored by a Table.</summary>
    string Style = "actual");

/// <summary>The line styles a <see cref="CanvasSeriesMeasure"/> may name. INVARIANT: names only, never colours; the page maps each to theme variables.</summary>
public static class CanvasSeriesStyle
{
    public static readonly IReadOnlyList<string> Styles = ["actual", "plan", "forecast"];
    public const int MaxPerBlock = 6;
}

/// <summary>One table contributing a series to a <see cref="CanvasLeafQuery.SeriesSources"/> chart. Each source runs its own
/// pre-grouped aggregate query, UNION ALL'd with the others into one statement.</summary>
public sealed record CanvasSeriesSource(
    string Table,
    /// <summary>This source's own measure column, NOT the leaf's <see cref="CanvasLeafQuery.Measure"/> (which is "ignored" here).</summary>
    string Measure,
    /// <summary>Series label, shown in the legend/tooltip as given (e.g. "Online").</summary>
    string SeriesLabel,
    /// <summary>Optional schema of this source's table; null = the recipe's own schema.</summary>
    string? Schema = null,
    /// <summary>"sum" (default) | "count" | "avg" | "max" | "min"; this source's own aggregate.</summary>
    string Aggregate = "sum",
    /// <summary>This source's name for the shared trend-axis column, only when it differs from the leaf's Dimension ("DateKey" vs "SaleDate").
    /// Null = the leaf's Dimension. When <see cref="Join"/> is set the column is looked up on the JOINED table.</summary>
    string? DimensionColumn = null,
    /// <summary>This source's own dimension-table LEFT JOIN (e.g. a transaction fact to DimDate to bucket by <c>MonthLabel</c>).
    /// INVARIANT: per source, not shared; each source has its own foreign key even when two target the same dimension. Null = own table alone.</summary>
    CanvasRecipeJoin? Join = null);

/// <summary>Presentation hints for a data leaf. Purely visual — never changes the numbers.</summary>
public sealed record CanvasLeafFormat(
    IReadOnlyList<ThresholdTable.Threshold>? Thresholds = null,
    /// <summary>Threshold test column: index into the rendered table's columns (dimension 0, measure 1).</summary>
    int ThresholdColumnIndex = 1,
    /// <summary>Kpi breakdown only: explicit dot/segment color per row label, e.g. {"Archive Firms": "neutral"}; a value is a token
    /// ("good"|"warn"|"danger"|"neutral") or a literal CSS color. An unlisted label keeps the name-based guess (RAG names fixed, others hashed).
    /// WHY: that guess shows a non-RAG category as an arbitrary color, not a deliberate gray-except-one-red scheme.</summary>
    IReadOnlyDictionary<string, string>? CategoryColors = null,
    /// <summary>Flat single-measure Kpi only: the name of a threshold rule a person set in the client's business context
    /// ("Net margin floor"). The tile is drawn OK / Watch / Bad against that rule's limits (see <see cref="CanvasKpiJudge"/>).
    /// Only a single-measure rule fits a tile; a ratio rule needs two measures and is refused by the host. Null = no status.</summary>
    string? ThresholdRule = null);
