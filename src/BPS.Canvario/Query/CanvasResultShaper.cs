using System.Globalization;

namespace BPS.Canvario;

/// <summary>Turns raw query rows into the CONCRETE block fields the page renders.
/// Rows are one <see cref="Dictionary{TKey,TValue}"/> per row (column name to value), shaped into <see cref="CanvasBlock"/> for <see cref="CanvasPage"/>.
/// INVARIANT: pure, no I/O, so a fake row set exercises it exactly like a real query result.
/// WHY: Table/Matrix and Kpi values share one money formatter (MoneyText); a labels-only FormatLabel never touches measure values.
/// SEE: docs/decisions/canvas-library.md</summary>
public static class CanvasResultShaper
{
    /// <summary>kpi: one row, one label/value pair per measure column. <paramref name="planRows"/>/<paramref name="totalRows"/>
    /// are null unless PlanMeasure / Total* are set; CanvasRecipeRenderer runs those extra queries only then (flat and breakdown alike).</summary>
    public static CanvasBlock ShapeKpi(
        CanvasRecipeBlock recipeBlock, List<Dictionary<string, object?>> rows,
        List<Dictionary<string, object?>>? planRows = null,
        List<Dictionary<string, object?>>? totalRows = null,
        IReadOnlyList<(string Label, double Value)>? sparklinePoints = null,
        IReadOnlyDictionary<string, IReadOnlyList<(string Label, double Value)>>? sparklinesByMeasure = null)
    {
        var scale = recipeBlock.Query!.ValueScale;
        var valueType = recipeBlock.Query!.ValueType;
        var measures = recipeBlock.Query!.Measures is { Count: > 0 } m ? m : new[] { recipeBlock.Query!.Measure };
        var row = rows.Count > 0 ? rows[0] : new Dictionary<string, object?>();
        // INVARIANT: a single-measure Kpi shows the block's own Label when set (`label` is the visible KPI name), else the humanized column name.
        // A multi-measure strip keeps one humanized label per measure.
        var kpiLabel = measures.Count == 1 && !string.IsNullOrWhiteSpace(recipeBlock.Label) ? recipeBlock.Label : null;
        var values = measures.Select(name => new CanvasKpiLine(
            kpiLabel ?? Humanize(name),
            FormatKpiValue(row.GetValueOrDefault(name), scale, valueType),
            sparklinesByMeasure?.GetValueOrDefault(name))).ToList();

        // "% to plan" only makes sense against ONE actual value — a multi-measure strip has
        // no single "the value" to compare, so PrimaryValue stays null and the subtitle
        // simply doesn't render (CanvasPage's own call, not this shaper's).
        double? primaryValue = measures.Count == 1 ? ToDouble(row.GetValueOrDefault(measures[0])) * scale : null;
        double? planValue = planRows is { Count: > 0 } ? ToDouble(planRows[0].GetValueOrDefault("Value")) * scale : null;
        var (totalCount, totalValue) = ExtractTotal(recipeBlock.Query, totalRows, scale);
        // Judged on the unscaled value: a rule's limits are in the measure's own units, not the display scale.
        var status = CanvasKpiJudge.Apply(recipeBlock.Id, recipeBlock.Format?.ThresholdRule,
            measures.Count == 1 && row.GetValueOrDefault(measures[0]) is { } raw && !(raw is string s0 && s0.Length == 0) ? ToDouble(raw) : null);

        return new CanvasBlock(recipeBlock.Id, CanvasBlockType.Kpi, Title: recipeBlock.Title, Subtitle: recipeBlock.Subtitle, KpiValues: values,
            KpiValueType: recipeBlock.Query.ValueType, PrimaryValue: primaryValue, PlanValue: planValue, PlanLabel: ResolvePlanLabel(recipeBlock.Query),
            TotalCount: totalCount, TotalValue: totalValue, TotalLabel: recipeBlock.Query.TotalLabel,
            Caption: recipeBlock.Caption, RenderAs: recipeBlock.Query.RenderAs, SparklinePoints: sparklinePoints,
            KpiStatus: status?.Status, KpiStatusText: status?.Text);
    }

    /// <summary>The Plan row/subtitle's display label — the recipe's own PlanLabel when
    /// set, else a humanized PlanMeasure column name (same "NetRevenue" -&gt;
    /// "Net Revenue" treatment every other measure label gets), never the raw column
    /// name verbatim. Null when PlanMeasure itself is null (no Plan requested at all).</summary>
    private static string? ResolvePlanLabel(CanvasLeafQuery query) =>
        query.PlanMeasure is null ? null : query.PlanLabel ?? Humanize(query.PlanMeasure);

