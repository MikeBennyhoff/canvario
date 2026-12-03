namespace BPS.Canvario;

/// <summary>Resolves a <see cref="CanvasRecipe"/> into an HTML page: walks the block tree, runs each data leaf through the injected
/// <paramref name="runQuery"/>, shapes results (<see cref="CanvasResultShaper"/>), renders via <see cref="CanvasPage"/>.
/// WHY injected: no I/O in core logic, and each host supplies its own runner (its own database, its own sign-in).
/// This project has no project references on purpose.</summary>
public static class CanvasRecipeRenderer
{
    /// <summary>Runs a SQL string against the recipe's warehouse and returns rows —
    /// the ONE seam between this class and a real database.</summary>
    public delegate Task<List<Dictionary<string, object?>>> QueryRunner(string sql, CancellationToken ct);

    /// <summary>Same render as <see cref="RenderAsync"/>, plus the presentation fallbacks it
    /// made (a requested mode that drew as the plain version, with the reason). The HTML is
    /// identical; the notes are metadata only.</summary>
    public static async Task<(string Html, IReadOnlyList<CanvasBlockNote> Notes)> RenderWithNotesAsync(
        CanvasRecipe recipe, QueryRunner runQuery, CancellationToken ct = default, CanvasSqlDialect dialect = CanvasSqlDialect.SqlServer)
    {
        using var scope = CanvasRenderNotes.Begin(out var notes);
        var html = await RenderAsync(recipe, runQuery, ct, dialect);
        return (html, notes);
    }

    /// <summary>Renders the page. <paramref name="dialect"/> is the SQL flavor the queries are written in (SqlServer by default, unchanged);
    /// the developer's <paramref name="runQuery"/> then runs that text as it is, with no translation.</summary>
    public static async Task<string> RenderAsync(CanvasRecipe recipe, QueryRunner runQuery, CancellationToken ct = default, CanvasSqlDialect dialect = CanvasSqlDialect.SqlServer)
    {
        using var dialectScope = CanvasSqlDialects.Begin(dialect);
        var effectiveFilters = MergePeriod(recipe.Filters, recipe.Period);
        var resolvedBlocks = new List<CanvasBlock>();
        foreach (var block in recipe.Blocks)
            resolvedBlocks.Add(await ResolveAsync(block, recipe.Table, recipe.Schema, effectiveFilters, recipe.Join, runQuery, ct));

        // A recipe's top-level Blocks list is implicitly stacked vertically — wrap it
        // in one Section so CanvasPage has a single root, same as any other container.
        var root = new CanvasBlock(recipe.Id, CanvasBlockType.Section, Children: resolvedBlocks);
        return CanvasPage.RenderPage(recipe.Title, recipe.Subtitle, root, recipe.Eyebrow, recipe.SourceLine);
    }

    /// <summary>Folds <see cref="CanvasRecipe.Period"/> (a start / end-exclusive pair)
    /// into the recipe's explicit <see cref="CanvasRecipe.Filters"/> as one additional
    /// half-open range filter, so every leaf's WHERE clause sees a single flat filter
    /// list regardless of which field the caller used.</summary>
    private static IReadOnlyList<CanvasRecipeFilter>? MergePeriod(
        IReadOnlyList<CanvasRecipeFilter>? filters, CanvasRecipePeriod? period)
    {
        if (period is null) return filters;
        var periodFilter = new CanvasRecipeFilter(period.Column, Min: period.Start, MaxExclusive: period.EndExclusive);
        return filters is null or { Count: 0 } ? new[] { periodFilter } : filters.Append(periodFilter).ToList();
    }