    /// <summary>The Total row's (Count, Value) pair. Each half is null unless the recipe
    /// actually named a column for it (TotalCountColumn/TotalValueMeasure) — CanvasSqlQueryBuilder.
    /// BuildTotal returns a literal 0 for whichever half wasn't requested, so reading the
    /// row alone can't tell "not requested" from "requested and genuinely zero"; checking
    /// the query's own fields is the only reliable signal.</summary>
    private static (double? Count, double? Value) ExtractTotal(CanvasLeafQuery query, List<Dictionary<string, object?>>? totalRows, double scale)
    {
        if (totalRows is not { Count: > 0 }) return (null, null);
        var r = totalRows[0];
        // Count is a row count, never a dollar figure — scale applies to Value only.
        double? count = query.TotalCountColumn is not null ? ToDouble(r.GetValueOrDefault("Cnt")) : null;
        double? value = query.TotalValueMeasure is not null ? ToDouble(r.GetValueOrDefault("Value")) * scale : null;
        return (count, value);
    }

    /// <summary>Turns a raw PascalCase/camelCase/snake_case column name into a spaced,
    /// human-readable label — "NetRevenue" -> "Net Revenue", "net_revenue" ->
    /// "Net revenue" — for kpi-strip tiles, which otherwise show the bare column name
    /// verbatim (a named v1 gap). Purely cosmetic: never changes which column is read or
    /// what value is shown, only the label beside it.</summary>
    private static string Humanize(string columnName)
    {
        if (string.IsNullOrEmpty(columnName)) return columnName;
        var spaced = System.Text.RegularExpressions.Regex.Replace(
            columnName.Replace('_', ' '), @"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", " ");
        var words = spaced.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return columnName;
        return words[0][..1].ToUpperInvariant() + words[0][1..] + (words.Length > 1 ? " " + string.Join(' ', words.Skip(1)) : "");
    }

    /// <summary>line/bar: one (label, numeric value) point per row.</summary>
    public static CanvasBlock ShapeSeries(CanvasRecipeBlock recipeBlock, List<Dictionary<string, object?>> rows)
    {
        var dimCol = recipeBlock.Query!.Dimension!;
        var points = rows.Select(r => (
            Label: FormatLabel(r.GetValueOrDefault(dimCol)),
            Value: ToDouble(r.GetValueOrDefault("Value")))).ToList();

        var type = recipeBlock.Type == CanvasRecipeBlockType.Line ? CanvasBlockType.Line : CanvasBlockType.Bar;
        // NEVER: draw shares of a whole (pie, donut, treemap) from rows a limit may have cut: the shares and the total would be of the rows kept, and read as the whole.
        // It is drawn as a bar with a render note instead. Fewer rows than the limit means nothing was cut.
        var renderAs = recipeBlock.Query!.RenderAs;
        if (renderAs is "pie" or "donut" or "treemap" && recipeBlock.Query.Limit is { } limit && points.Count >= limit)
        {
            CanvasRenderNotes.Fallback(recipeBlock.Id, renderAs, "bar", $"the limit of {limit} may have cut rows, so the shares would not be shares of the whole; remove the limit to draw a {renderAs}");
            renderAs = null;
        }
        return new CanvasBlock(recipeBlock.Id, type, Title: recipeBlock.Title, Subtitle: recipeBlock.Subtitle, Points: points,
            RenderAs: renderAs, Caption: recipeBlock.Caption,
            Highlights: recipeBlock.Highlights?.Select(h => (h.Label, h.Color)).ToList());
    }