    /// <summary>Picks the (table, schema, join) an overlay query runs against: its own
    /// <see cref="CanvasLeafQuery.OverlayTable"/>/OverlaySchema/OverlayJoin (or the
    /// Overlay2 equivalents) when the leaf set one — a real Budget/Target figure often
    /// lives in its own small table — otherwise the leaf's own contextual table/schema/
    /// join, unchanged from before either override field existed. Schema/join are tied
    /// to WHICHEVER table is actually being queried — an override table never inherits
    /// the leaf's own schema/join, since those describe a different table entirely.</summary>
    private static (string Table, string? Schema, CanvasRecipeJoin? Join) ResolveOverlayContext(
        string? overlayTable, string? overlaySchema, CanvasRecipeJoin? overlayJoin,
        string table, string? schema, CanvasRecipeJoin? join)
        => overlayTable is not null ? (overlayTable, overlaySchema, overlayJoin) : (table, schema, join);

    /// <summary>Resolves one block; any recipe error from a LEAF is re-thrown naming the block (WHY: a bare "measure '' is not a valid identifier" named no block).</summary>
    private static async Task<CanvasBlock> ResolveAsync(
        CanvasRecipeBlock block, string table, string? schema, IReadOnlyList<CanvasRecipeFilter>? filters, CanvasRecipeJoin? join, QueryRunner runQuery, CancellationToken ct)
    {
        // The query function can ask which block is being drawn (see CanvasBlockScope).
        using var blockScope = CanvasBlockScope.Begin(block.Id);
        try
        {
            var resolved = await ResolveCoreAsync(block, table, schema, filters, join, runQuery, ct);
            // Only a plain one-series Bar or Line carries highlights through (CanvasResultShaper.ShapeSeries); any other drawing of the block says so instead of dropping them silently.
            if (block.Highlights is { Count: > 0 } && resolved.Highlights is null)
                CanvasRenderNotes.Fallback(block.Id, "highlights", "not drawn", "highlights are drawn only on a plain one-series bar or line chart");
            return resolved;
        }
        catch (CanvasRecipeException ex) when (!block.IsContainer && !ex.Message.Contains($"'{block.Id}'", StringComparison.Ordinal))
        {
            throw new CanvasRecipeException($"block '{block.Id}' ({block.Type}): {ex.Message}");
        }
    }

    private static async Task<CanvasBlock> ResolveCoreAsync(
        CanvasRecipeBlock block, string table, string? schema, IReadOnlyList<CanvasRecipeFilter>? filters, CanvasRecipeJoin? join, QueryRunner runQuery, CancellationToken ct)
    {
        if (block.IsContainer)
            return await ResolveContainerAsync(block, table, schema, filters, join, runQuery, ct);

        if (block.Type == CanvasRecipeBlockType.Text)
            return new CanvasBlock(block.Id, CanvasBlockType.Text, Text: block.Text, Href: block.Href, RenderAs: block.RenderAs);

        if (block.Query is null)
            throw new CanvasRecipeException($"{block.Type} leaf '{block.Id}' needs a Query.");

        // A leaf's own Filters AND with the recipe-wide ones (see CanvasLeafQuery.Filters).
        if (block.Query.Filters is { Count: > 0 } leafFilters)
            filters = filters is null or { Count: 0 } ? leafFilters : filters.Concat(leafFilters).ToList();

        // INVARIANT: SeriesSources is checked BEFORE the per-block Table override; each source names its OWN table, so the recipe/block table, schema and join
        // locals matter only as the fallback schema a source may omit. The bars stay one query; BuildUnionSeries validates every conflicting combination before building SQL.
        // An overlay is a separate independent figure, so it runs as its own extra query against the leaf's table by default, or OverlayTable/Overlay2Table when set.
        if (block.Type == CanvasRecipeBlockType.Bar && block.Query.SeriesSources is { Count: > 0 })
            return await ResolveSeriesSourcesBarAsync(block, table, schema, filters, join, runQuery, ct);

        // INVARIANT: per-block Table override means multiple queries, never multiple tables in one query. Reassigning the table/schema/join locals here keeps every
        // downstream Build*/Shape* call unchanged, and is safe because it runs only for a data leaf, past the container branch, so no sibling ever sees it.
        if (block.Table is not null)
        {
            table = block.Table;
            schema = block.Schema ?? schema;
            join = block.BlockJoin;
        }

        if (block.Query.SeriesMeasures is { Count: > 0 })
            return await ResolveSeriesMeasuresAsync(block, table, schema, filters, join, runQuery, ct);
        if (block.Query.ForecastFrom is not null)
            CanvasRenderNotes.Fallback(block.Id, "forecastFrom", "not drawn", "a forecast window is drawn only on a Line with seriesMeasures");

        // A stacked/combo Bar (SeriesDimension and/or OverlayMeasure set) runs one or two
        // extra queries beyond the plain single-series path - kept as its own branch rather
        // than folded into the switch below so the common Kpi/Line/plain-Bar/Table path stays
        // exactly as simple as it was before this capability existed.
        if (block.Type == CanvasRecipeBlockType.Bar && (block.Query.SeriesDimension is not null
            || block.Query.OverlayMeasure is not null || block.Query.Overlay2Measure is not null))
            return await ResolveStackedOrOverlayBarAsync(block, table, schema, filters, join, runQuery, ct);

        // A kpi's Plan/Total are independent, no-grouping aggregate queries, run whenever the recipe named the column(s), for breakdown AND flat mode.
        if (block.Type == CanvasRecipeBlockType.Kpi)
            return await ResolveKpiAsync(block, table, schema, filters, join, runQuery, ct);

        // RankedCallout slice #2 — a real second query shape (current window minus prior
        // window), triggered by PriorPeriodColumn being set rather than by RenderAs: the
        // delta computation itself is the point, independent of whether it's DRAWN as a
        // callout or an ordinary table — same "presentation is opt-in, separate from what
        // gets queried" split every other RenderAs mode in this file already follows.
        if (block.Type == CanvasRecipeBlockType.Table && block.Query.PriorPeriodColumn is not null)
            return await ResolveRankedDeltaTableAsync(block, table, schema, filters, join, runQuery, ct);

        // rankedCards: the base (Dimension, Value) query is the SAME BuildTable every
        // ordinary Table leaf already uses; only the per-row sparkline is new, and it
        // reuses the Kpi breakdown's own (category, time, value) pivot query verbatim —
        // Dimension plays the "category" role here (BreakdownDimension there),
        // SparklineDimension plays the "time axis" role (Dimension there).
        if (block.Type == CanvasRecipeBlockType.Table && block.Query.RenderAs == "rankedCards")
            return await ResolveRankedCardsAsync(block, table, schema, filters, join, runQuery, ct);

        var sql = block.Type switch
        {
            CanvasRecipeBlockType.Line or CanvasRecipeBlockType.Bar => CanvasSqlQueryBuilder.BuildSeries(table, block.Query, schema, filters, join),
            CanvasRecipeBlockType.Table or CanvasRecipeBlockType.Matrix => CanvasSqlQueryBuilder.BuildTable(table, block.Query, schema, filters, join),
            _ => throw new CanvasRecipeException($"unsupported leaf type {block.Type}"),
        };

        var rows = await runQuery(sql, ct);

        return block.Type switch
        {
            CanvasRecipeBlockType.Line or CanvasRecipeBlockType.Bar => CanvasResultShaper.ShapeSeries(block, rows),
            CanvasRecipeBlockType.Table or CanvasRecipeBlockType.Matrix => CanvasResultShaper.ShapeTable(block, rows),
            _ => throw new CanvasRecipeException($"unsupported leaf type {block.Type}"),
        };
    }