    /// <summary>Line or Table with <see cref="CanvasLeafQuery.SeriesMeasures"/>: one (dimension, Value) row set per measure, aligned on the dimension label.
    /// Buckets keep the order of the first measure's rows. When a later measure returns a bucket the first did not and the query sorts by the dimension, all buckets are put in that dimension order.
    /// INVARIANT: a NULL or blank Value, or a bucket a measure did not return, is null (Line) or an empty cell (Table); never zero.</summary>
    public static CanvasBlock ShapeSeriesMeasures(CanvasRecipeBlock recipeBlock, IReadOnlyList<(CanvasSeriesMeasure Measure, List<Dictionary<string, object?>> Rows)> results)
    {
        var query = recipeBlock.Query!;
        var dimCol = query.Dimension!;
        var categories = new List<string>();
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        var raw = new List<Dictionary<int, object?>>();
        var groupValues = new List<object?>();
        var addedLate = false;
        foreach (var (_, rows) in results)
        {
            var byBucket = new Dictionary<int, object?>();
            foreach (var r in rows)
            {
                var label = FormatLabel(r.GetValueOrDefault(dimCol));
                if (!index.TryGetValue(label, out var at))
                {
                    at = categories.Count; index[label] = at; categories.Add(label); groupValues.Add(r.GetValueOrDefault(dimCol));
                    if (raw.Count > 0) addedLate = true;
                }
                byBucket[at] = r.GetValueOrDefault("Value");
            }
            raw.Add(byBucket);
        }
        // WHY: first-seen order puts a bucket only a later measure returned after the last one, so a line would run out of time order.
        if (addedLate && query.Sort is null)
        {
            var order = OrderByDimension(categories, groupValues, string.Equals(query.SortDir, "Descending", StringComparison.OrdinalIgnoreCase));
            var newAt = new int[order.Length];
            for (var n = 0; n < order.Length; n++) newAt[order[n]] = n;
            categories = order.Select(o => categories[o]).ToList();
            raw = raw.Select(b => b.ToDictionary(kv => newAt[kv.Key], kv => kv.Value)).ToList();
        }

        string LabelOf(CanvasSeriesMeasure m) => m.Label is { Length: > 0 } l ? l : Humanize(m.Measure);

        if (recipeBlock.Type == CanvasRecipeBlockType.Line)
        {
            var lines = results.Select((res, i) => new CanvasLineSeries(LabelOf(res.Measure), res.Measure.Style,
                Enumerable.Range(0, categories.Count).Select(c => ToNullableDouble(raw[i].GetValueOrDefault(c))).ToList())).ToList();
            return new CanvasBlock(recipeBlock.Id, CanvasBlockType.Line, Title: recipeBlock.Title, Subtitle: recipeBlock.Subtitle,
                Categories: categories, LineSeries: lines, ForecastFrom: query.ForecastFrom, RenderAs: query.RenderAs, Caption: recipeBlock.Caption);
        }

        var columns = new List<string> { Humanize(dimCol) };
        columns.AddRange(results.Select(res => LabelOf(res.Measure)));
        var tableRows = Enumerable.Range(0, categories.Count).Select(c =>
        {
            var cells = new List<string> { categories[c] };
            cells.AddRange(raw.Select(byBucket => ToNullableDouble(byBucket.GetValueOrDefault(c)) is null ? "" : FormatTableValue(byBucket.GetValueOrDefault(c), query.ValueType)));
            return (IReadOnlyList<string>)cells;
        }).ToList();
        return new CanvasBlock(recipeBlock.Id, CanvasBlockType.Table, Title: recipeBlock.Title, TableColumns: columns, TableRows: tableRows,
            ValueColumnIndex: recipeBlock.Format?.ThresholdColumnIndex ?? 1, Thresholds: recipeBlock.Format?.Thresholds, RenderAs: "table", Caption: recipeBlock.Caption);
    }