    /// <summary>Line or Table with SeriesMeasures: one ordinary (dimension, Value) query per measure over the same table, join and filters, then aligned by bucket.
    /// INVARIANT: every combination that cannot be drawn honestly is a named error, never a silently different chart.</summary>
    private static async Task<CanvasBlock> ResolveSeriesMeasuresAsync(
        CanvasRecipeBlock block, string table, string? schema, IReadOnlyList<CanvasRecipeFilter>? filters, CanvasRecipeJoin? join, QueryRunner runQuery, CancellationToken ct)
    {
        var query = block.Query!;
        var measures = query.SeriesMeasures!;
        if (block.Type is not (CanvasRecipeBlockType.Line or CanvasRecipeBlockType.Table))
            throw new CanvasRecipeException("seriesMeasures is for a Line or a Table leaf.");
        if (measures.Count > CanvasSeriesStyle.MaxPerBlock)
            throw new CanvasRecipeException($"seriesMeasures takes at most {CanvasSeriesStyle.MaxPerBlock} measures.");
        if (query.PriorPeriodColumn is not null || query.RenderAs is "callout" or "rankedCards")
            throw new CanvasRecipeException("seriesMeasures cannot be combined with renderAs callout or rankedCards, or with priorPeriodColumn.");
        foreach (var m in measures)
            if (!CanvasSeriesStyle.Styles.Contains(m.Style, StringComparer.Ordinal))
                throw new CanvasRecipeException($"seriesMeasures style '{m.Style}' is not one of: {string.Join(", ", CanvasSeriesStyle.Styles)}.");

        var results = new List<(CanvasSeriesMeasure, List<Dictionary<string, object?>>)>(measures.Count);
        foreach (var m in measures)
        {
            var sql = CanvasSqlQueryBuilder.BuildSeries(table, query with { Measure = m.Measure, Aggregate = m.Aggregate }, schema, filters, join);
            results.Add((m, await runQuery(sql, ct)));
        }
        return CanvasResultShaper.ShapeSeriesMeasures(block, results);
    }

    /// <summary>Container block (Row/Grid/Section): resolves each child in order and wraps them.</summary>
    private static async Task<CanvasBlock> ResolveContainerAsync(
        CanvasRecipeBlock block, string table, string? schema, IReadOnlyList<CanvasRecipeFilter>? filters, CanvasRecipeJoin? join, QueryRunner runQuery, CancellationToken ct)
    {
        var children = new List<CanvasBlock>();
        foreach (var child in block.Children ?? Array.Empty<CanvasRecipeBlock>())
            children.Add(await ResolveAsync(child, table, schema, filters, join, runQuery, ct));

        return block.Type switch
        {
            // INVARIANT: Row/Grid/Section carry the recipe's own Title; dropping it silently gave no heading and no error.
            CanvasRecipeBlockType.Row => new CanvasBlock(block.Id, CanvasBlockType.Row, Title: block.Title, Children: children, RenderAs: block.RenderAs),
            CanvasRecipeBlockType.Grid => new CanvasBlock(block.Id, CanvasBlockType.Grid, Title: block.Title, Columns: block.Columns, Children: children, RenderAs: block.RenderAs),
            CanvasRecipeBlockType.Section => new CanvasBlock(block.Id, CanvasBlockType.Section, Title: block.Title, Children: children, RenderAs: block.RenderAs),
            _ => throw new CanvasRecipeException($"unreachable container type {block.Type}"),
        };
    }

    /// <summary>Bar with SeriesSources: one union query plus optional overlay queries.</summary>
    private static async Task<CanvasBlock> ResolveSeriesSourcesBarAsync(
        CanvasRecipeBlock block, string table, string? schema, IReadOnlyList<CanvasRecipeFilter>? filters, CanvasRecipeJoin? join, QueryRunner runQuery, CancellationToken ct)
    {
        System.Diagnostics.Debug.Assert(block.Query is not null, "caller ResolveCoreAsync already rejected a null Query");
        var unionSql = CanvasSqlQueryBuilder.BuildUnionSeries(block.Query, schema, filters);
        var unionRows = await runQuery(unionSql, ct);

        // An overlay with no table of its own reads the block's table when the block names one, like on any other bar. The sources above keep their own tables.
        if (block.Table is not null) (table, schema, join) = (block.Table, block.Schema ?? schema, block.BlockJoin);

        var (overlayTbl, overlaySchema, overlayJoin) = ResolveOverlayContext(block.Query.OverlayTable, block.Query.OverlaySchema, block.Query.OverlayJoin, table, schema, join);
        List<Dictionary<string, object?>>? overlayRows = block.Query.OverlayMeasure is not null
            ? await runQuery(CanvasSqlQueryBuilder.BuildOverlay(overlayTbl, block.Query, overlaySchema, filters, overlayJoin), ct)
            : null;
        var (overlay2Tbl, overlay2Schema, overlay2Join) = ResolveOverlayContext(block.Query.Overlay2Table, block.Query.Overlay2Schema, block.Query.Overlay2Join, table, schema, join);
        List<Dictionary<string, object?>>? overlay2Rows = block.Query.Overlay2Measure is not null
            ? await runQuery(CanvasSqlQueryBuilder.BuildOverlay2(overlay2Tbl, block.Query, overlay2Schema, filters, overlay2Join), ct)
            : null;

        return CanvasResultShaper.ShapeSeriesSources(block, unionRows, overlayRows, overlay2Rows);
    }

    /// <summary>Stacked/combo Bar (SeriesDimension and/or overlay measures set): one or two extra queries beyond the plain path.</summary>
    private static async Task<CanvasBlock> ResolveStackedOrOverlayBarAsync(
        CanvasRecipeBlock block, string table, string? schema, IReadOnlyList<CanvasRecipeFilter>? filters, CanvasRecipeJoin? join, QueryRunner runQuery, CancellationToken ct)
    {
        System.Diagnostics.Debug.Assert(block.Query is not null, "caller ResolveCoreAsync already rejected a null Query");
        var (overlayTbl, overlaySchema, overlayJoin) = ResolveOverlayContext(block.Query.OverlayTable, block.Query.OverlaySchema, block.Query.OverlayJoin, table, schema, join);
        List<Dictionary<string, object?>>? overlayRows = block.Query.OverlayMeasure is not null
            ? await runQuery(CanvasSqlQueryBuilder.BuildOverlay(overlayTbl, block.Query, overlaySchema, filters, overlayJoin), ct)
            : null;
        var (overlay2Tbl, overlay2Schema, overlay2Join) = ResolveOverlayContext(block.Query.Overlay2Table, block.Query.Overlay2Schema, block.Query.Overlay2Join, table, schema, join);
        List<Dictionary<string, object?>>? overlay2Rows = block.Query.Overlay2Measure is not null
            ? await runQuery(CanvasSqlQueryBuilder.BuildOverlay2(overlay2Tbl, block.Query, overlay2Schema, filters, overlay2Join), ct)
            : null;

        if (block.Query.SeriesDimension is not null)
        {
            var seriesRows = await runQuery(CanvasSqlQueryBuilder.BuildStackedSeries(table, block.Query, schema, filters, join), ct);
            return CanvasResultShaper.ShapeStackedBar(block, seriesRows, overlayRows, overlay2Rows);
        }

        // Overlay line(s) over a PLAIN (non-stacked) bar: reuse the ordinary single-series
        // path for the bars themselves, then attach the overlay values by Points order -
        // avoids a second, parallel pivot path for the one-series case.
        var plainRows = await runQuery(CanvasSqlQueryBuilder.BuildSeries(table, block.Query, schema, filters, join), ct);
        var plainBlock = CanvasResultShaper.ShapeSeries(block, plainRows);
        var categories = plainBlock.Points!.Select(p => p.Label).ToList();
        var singleSeries = new[] { (SeriesName: block.Query.Measure, Values: (IReadOnlyList<double>)plainBlock.Points!.Select(p => p.Value).ToList()) };
        var dimCol = block.Query.Dimension!;

        IReadOnlyList<double>? overlayLine = null;
        if (overlayRows is not null)
        {
            // WHY: keyed by the SAME formatter the categories came from; Convert.ToString gave "840.700000" against "840.7", so numeric dimensions never matched and the overlay was all zeros.
            var overlayLookup = overlayRows.ToDictionaryTolerant(
                r => CanvasResultShaper.FormatLabel(r.GetValueOrDefault(dimCol)),
                r => CanvasResultShaper.ToDouble(r.GetValueOrDefault("Value")));
            overlayLine = categories.Select(c => overlayLookup.GetValueOrDefault(c, 0)).ToList();
        }
        IReadOnlyList<double>? overlay2Line = null;
        if (overlay2Rows is not null)
        {
            var overlay2Lookup = overlay2Rows.ToDictionaryTolerant(
                r => CanvasResultShaper.FormatLabel(r.GetValueOrDefault(dimCol)),
                r => CanvasResultShaper.ToDouble(r.GetValueOrDefault("Value")));
            overlay2Line = categories.Select(c => overlay2Lookup.GetValueOrDefault(c, 0)).ToList();
        }
        return plainBlock with
        {
            Categories = categories, StackedSeries = singleSeries, Highlights = null,
            OverlayLine = overlayLine, OverlayLabel = block.Query.OverlayMeasure,
            Overlay2Line = overlay2Line, Overlay2Label = block.Query.Overlay2Measure,
        };
    }