    /// <summary>Bucket positions in dimension order: numbers, else dates, else text; a value of another kind keeps the whole set in its given order.</summary>
    internal static int[] OrderByDimension(IReadOnlyList<string> labels, IReadOnlyList<object?> values, bool descending)
    {
        var idx = Enumerable.Range(0, labels.Count).ToArray();
        var nums = values.Select(v => v is string s0 && s0.Length > 1 && s0[0] == '0' && char.IsDigit(s0[1]) ? null : ToNullableDouble(v)).ToList();
        IComparable[] keys;
        if (nums.All(n => n is not null)) keys = nums.Select(n => (IComparable)n!.Value).ToArray();
        else
        {
            var dates = values.Select(v => v switch
            {
                DateTime d => (DateTime?)d,
                DateTimeOffset o => o.UtcDateTime,
                string s when DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var p) => p,
                _ => null,
            }).ToList();
            keys = dates.All(d => d is not null) ? dates.Select(d => (IComparable)d!.Value).ToArray() : labels.Select(l => (IComparable)l).ToArray();
        }
        var sorted = idx.OrderBy(i => keys[i], descending ? Comparer<IComparable>.Create((a, b) => StringOrdinal(b, a)) : Comparer<IComparable>.Create(StringOrdinal)).ThenBy(i => i).ToArray();
        return sorted;
    }

    private static int StringOrdinal(IComparable a, IComparable b) => a is string x && b is string y ? string.CompareOrdinal(x, y) : a.CompareTo(b);

    /// <summary>A measure value that may be missing: null, blank or not a number is null. <see cref="ToDouble"/> reads those as 0, which a multi-measure line must not.</summary>
    public static double? ToNullableDouble(object? v) => v switch
    {
        null => null,
        double d => double.IsFinite(d) ? d : null,
        decimal m => (double)m,
        float f => float.IsFinite(f) ? f : null,
        int i => i,
        long l => l,
        string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) && double.IsFinite(parsed) => parsed,
        _ => null,
    };

    /// <summary>stacked/combo bar: pivots (dimension, series, value) rows into one value array
    /// per series, aligned to the dimension's own row order (already sorted server-side by the
    /// query itself — see CanvasSqlQueryBuilder.BuildStackedSeries). A (dimension, series) pair
    /// with no matching row (a category with zero of that series) gets 0, not a missing entry -
    /// every series array is always exactly as long as Categories.</summary>
    public static CanvasBlock ShapeStackedBar(
        CanvasRecipeBlock recipeBlock, List<Dictionary<string, object?>> seriesRows,
        List<Dictionary<string, object?>>? overlayRows, List<Dictionary<string, object?>>? overlay2Rows = null)
    {
        var dimCol = recipeBlock.Query!.Dimension!;
        var seriesCol = recipeBlock.Query!.SeriesDimension!;

        // INVARIANT: the pivot is keyed by the RAW group value (as returned), never by its display label: labels are formatted only after the pivot.
        // WHY: FormatLabel turns numeric-looking text into 0.# form, so identifiers 00123 and 123 became one category and their figures were summed.
        var categoryKeys = new List<string>();
        foreach (var r in seriesRows)
        {
            var key = RawKey(r.GetValueOrDefault(dimCol));
            if (!categoryKeys.Contains(key, StringComparer.Ordinal)) categoryKeys.Add(key);
        }

        var seriesKeys = new List<string>();
        foreach (var r in seriesRows)
        {
            var key = RawKey(r.GetValueOrDefault(seriesCol));
            if (!seriesKeys.Contains(key, StringComparer.Ordinal)) seriesKeys.Add(key);
        }
        seriesKeys = OrderSeriesForStacking(seriesKeys);

        var lookup = seriesRows.ToDictionaryTolerant(
            r => (RawKey(r.GetValueOrDefault(dimCol)), RawKey(r.GetValueOrDefault(seriesCol))),
            r => ToDouble(r.GetValueOrDefault("Value")));

        var categories = categoryKeys.Select(k => FormatLabel(k)).ToList();
        var stackedSeries = seriesKeys.Select(key => (
            SeriesName: FormatLabel(key),
            Values: (IReadOnlyList<double>)categoryKeys.Select(cat => lookup.GetValueOrDefault((cat, key), 0)).ToList()
        )).ToList();

        IReadOnlyList<double>? overlayLine = null;
        if (overlayRows is not null)
        {
            var overlayLookup = overlayRows.ToDictionaryTolerant(
                r => RawKey(r.GetValueOrDefault(dimCol)),
                r => ToDouble(r.GetValueOrDefault("Value")));
            overlayLine = categoryKeys.Select(cat => overlayLookup.GetValueOrDefault(cat, 0)).ToList();
        }

        IReadOnlyList<double>? overlay2Line = null;
        if (overlay2Rows is not null)
        {
            var overlay2Lookup = overlay2Rows.ToDictionaryTolerant(
                r => RawKey(r.GetValueOrDefault(dimCol)),
                r => ToDouble(r.GetValueOrDefault("Value")));
            overlay2Line = categoryKeys.Select(cat => overlay2Lookup.GetValueOrDefault(cat, 0)).ToList();
        }

        return new CanvasBlock(recipeBlock.Id, CanvasBlockType.Bar, Title: recipeBlock.Title, Subtitle: recipeBlock.Subtitle,
            Categories: categories, StackedSeries: stackedSeries, OverlayLine: overlayLine, Caption: recipeBlock.Caption,
            OverlayLabel: recipeBlock.Query.OverlayMeasure,
            Overlay2Line: overlay2Line, Overlay2Label: recipeBlock.Query.Overlay2Measure,
            RenderAs: recipeBlock.Query.RenderAs);
    }

    /// <summary>SeriesSources: shapes the (Dim, Series, Value) rows
    /// <see cref="CanvasSqlQueryBuilder.BuildUnionSeries"/> produces into the SAME
    /// Categories/StackedSeries shape <see cref="ShapeStackedBar"/> produces — every
    /// downstream renderer (stacked bar, heatCells) needs zero changes to draw either
    /// one. Unlike ShapeStackedBar's series ORDER (discovered-in-rows, then RAG-sorted —
    /// meaningless here, these aren't RAG categories), series order here is the order
    /// the recipe author DECLARED sources in — and every declared source appears even if
    /// it had zero matching rows for the period, as an all-zero series, never silently
    /// dropped (a source with no data for this window is itself a real fact worth
    /// showing, not an absence to hide).</summary>
    /// <paramref name="overlayRows"/>/<paramref name="overlay2Rows"/> come from the SAME
    /// <see cref="CanvasSqlQueryBuilder.BuildOverlay"/>/<see cref="CanvasSqlQueryBuilder.BuildOverlay2"/>
    /// an ordinary Bar leaf already uses — one or two independent extra queries against
    /// the leaf's own recipe/block-level table (SeriesSources' <see cref="CanvasSeriesSource.Table"/>
    /// only names where each STACKED SEGMENT's data comes from; an overlay line is a
    /// single trend/target figure, not per-source, so it has nowhere else to come from).
    /// Matched onto categories by Dim, same lookup-by-bucket approach as <see cref="ShapeStackedBar"/>'s
    /// own overlay handling, so a source with no row for a given bucket doesn't misalign
    /// the line against the bars.</summary>
    public static CanvasBlock ShapeSeriesSources(CanvasRecipeBlock recipeBlock, List<Dictionary<string, object?>> rows,
        List<Dictionary<string, object?>>? overlayRows = null, List<Dictionary<string, object?>>? overlay2Rows = null)
    {
        var categories = new List<string>();
        foreach (var r in rows)
        {
            var label = FormatLabel(r.GetValueOrDefault("Dim"));
            if (!categories.Contains(label)) categories.Add(label);
        }

        var lookup = rows.ToDictionaryTolerant(
            r => (FormatLabel(r.GetValueOrDefault("Dim")), RawKey(r.GetValueOrDefault("Series"))),
            r => ToDouble(r.GetValueOrDefault("Value")));

        var stackedSeries = recipeBlock.Query!.SeriesSources!.Select(src => (
            SeriesName: src.SeriesLabel,
            Values: (IReadOnlyList<double>)categories.Select(cat => lookup.GetValueOrDefault((cat, src.SeriesLabel), 0)).ToList()
        )).ToList();

        var dimCol = recipeBlock.Query.Dimension!;

        IReadOnlyList<double>? overlayLine = null;
        if (overlayRows is not null)
        {
            var overlayLookup = overlayRows.ToDictionaryTolerant(
                r => FormatLabel(r.GetValueOrDefault(dimCol)),
                r => ToDouble(r.GetValueOrDefault("Value")));
            overlayLine = categories.Select(cat => overlayLookup.GetValueOrDefault(cat, 0)).ToList();
        }

        IReadOnlyList<double>? overlay2Line = null;
        if (overlay2Rows is not null)
        {
            var overlay2Lookup = overlay2Rows.ToDictionaryTolerant(
                r => FormatLabel(r.GetValueOrDefault(dimCol)),
                r => ToDouble(r.GetValueOrDefault("Value")));
            overlay2Line = categories.Select(cat => overlay2Lookup.GetValueOrDefault(cat, 0)).ToList();
        }

        return new CanvasBlock(recipeBlock.Id, CanvasBlockType.Bar, Title: recipeBlock.Title, Subtitle: recipeBlock.Subtitle,
            Categories: categories, StackedSeries: stackedSeries, Caption: recipeBlock.Caption,
            OverlayLine: overlayLine, OverlayLabel: recipeBlock.Query.OverlayMeasure,
            Overlay2Line: overlay2Line, Overlay2Label: recipeBlock.Query.Overlay2Measure,
            RenderAs: recipeBlock.Query.RenderAs);
    }

    /// <summary>kpi breakdown: pivots (category, count, value) rows into ordered rows, using <see cref="OrderSeriesForStacking"/>'s
    /// RAG ordering so a breakdown card and a stacked bar agree on order, plus optional Plan/Total comparison figures (as in ShapeKpi).</summary>
    public static CanvasBlock ShapeKpiBreakdown(
        CanvasRecipeBlock recipeBlock, List<Dictionary<string, object?>> breakdownRows,
        List<Dictionary<string, object?>>? planRows, List<Dictionary<string, object?>>? totalRows = null,
        IReadOnlyDictionary<string, IReadOnlyList<(string Label, double Value)>>? sparklinesByCategory = null)
    {
        var scale = recipeBlock.Query!.ValueScale;
        var dimCol = recipeBlock.Query!.BreakdownDimension!;
        var names = breakdownRows.Select(r => RawKey(r.GetValueOrDefault(dimCol))).Distinct(StringComparer.Ordinal).ToList();
        var ordered = OrderSeriesForStacking(names);   // keeps each name's own spelling, so the lookup below finds it

        var lookup = breakdownRows.ToDictionaryTolerant(r => RawKey(r.GetValueOrDefault(dimCol)), r => r);
        var colorOverrides = recipeBlock.Format?.CategoryColors;
        var rows = ordered.Select(rawName =>
        {
            var name = FormatLabel(rawName);
            var r = lookup[rawName];
            var color = colorOverrides is not null && colorOverrides.TryGetValue(name, out var token)
                ? ResolveColorToken(token)
                : StackedComboChart.ColorForCategory(name);
            // Count is a row count (accounts/months/whatever), never a dollar figure —
            // scale applies to Value only. See CanvasLeafQuery.ValueScale.
            var sparkline = sparklinesByCategory?.GetValueOrDefault(name);
            return new CanvasKpiBreakdownRow(name, ToDouble(r.GetValueOrDefault("Cnt")), ToDouble(r.GetValueOrDefault("Value")) * scale, color, sparkline);
        }).ToList();

        double? planValue = planRows is { Count: > 0 } ? ToDouble(planRows[0].GetValueOrDefault("Value")) * scale : null;
        var (totalCount, totalValue) = ExtractTotal(recipeBlock.Query, totalRows, scale);

        return new CanvasBlock(recipeBlock.Id, CanvasBlockType.Kpi, Title: recipeBlock.Title,
            KpiBreakdownRows: rows, KpiValueType: recipeBlock.Query.ValueType, PlanValue: planValue, PlanLabel: ResolvePlanLabel(recipeBlock.Query),
            TotalCount: totalCount, TotalValue: totalValue, TotalLabel: recipeBlock.Query.TotalLabel,
            Caption: recipeBlock.Caption, RenderAs: recipeBlock.Query.RenderAs);
    }

    /// <summary>Turns a CanvasLeafFormat.CategoryColors token into a CSS color value — a
    /// known semantic name maps to this app's own good/warn/danger/neutral tokens (same
    /// ones StackedComboChart's own RAG mapping uses), anything else is treated as a
    /// literal CSS color (e.g. a hex code) and passed through unchanged.</summary>
    private static string ResolveColorToken(string token) => token.Trim().ToLowerInvariant() switch
    {
        "good" or "green" => "var(--good)",
        "warn" or "yellow" or "amber" => "var(--warn)",
        "danger" or "red" => "var(--danger)",
        "neutral" or "gray" or "grey" => "var(--faint)",
        _ => CanvasCss.SafeCssColor(token),   // a literal CSS colour, or neutral when it is not one (R2)
    };

    // WHY: the SQL ORDER BY sorts a series column alphabetically (Green, Red, Yellow), stacking red BELOW yellow, backwards from RAG convention.
    // Known status vocabulary: RAG plus the Net-New Black report's extension. INVARIANT: a series not listed keeps first-seen order, appended after the known ones.
    private static readonly string[] KnownStackOrder = { "Green", "Yellow", "Red", "Unknown", "Black" };

    private static List<string> OrderSeriesForStacking(List<string> discovered)
    {
        // INVARIANT: returns the DISCOVERED spelling of each name ("green"), never the KnownStackOrder spelling ("Green"): callers look the name up in a dictionary keyed by the discovered one.
        var known = KnownStackOrder.SelectMany(k => discovered.Where(d => string.Equals(d, k, StringComparison.OrdinalIgnoreCase))).ToList();
        var rest = discovered.Where(n => !known.Contains(n, StringComparer.Ordinal)).ToList();
        return known.Concat(rest).ToList();
    }

    /// <summary>table/matrix: dimension + Value columns, with the leaf's thresholds (if any).</summary>
    public static CanvasBlock ShapeTable(CanvasRecipeBlock recipeBlock, List<Dictionary<string, object?>> rows)
    {
        var dimCol = recipeBlock.Query!.Dimension!;
        var columns = new[] { dimCol, "Value" };
        var valueType = recipeBlock.Query.ValueType;
        var tableRows = rows.Select(r => (IReadOnlyList<string>)new[]
        {
            FormatLabel(r.GetValueOrDefault(dimCol)),
            FormatTableValue(r.GetValueOrDefault("Value"), valueType),
        }).ToList();

        return new CanvasBlock(recipeBlock.Id,
            recipeBlock.Type == CanvasRecipeBlockType.Matrix ? CanvasBlockType.Matrix : CanvasBlockType.Table,
            Title: recipeBlock.Title,
            TableColumns: columns,
            TableRows: tableRows,
            ValueColumnIndex: recipeBlock.Format?.ThresholdColumnIndex ?? 1,
            Thresholds: recipeBlock.Format?.Thresholds,
            RenderAs: recipeBlock.Query.RenderAs, Caption: recipeBlock.Caption);
    }

    /// <summary>Table/Matrix Value column only. Base case (valueType null/"count"): FormatValue with thousands separators, so it reads like the Kpi cards above it.
    /// valueType=="money" applies the SAME $/K/M scaling the Kpi paths use, so one figure never looks two ways.
    /// NEVER: apply it to the dimension/label column (plain FormatValue); a label is text even when it parses as a number.</summary>
    private static string FormatTableValue(object? v, string? valueType = null)
    {
        double? n = v switch
        {
            double d => d,
            decimal m => (double)m,
            float f => f,
            string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null,
        };
        if (n is not { } value) return v is null ? "" : Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";

        if (valueType == "money")
        {
            return MoneyText(value);
        }
        return value.ToString("#,0.#", CultureInfo.InvariantCulture);
    }

    /// <summary>rankedCards: (Dimension, Value) rows ranked descending, each drawn as a
    /// proportional bar (widest row = 100%) plus its formatted value and an optional
    /// per-row sparkline. Same ValueType-aware formatting Table/Matrix already use
    /// (FormatTableValue), so a dollar ranking reads "$1.35M" not "1348557.6".
    /// <paramref name="segmentsByLabel"/> (see CanvasLeafQuery.SegmentSources) splits
    /// each row's bar into the primary segment plus one more per entry, each looked up
    /// by that row's own label — a source with no matching label contributes 0, not a
    /// dropped row. <paramref name="marginNumeratorByLabel"/> (see
    /// CanvasLeafQuery.MarginMeasure) adds a colored margin-% column, divided by either
    /// the row's primary value alone or its full (primary + every segment) total per
    /// <see cref="CanvasLeafQuery.MarginDenominator"/>.</summary>
    public static CanvasBlock ShapeRankedCards(
        CanvasRecipeBlock recipeBlock, List<Dictionary<string, object?>> rows,
        IReadOnlyDictionary<string, IReadOnlyList<(string Label, double Value)>>? sparklinesByLabel,
        IReadOnlyList<(string SeriesLabel, IReadOnlyDictionary<string, double> ByLabel)>? segmentsByLabel = null,
        IReadOnlyDictionary<string, double>? marginNumeratorByLabel = null)
    {
        var dimCol = recipeBlock.Query!.Dimension!;
        var valueType = recipeBlock.Query.ValueType;
        var marginDenominator = recipeBlock.Query.MarginDenominator;
        var parsed = rows.Select(r => (
            Label: FormatLabel(r.GetValueOrDefault(dimCol)),
            Value: ToDouble(r.GetValueOrDefault("Value")))).OrderByDescending(p => p.Value).ToList();

        // A row's own segments (primary + each SegmentSources entry, in order) — needed
        // for both the stacked-bar split and the "total" margin denominator.
        // WHY: the primary value is the row's own, not looked up by label: two rows can share a label ("(blank)").
        List<(string Label, double Value)> SegmentsFor(string label, double primary) =>
            new[] { ("Primary", primary) }
                .Concat((segmentsByLabel ?? Array.Empty<(string, IReadOnlyDictionary<string, double>)>())
                    .Select(s => (s.SeriesLabel, s.ByLabel.GetValueOrDefault(label))))
                .ToList();

        var perRow = parsed.Select(p => (Row: p, Segments: SegmentsFor(p.Label, p.Value))).ToList();
        var maxTotal = perRow.Count > 0 ? perRow.Max(x => Math.Abs(x.Segments.Sum(s => s.Value))) : 0;

        var cardRows = perRow.Select(x =>
        {
            var p = x.Row;
            var rowSegments = x.Segments;
            var total = rowSegments.Sum(s => s.Value);
            var barPct = maxTotal > 0 ? Math.Abs(total) / maxTotal * 100 : 0;
            var segmentPcts = total != 0
                ? rowSegments.Select(s => (s.Label, Pct: Math.Abs(s.Value) / Math.Abs(total) * 100)).ToList()
                : rowSegments.Select(s => (s.Label, Pct: 0.0)).ToList();

            double? marginPct = null;
            if (marginNumeratorByLabel is not null)
            {
                var numerator = marginNumeratorByLabel.GetValueOrDefault(p.Label);
                var denominator = string.Equals(marginDenominator, "primary", StringComparison.OrdinalIgnoreCase)
                    ? p.Value : total;
                marginPct = denominator != 0 ? numerator / denominator * 100 : null;
            }

            return new CanvasRankedCardRow(
                p.Label,
                FormatTableValue(total, valueType),
                barPct,
                sparklinesByLabel?.GetValueOrDefault(p.Label),
                segmentsByLabel is { Count: > 0 } ? segmentPcts.Select(s => (s.Label, s.Pct)).ToList() : null,
                marginPct);
        }).ToList();

        return new CanvasBlock(recipeBlock.Id, CanvasBlockType.Table, Title: recipeBlock.Title,
            RankedCardRows: cardRows, RenderAs: recipeBlock.Query.RenderAs, Caption: recipeBlock.Caption);
    }

    /// <summary>A dimension/series LABEL: <see cref="FormatValue"/>, except an empty or NULL value shows as "(blank)" instead of an unnamed bucket.
    /// INVARIANT: labels only, never measure values.</summary>
    internal static string FormatLabel(object? v)
    {
        // An identifier with leading zeros (00123) is text that happens to look numeric: it keeps its form, so it never reads as 123.
        if (v is string raw && raw.Length > 1 && raw[0] == '0' && char.IsDigit(raw[1]) && raw.All(char.IsDigit)) return raw;
        var s = FormatValue(v);
        return string.IsNullOrWhiteSpace(s) ? "(blank)" : s;
    }

    /// <summary>Collapses a (Dimension, Value)-shaped row set (BuildTable's own output
    /// shape) into a plain label→value lookup — the shared helper rankedCards' segment
    /// sources and margin numerator both need, since each is just one more single-column
    /// aggregate matched back to the primary rows by label.</summary>
    public static IReadOnlyDictionary<string, double> MapDimensionToValue(List<Dictionary<string, object?>> rows, string dimCol) =>
        rows.ToDictionaryTolerant(r => FormatLabel(r.GetValueOrDefault(dimCol)), r => ToDouble(r.GetValueOrDefault("Value")));

    /// <summary>The group value exactly as returned, the key a pivot is built on (labels are formatted from it afterwards).</summary>
    internal static string RawKey(object? v) => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";

    internal static double ToDouble(object? v) => v switch
    {
        null => 0,
        double d => d,
        decimal m => (double)m,
        float f => f,
        int i => i,
        long l => l,
        string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) => parsed,
        _ => 0,
    };

    // Real query results arrive here as strings (FabricSqlConnector.ExecuteQueryAsync
    // returns every cell via GetValue(i).ToString()) — the double/decimal/float branches
    // below only ever fire for a fake row set built directly in a unit test. Without the
    // string branch, a live decimal column (e.g. "840.700000") would render unrounded and
    // untrimmed instead of matching what the double/decimal branches produce, and no test
    // using raw numeric types would ever catch it.
    // WHY: "3E4" or "2E10" is a code typed by a person; a numeric column never prints an exponent without a sign (it prints 1E+20).
    private static bool LooksLikeCode(string s) => System.Text.RegularExpressions.Regex.IsMatch(s, @"^[+-]?\d+[eE]\d+$");

    internal static string FormatValue(object? v) => v switch
    {
        null => "",
        double d => d.ToString("0.#", CultureInfo.InvariantCulture),
        decimal m => m.ToString("0.#", CultureInfo.InvariantCulture),
        float f => f.ToString("0.#", CultureInfo.InvariantCulture),
        // WHY: a double keeps about 15 digits, so a long identifier read as a number would merge with its neighbors.
        string s when !(s.Length > 15 && s.TrimStart('-').All(char.IsDigit)) && !LooksLikeCode(s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) && double.IsFinite(parsed)
            => parsed.ToString("0.#", CultureInfo.InvariantCulture),
        _ => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "",
    };

    /// <summary>Same as <see cref="FormatValue"/>, but applies CanvasLeafQuery.ValueScale
    /// first — scale 1 (the default) makes this byte-identical to FormatValue for every
    /// leaf that never set it. A non-numeric value (null, unparseable string) can't be
    /// scaled, so it falls through to FormatValue unchanged rather than silently becoming
    /// "0".</summary>
    private static string FormatScaledValue(object? v, double scale)
    {
        if (scale == 1) return FormatValue(v);
        double? n = v switch
        {
            double d => d,
            decimal m => (double)m,
            float f => f,
            int i => i,
            long l => l,
            string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null,
        };
        return n is { } value ? (value * scale).ToString("0.#", CultureInfo.InvariantCulture) : FormatValue(v);
    }

    /// <summary>Flat-Kpi value formatting per CanvasLeafQuery.ValueType — "money" ($/K/M,
    /// same scaling FormatMoney already gives Plan/Total/breakdown rows elsewhere in this
    /// product), "count" (thousands-separated integer, no $), or null/anything else (the
    /// original FormatScaledValue behavior, unchanged, so an existing recipe that never
    /// set ValueType keeps rendering exactly as it did before this field existed).
    /// Small deliberate duplication of FormatMoney's own $/K/M thresholds rather than a
    /// cross-file dependency on CanvasPage's private copy — same posture CanvasCharts.cs
    /// already takes with its own six FormatValue copies.</summary>
    private static string FormatKpiValue(object? v, double scale, string? valueType)
    {
        if (valueType is not ("money" or "count")) return FormatScaledValue(v, scale);

        double? n = v switch
        {
            double d => d,
            decimal m => (double)m,
            float f => f,
            int i => i,
            long l => l,
            string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null,
        };
        if (n is not { } value) return FormatValue(v);
        value *= scale;

        if (valueType == "count")
            return value.ToString("#,0", CultureInfo.InvariantCulture);

        return MoneyText(value);
    }

    /// <summary>"$1.35M" / "$5.5K" / "$12" with the sign BEFORE the currency symbol ("-$5.5K", NEVER "$-5.5K").
    /// INVARIANT: one copy; the table and KPI value formatters share it.</summary>
    public static string MoneyText(double value)
    {
        var abs = Math.Abs(value);
        var sign = value < 0 && Math.Round(abs, 1) != 0 ? "-" : "";
        return abs >= 999_950 ? FormattableString.Invariant($"{sign}${abs / 1_000_000:0.00}M")
             : abs >= 1_000 ? FormattableString.Invariant($"{sign}${abs / 1_000:0.#}K")
             : FormattableString.Invariant($"{sign}${abs:0.#}");
    }
}