    /// <summary>Kpi leaf: Plan/Total queries, then breakdown or flat mode (with optional sparklines).</summary>
    private static async Task<CanvasBlock> ResolveKpiAsync(
        CanvasRecipeBlock block, string table, string? schema, IReadOnlyList<CanvasRecipeFilter>? filters, CanvasRecipeJoin? join, QueryRunner runQuery, CancellationToken ct)
    {
        System.Diagnostics.Debug.Assert(block.Query is not null, "caller ResolveCoreAsync already rejected a null Query");
        List<Dictionary<string, object?>>? planRows = block.Query.PlanMeasure is not null
            ? await runQuery(CanvasSqlQueryBuilder.BuildPlan(table, block.Query, schema, filters, join), ct)
            : null;
        List<Dictionary<string, object?>>? totalRows = block.Query.TotalCountColumn is not null || block.Query.TotalValueMeasure is not null
            ? await runQuery(CanvasSqlQueryBuilder.BuildTotal(table, block.Query, schema, filters, join), ct)
            : null;

        if (block.Query.BreakdownDimension is not null)
        {
            var breakdownRows = await runQuery(CanvasSqlQueryBuilder.BuildBreakdown(table, block.Query, schema, filters, join), ct);

            // Per-row sparklines (Kpi breakdown only): reuses Dimension a THIRD way —
            // here it names the trend's x-axis column (e.g. "MonthLabel") for each
            // breakdown category, not a plain GROUP BY. Runs the SAME (category, time,
            // value) pivot BuildStackedSeries/ShapeStackedBar already produce for the
            // heat-matrix slice, just with BreakdownDimension as the series column and
            // BreakdownValueMeasure as the summed measure — no new query builder.
            // Independent of RenderAs=="proportionalBar": setting Dimension alone turns
            // this on, so the bucket-bar and per-row sparklines combine freely.
            IReadOnlyDictionary<string, IReadOnlyList<(string Label, double Value)>>? sparklinesByCategory = null;
            if (block.Query.Dimension is not null && block.Query.BreakdownValueMeasure is not null)
            {
                var trendQuery = block.Query with
                {
                    Measure = block.Query.BreakdownValueMeasure,
                    SeriesDimension = block.Query.BreakdownDimension,
                };
                var trendRows = await runQuery(CanvasSqlQueryBuilder.BuildStackedSeries(table, trendQuery, schema, filters, join), ct);
                var trendShaped = CanvasResultShaper.ShapeStackedBar(block with { Query = trendQuery }, trendRows, overlayRows: null, overlay2Rows: null);
                var categories = trendShaped.Categories!;
                sparklinesByCategory = trendShaped.StackedSeries!.ToDictionary(
                    s => s.SeriesName,
                    s => (IReadOnlyList<(string Label, double Value)>)categories.Zip(s.Values, (label, value) => (label, value)).ToList());
            }

            return CanvasResultShaper.ShapeKpiBreakdown(block, breakdownRows, planRows, totalRows, sparklinesByCategory);
        }

        var kpiRows = await runQuery(CanvasSqlQueryBuilder.BuildKpi(table, block.Query, schema, filters, join), ct);

        // Sparkline (flat Kpi only, RenderAs=="sparkline"): a SECOND query, same
        // Measure/Aggregate as the headline but grouped by Dimension — reuses
        // BuildSeries/ShapeSeries verbatim rather than a parallel trend-query path.
        // Dimension being unset is a silent no-op here (falls back to "value" alone
        // at render time), not an error — RenderAs.
        // A multi-measure STRIP (Measures set) gets its OWN trend PER LINE instead —
        // there's no one "the" headline value to hang a single below-card sparkline
        // off of, so each line's value re-runs the same BuildSeries/ShapeSeries query
        // shape with THAT line's own measure substituted in, same reuse-not-a-new-
        // query-type posture as every other RenderAs mode.
        IReadOnlyList<(string Label, double Value)>? sparklinePoints = null;
        IReadOnlyDictionary<string, IReadOnlyList<(string Label, double Value)>>? sparklinesByMeasure = null;
        if (block.Query.RenderAs == "sparkline" && block.Query.Dimension is not null)
        {
            var trendTable = block.Query.SparklineTable ?? table;
            var trendSchema = block.Query.SparklineSchema ?? schema;
            var trendJoin = block.Query.SparklineJoin ?? join;
            if (block.Query.Measures is { Count: > 0 } measureList)
            {
                var dict = new Dictionary<string, IReadOnlyList<(string Label, double Value)>>();
                foreach (var m in measureList)
                {
                    var trendQuery = block.Query with { Measure = m };
                    var trendRows = await runQuery(CanvasSqlQueryBuilder.BuildSeries(trendTable, trendQuery, trendSchema, filters, trendJoin), ct);
                    dict[m] = CanvasResultShaper.ShapeSeries(block with { Query = trendQuery }, trendRows).Points!;
                }
                sparklinesByMeasure = dict;
            }
            else
            {
                var trendRows = await runQuery(CanvasSqlQueryBuilder.BuildSeries(trendTable, block.Query, trendSchema, filters, trendJoin), ct);
                sparklinePoints = CanvasResultShaper.ShapeSeries(block, trendRows).Points;
            }
        }

        return CanvasResultShaper.ShapeKpi(block, kpiRows, planRows, totalRows, sparklinePoints, sparklinesByMeasure);
    }

    /// <summary>Table leaf with PriorPeriodColumn: current-window minus prior-window delta query.</summary>
    private static async Task<CanvasBlock> ResolveRankedDeltaTableAsync(
        CanvasRecipeBlock block, string table, string? schema, IReadOnlyList<CanvasRecipeFilter>? filters, CanvasRecipeJoin? join, QueryRunner runQuery, CancellationToken ct)
    {
        System.Diagnostics.Debug.Assert(block.Query is not null, "caller ResolveCoreAsync already rejected a null Query");
        var deltaSql = CanvasSqlQueryBuilder.BuildRankedDelta(table, block.Query, schema, filters, join);
        var deltaRows = await runQuery(deltaSql, ct);
        return CanvasResultShaper.ShapeTable(block, deltaRows);
    }

    /// <summary>Table leaf with RenderAs rankedCards: base query plus per-row sparkline, segment and margin lookups.</summary>
    private static async Task<CanvasBlock> ResolveRankedCardsAsync(
        CanvasRecipeBlock block, string table, string? schema, IReadOnlyList<CanvasRecipeFilter>? filters, CanvasRecipeJoin? join, QueryRunner runQuery, CancellationToken ct)
    {
        System.Diagnostics.Debug.Assert(block.Query is not null, "caller ResolveCoreAsync already rejected a null Query");
        var cardRows = await runQuery(CanvasSqlQueryBuilder.BuildTable(table, block.Query, schema, filters, join), ct);

        IReadOnlyDictionary<string, IReadOnlyList<(string Label, double Value)>>? sparklinesByLabel = null;
        if (block.Query.SparklineDimension is not null)
        {
            // INVARIANT: the trend is a time series per card and must NOT inherit the block's Sort/SortDir (they rank the CARDS; inherited, a card read
            // "29 Oct -> 25 Oct" with the biggest day first). Limit is cleared too, though BuildStackedSeries never applied it; this keeps the query independent of it.
            var trendQuery = block.Query with
            {
                Dimension = block.Query.SparklineDimension,
                SeriesDimension = block.Query.Dimension,
                Limit = null,
                Sort = null,
                SortDir = "Ascending",
            };
            var trendRows = await runQuery(CanvasSqlQueryBuilder.BuildStackedSeries(table, trendQuery, schema, filters, join), ct);
            var trendShaped = CanvasResultShaper.ShapeStackedBar(block with { Query = trendQuery }, trendRows, overlayRows: null, overlay2Rows: null);
            var timeLabels = trendShaped.Categories!;
            sparklinesByLabel = trendShaped.StackedSeries!.ToDictionary(
                s => s.SeriesName,
                s => (IReadOnlyList<(string Label, double Value)>)timeLabels.Zip(s.Values, (label, value) => (label, value)).ToList());
        }

        // Segment sources: each is its own single-dimension aggregate query (same
        // BuildTable shape the leaf's own primary Measure already runs), keyed back
        // to the primary rows by their shared Dimension label — see
        // CanvasLeafQuery.SegmentSources's own doc comment for why this is NOT the
        // same mechanism as a stacked Bar's SeriesSources (that UNIONs into one chart
        // series list; this looks each source up per-row instead).
        IReadOnlyList<(string SeriesLabel, IReadOnlyDictionary<string, double> ByLabel)>? segmentsByLabel = null;
        if (block.Query.SegmentSources is { Count: > 0 } segments)
        {
            var built = new List<(string, IReadOnlyDictionary<string, double>)>();
            foreach (var source in segments)
            {
                var segQuery = block.Query with
                {
                    Measure = source.Measure,
                    Aggregate = source.Aggregate,
                    Dimension = source.DimensionColumn ?? block.Query.Dimension,
                    RenderAs = "table",
                    // The cards decide which rows show: a lookup with their limit took its own top N and a card lost a segment it has.
                    Limit = null,
                    Sort = null,
                };
                var segRows = await runQuery(
                    CanvasSqlQueryBuilder.BuildTable(source.Table, segQuery, source.Schema ?? schema, filters, source.Join ?? join), ct);
                built.Add((source.SeriesLabel, CanvasResultShaper.MapDimensionToValue(segRows, segQuery.Dimension!)));
            }
            segmentsByLabel = built;
        }

        // Margin %: one more per-row lookup query, same shape as a segment source —
        // see CanvasLeafQuery.MarginMeasure's own doc comment.
        IReadOnlyDictionary<string, double>? marginNumeratorByLabel = null;
        if (block.Query.MarginMeasure is { } marginMeasure)
        {
            var marginQuery = block.Query with { Measure = marginMeasure, RenderAs = "table", Limit = null, Sort = null };
            var marginRows = await runQuery(
                CanvasSqlQueryBuilder.BuildTable(block.Query.MarginTable ?? table, marginQuery,
                    block.Query.MarginSchema ?? schema, filters, block.Query.MarginJoin ?? join), ct);
            marginNumeratorByLabel = CanvasResultShaper.MapDimensionToValue(marginRows, block.Query.Dimension!);
        }

        return CanvasResultShaper.ShapeRankedCards(block, cardRows, sparklinesByLabel, segmentsByLabel, marginNumeratorByLabel);
    }
}
