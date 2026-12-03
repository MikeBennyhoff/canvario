using System.Globalization;
using System.Linq;
using static BPS.Canvario.CanvasHtml;

namespace BPS.Canvario;

/// <summary>Multi-block page layout for Canvas reports: resolved KPI values, chart points and rows into one HTML page.
/// INVARIANT: <see cref="CanvasBlock"/> carries CONCRETE results; the semantic recipe lives in <c>CanvasRecipe</c> and <c>CanvasRecipeRenderer</c> resolves one into the other,
/// so this half is testable with no warehouse, model or query. <see cref="RenderPage"/> is FULLY SELF-CONTAINED (own doctype/style).
/// NEVER: add admin-tool nav chrome; a report is a portable client-facing artifact whichever process rendered it.
/// SEE: docs/decisions/canvas-library.md</summary>
public enum CanvasBlockType { Row, Grid, Section, Kpi, Line, Bar, Table, Matrix, Text }

/// <summary>One line of a flat Kpi card (single value, or one line of a multi-measure
/// strip) — see <see cref="CanvasBlock.KpiValues"/>. A named record rather than a value
/// tuple on purpose: a plain tuple's positional literals break at every call site the
/// moment a field is added (found repeatedly shipping the sparkline slices — each new
/// optional field meant sed-fixing every test's tuple construction); a record's
/// constructor keyword args and `with` expressions don't have that problem, and adding
/// another optional field later costs nothing at existing call sites.</summary>
public sealed record CanvasKpiLine(
    string Label,
    string Value,
    /// <summary>Multi-measure strip only, when RenderAs=="sparkline" — see
    /// CanvasBlock.KpiValues. Null means no trend for this line.</summary>
    IReadOnlyList<(string Label, double Value)>? Sparkline = null);

/// <summary>One category row of a Kpi breakdown card — see
/// <see cref="CanvasBlock.KpiBreakdownRows"/>. Same "named record, not a value tuple"
/// reasoning as <see cref="CanvasKpiLine"/>.</summary>
public sealed record CanvasKpiBreakdownRow(
    string Label,
    /// <summary>A row count (accounts/months/whatever) — never a dollar figure, never scaled.</summary>
    double Count,
    /// <summary>The $ half of the row — already ValueScale-scaled.</summary>
    double Value,
    /// <summary>Already-resolved dot/segment color (see CanvasResultShaper.ShapeKpiBreakdown).</summary>
    string Color,
    /// <summary>Optional per-category trend — see CanvasBlock.KpiBreakdownRows.</summary>
    IReadOnlyList<(string Label, double Value)>? Sparkline = null);

/// <summary>One row of a rankedCards Table — see <see cref="CanvasBlock.RankedCardRows"/>.</summary>
public sealed record CanvasRankedCardRow(
    string Label,
    /// <summary>Already formatted per CanvasLeafQuery.ValueType (FormatTableValue) — a
    /// display string, not a raw number, same convention CanvasKpiLine.Value uses.</summary>
    string ValueText,
    /// <summary>This row's bar width as a % of the largest row's — 100 for the widest row,
    /// scaled down from there. Always non-negative (Math.Abs of the underlying value): a
    /// bar's LENGTH has no honest way to show a negative value's sign, same reasoning
    /// TreemapChart's own CanRender guardrail already applies to area.</summary>
    double BarPct,
    /// <summary>Optional per-row trend — see CanvasLeafQuery.SparklineDimension.</summary>
    IReadOnlyList<(string Label, double Value)>? Sparkline = null,
    /// <summary>Optional stacked-bar split — see CanvasLeafQuery.SegmentSources. Each
    /// entry's Pct is that segment's share of THIS row's own total (they sum to ~100 per
    /// row), not the cross-row BarPct above. Null means the ordinary single-fill bar,
    /// unchanged from before this field existed; "Primary" is always segment #0 when
    /// present.</summary>
    IReadOnlyList<(string Label, double Pct)>? Segments = null,
    /// <summary>Optional colored margin % — see CanvasLeafQuery.MarginMeasure. Null
    /// means no margin column (the ordinary rankedCards layout, unchanged from before
    /// this field existed); a 0/denominator-undefined row renders as null too, same
    /// "can't honestly compute it, so omit rather than show a misleading 0%" posture as
    /// every other guardrail in this file.</summary>
    double? MarginPct = null);

/// <summary>One row/tile: a rendered leaf's data, already resolved to concrete values.</summary>
public sealed record CanvasBlock(
    string Id,
    CanvasBlockType Type,
    /// <summary>row/grid/section only.</summary>
    IReadOnlyList<CanvasBlock>? Children = null,
    /// <summary>grid only: column count. Null = auto-fit.</summary>
    int? Columns = null,
    /// <summary>section only (a heading above its children); also shown as a KPI card's own label.</summary>
    string? Title = null,
    /// <summary>chart blocks only (Line/Bar) today: a short descriptive line under the
    /// title, shown on the left side of the chart card's header next to the legend — see
    /// RenderChart. Copied verbatim from CanvasRecipeBlock.Subtitle.</summary>
    string? Subtitle = null,
    /// <summary>kpi only: one or more label/value pairs stacked in ONE card — the "measure
    /// strip" shape. A KPI ROW of several cards is a Row/Grid block containing several
    /// Kpi blocks, not one Kpi block with many values. Each line's OPTIONAL trend
    /// (RenderAs=="sparkline", multi-measure strip only — a single-measure flat kpi keeps
    /// using the bigger <see cref="SparklinePoints"/> below the headline instead, see
    /// there) — added live so a strip of several measures can each carry their own inline
    /// trend, not just one shared value with no direction.</summary>
    IReadOnlyList<CanvasKpiLine>? KpiValues = null,
    /// <summary>line/bar only.</summary>
    IReadOnlyList<(string Label, double Value)>? Points = null,
    /// <summary>Bar/Kpi-breakdown/flat-Kpi only — see CanvasLeafQuery.RenderAs for the
    /// full rationale per data shape. Copied verbatim from the recipe leaf.</summary>
    string? RenderAs = "bar",
    /// <summary>Flat SINGLE-measure kpi only, when RenderAs=="sparkline": a trend series
    /// over the SAME Measure/Aggregate as the headline value, from a second query grouped
    /// by Dimension — see CanvasLeafQuery.RenderAs. Null means no sparkline requested, or
    /// the recipe's Dimension was unset — either way RenderKpiValues just shows the
    /// value(s) with no trend, same as before this field existed. A multi-measure strip
    /// (Measures set) uses per-line <see cref="KpiValues"/> sparklines instead, since
    /// there's no single "the" trend to show below several distinct measures.</summary>
    IReadOnlyList<(string Label, double Value)>? SparklinePoints = null,
    /// <summary>stacked/combo bar only (see <see cref="StackedSeries"/>/<see cref="OverlayLine"/>):
    /// the x-axis labels, in render order. Null for a plain Bar (which uses <see cref="Points"/>
    /// instead).</summary>
    IReadOnlyList<string>? Categories = null,
    /// <summary>stacked bar only: one entry per series (e.g. Green/Yellow/Red), each carrying a
    /// value per <see cref="Categories"/> index — segments stack in this list's order, bottom to
    /// top.</summary>
    IReadOnlyList<(string SeriesName, IReadOnlyList<double> Values)>? StackedSeries = null,
    /// <summary>combo bar only: a line drawn over the (stacked or plain) bars, one value per
    /// <see cref="Categories"/> index (e.g. Budget).</summary>
    IReadOnlyList<double>? OverlayLine = null,
    string? OverlayLabel = null,
    /// <summary>combo bar only: a SECOND overlay line on its own right-side axis, scaled
    /// 0-100% (e.g. a margin % line alongside a $ <see cref="OverlayLine"/> Budget
    /// line) — independent of <see cref="OverlayLine"/>, which stays on the bars' own $
    /// scale.</summary>
    IReadOnlyList<double>? Overlay2Line = null,
    string? Overlay2Label = null,
    /// <summary>table/matrix only.</summary>
    IReadOnlyList<string>? TableColumns = null,
    IReadOnlyList<IReadOnlyList<string>>? TableRows = null,
    int? ValueColumnIndex = null,
    IReadOnlyList<ThresholdTable.Threshold>? Thresholds = null,
    /// <summary>kpi breakdown only: one row per category (e.g. Green/Yellow/Red), each
    /// carrying a count, a $ value, an already-resolved dot/segment color (named RAG
    /// color, an explicit CanvasLeafFormat.CategoryColors override, or the categorical
    /// hash fallback — resolved once in CanvasResultShaper, not re-derived here), and an
    /// OPTIONAL per-category trend (null unless the recipe's Dimension names a time
    /// column — see CanvasLeafQuery.Dimension's breakdown-mode note) — an alternative to
    /// <see cref="KpiValues"/>'s flat label/value strip for a card that needs to show a
    /// per-category breakdown, each row optionally with its own sparkline alongside the
    /// existing proportional-bar summary (RenderAs=="proportionalBar") — independent
    /// toggles, combine freely.</summary>
    IReadOnlyList<CanvasKpiBreakdownRow>? KpiBreakdownRows = null,
    /// <summary>Breakdown kpi only: same CanvasLeafQuery.ValueType a flat kpi already uses
    /// ("money" | "count" | null=unchanged $ default) — RenderKpiBreakdown previously
    /// ran every row's Value (and the headline sum) through FormatMoney unconditionally,
    /// which mislabels a non-dollar measure (e.g. Units) with a "$" sign. Null keeps
    /// the original FormatMoney-always behavior so an existing recipe is unaffected.</summary>
    string? KpiValueType = null,
    /// <summary>Table leaf, RenderAs=="rankedCards" only — see CanvasLeafQuery's own doc
    /// comment on SparklineDimension for the full shape. Null/empty for an ordinary Table.</summary>
    IReadOnlyList<CanvasRankedCardRow>? RankedCardRows = null,
    /// <summary>kpi only (flat or breakdown): the raw actual value for a SINGLE-measure
    /// flat kpi (null for a multi-measure strip or a breakdown card) — used only to
    /// compute the "X% to plan" subtitle against <see cref="PlanValue"/>; the already-
    /// formatted display string in <see cref="KpiValues"/> is what's actually shown.</summary>
    double? PrimaryValue = null,
    /// <summary>kpi only (flat or breakdown): an optional single comparison figure shown as a bordered row under the value(s)/rows (e.g. total Plan/Budget ARR).</summary>
    double? PlanValue = null,
    string? PlanLabel = null,
    /// <summary>kpi only: a SECOND independent aggregate row distinct from Plan (e.g. "Total accounts: 143, $2.20M"); null Count/Value = no Total row.</summary>
    double? TotalCount = null,
    double? TotalValue = null,
    string? TotalLabel = null,
    /// <summary>data leaves (Kpi, Bar, Line, Table): short static note under the value(s)/rows; copied verbatim from CanvasRecipeBlock.Caption.</summary>
    string? Caption = null,
    /// <summary>text only: prose/caption content.</summary>
    string? Text = null,
    /// <summary>text only: turns Text into a real hyperlink — see
    /// CanvasRecipeBlock.Href's own doc comment. Null (default) means a plain paragraph,
    /// unchanged from before this field existed.</summary>
    string? Href = null,
    /// <summary>Flat Kpi only: ok / watch / bad against the tile's threshold rule (see CanvasKpiJudge), and the limits text. Null = no status.</summary>
    string? KpiStatus = null,
    string? KpiStatusText = null,
    /// <summary>Plain Bar and Line only: label to colour name (see <see cref="CanvasRecipeBlock.Highlights"/>).</summary>
    IReadOnlyList<(string Label, string Color)>? Highlights = null,
    /// <summary>Line with several measures only (see <see cref="CanvasLeafQuery.SeriesMeasures"/>): one entry per line, each with a value or null per <see cref="Categories"/> index.</summary>
    IReadOnlyList<CanvasLineSeries>? LineSeries = null,
    /// <summary>With <see cref="LineSeries"/>: the category where the forecast window starts (see <see cref="CanvasLeafQuery.ForecastFrom"/>). Null = no window.</summary>
    string? ForecastFrom = null)
{
    public bool IsContainer => Type is CanvasBlockType.Row or CanvasBlockType.Grid or CanvasBlockType.Section;
}

/// <summary>One line of a multi-measure Line block. INVARIANT: a null in <paramref name="Values"/> is a missing value and is never drawn as zero.</summary>
public sealed record CanvasLineSeries(string Label, string Style, IReadOnlyList<double?> Values);

public static class CanvasPage
{
    /// <summary>Render one block (and, for a container, its children) to an HTML fragment.</summary>
    public static string RenderBlock(CanvasBlock block) => LabelBlock(block, RenderBlockBody(block));

    // The viewer's "select an area" tells a block apart from its neighbours by these two attributes on the block's own first element (no wrapper, so layout is unchanged).
    // INVARIANT: the id is the recipe's own block id, encoded; nothing else about the recipe is written here.
    private static string LabelBlock(CanvasBlock block, string html)
    {
        if (html.Length == 0 || string.IsNullOrEmpty(block.Id)) return html;
        var m = System.Text.RegularExpressions.Regex.Match(html, @"^\s*<[A-Za-z][A-Za-z0-9]*");
        if (!m.Success) return html;
        return html.Insert(m.Length, $" data-canvario-block=\"{H(block.Id)}\" data-canvario-type=\"{block.Type}\"");
    }

    private static string RenderBlockBody(CanvasBlock block) => block.Type switch
    {
        CanvasBlockType.Row => RenderRow(block),
        CanvasBlockType.Grid => RenderGrid(block),
        CanvasBlockType.Section => RenderSection(block),
        CanvasBlockType.Kpi => RenderKpi(block),
        CanvasBlockType.Bar => block.Categories is { Count: > 0 } cats
            ? RenderStackedBarOrHeatMatrix(block, cats)
            : RenderPlainBarOrTreemap(block),
        CanvasBlockType.Line when block.LineSeries is { Count: > 0 } => RenderMultiLine(block),
        CanvasBlockType.Line => RenderPlainLine(block),
        CanvasBlockType.Table or CanvasBlockType.Matrix => RenderTable(block),
        CanvasBlockType.Text => RenderText(block),
        _ => "",
    };

    private static string RenderChildren(CanvasBlock block) =>
        string.Concat((block.Children ?? Array.Empty<CanvasBlock>()).Select(RenderBlock));

    // A Row/Grid's own heading above its side-by-side children, in the style Section's heading uses, so a labeled row of KPI cards needs no Section wrapper.
    // INVARIANT: RenderAs=="tag" swaps the bold heading for a compact uppercase divider label (same Title, no new block type). Purely cosmetic:
    // a title always renders either way, so it reads CanvasBlock.RenderAs directly with no CanRender check.
    private static string RenderContainerTitle(CanvasBlock block) =>
        block.Title is not { Length: > 0 } t ? "" : block.RenderAs == "tag"
            ? $"""<div class="rpt-canvas-section-tag">{H(t)}</div>"""
            : $"""<h3 class="rpt-canvas-section-title">{H(t)}</h3>""";

    private static string RenderRow(CanvasBlock block) =>
        $"""<div>{RenderContainerTitle(block)}<div class="rpt-canvas-row">{RenderChildren(block)}</div></div>""";

    private static string RenderGrid(CanvasBlock block)
    {
        var style = block.Columns is { } n
            ? $""" style="grid-template-columns:repeat({n},1fr)" """.Trim()
            : "";
        var styleAttr = style.Length > 0 ? $" {style}" : "";
        return $"""<div>{RenderContainerTitle(block)}<div class="rpt-canvas-grid"{styleAttr}>{RenderChildren(block)}</div></div>""";
    }

    private static string RenderSection(CanvasBlock block) =>
        $"""<section class="rpt-canvas-section">{RenderContainerTitle(block)}{RenderChildren(block)}</section>""";

    private static string RenderKpi(CanvasBlock block)
    {
        if (block.KpiBreakdownRows is { Count: > 0 }) return RenderKpiBreakdown(block);
        if (block.RenderAs == "gauge")
        {
            if (GaugeChart.CanRender(block.PrimaryValue, block.PlanValue)) return RenderKpiGauge(block);
            CanvasRenderNotes.Fallback(block.Id, "gauge", "value", "needs a positive value and a positive plan value");
        }
        return RenderKpiValues(block);
    }

    /// <summary>"gauge" — a half-circle dial ADDED as the flat Kpi's whole body instead of
    /// the plain value+subtitle, reusing the SAME PrimaryValue/PlanValue/PlanLabel pair the
    /// ordinary "X% to plan" subtitle already computes (see GaugeChart's own doc comment).
    /// Falls back to the ordinary flat-Kpi rendering, silently, when GaugeChart.CanRender
    /// says no (PlanValue missing, or either figure non-positive) — same guardrail posture
    /// as every other RenderAs mode in this file.</summary>
    private static string RenderKpiGauge(CanvasBlock block)
    {
        var title = block.Title is { Length: > 0 } t ? $"""<div class="rpt-kpi-title">{H(t)}</div>""" : "";
        var valueText = FormatBreakdownValue(block.PrimaryValue!.Value, block.KpiValueType);
        var planValueText = FormatBreakdownValue(block.PlanValue!.Value, block.KpiValueType);
        var gauge = GaugeChart.Render(block.PrimaryValue.Value, block.PlanValue.Value, block.PlanLabel, valueText, planValueText);
        var caption = RenderCaption(block.Caption);
        return $"""<div class="rpt-kpi" id="cv-{H(block.Id)}">{title}{gauge}{caption}</div>""";
    }

    /// <summary>Shared "nothing came back" placeholder. INVARIANT: every block type shows it explicitly; a gap cannot be told from a genuine zero or a broken query.</summary>
    private const string EmptyMsg = """<div class="rpt-empty">No data for this period.</div>""";

    /// <summary>Rows shown before a table folds the rest behind a "Show N more" disclosure —
    /// see <see cref="ThresholdTable.Render"/>. Chosen as "fits on one screen without
    /// scrolling for most viewers", not tied to any particular data source.</summary>
    private const int VisibleTableRowCap = 25;

    private static string RenderKpiValues(CanvasBlock block)
    {
        var values = block.KpiValues ?? Array.Empty<CanvasKpiLine>();
        // CanvasResultShaper.ShapeKpi always emits one (label, value) pair per named measure
        // even when the query returned zero rows — the VALUE is "" (FormatValue's null case),
        // not the pair itself being absent. So "Count == 0" alone never actually fires for the
        // real empty-result case; the reliable signal is every value coming back blank. Found
        // live testing the fix above: a genuinely empty KPI showed its label with nothing next
        // to it, not the "No data" message it was supposed to get.
        var allBlank = values.Count > 0 && values.All(v => v.Value.Length == 0);
        // A per-line sparkline (multi-measure strip only — see KpiValues' own doc comment)
        // ADDS a compact trend line beside that one line's value, only when RenderAs==
        // "sparkline" and that line actually has one — never blocks rendering on its own
        // guardrail (SparklineChart.CanRender), same additive posture as every other
        // RenderAs mode in this file.
        var lines = values.Count == 0 || allBlank ? EmptyMsg : string.Concat(values.Select(v =>
        {
            var lineSpark = block.RenderAs == "sparkline" && v.Sparkline is { } sp && SparklineChart.CanRender(sp)
                ? $"""<span class="rpt-kpi-line-spark">{SparklineChart.Render(sp)}</span>"""
                : "";
            return $"""<div class="rpt-kpi-label">{H(v.Label)}</div><div class="rpt-kpi-val">{H(v.Value)}{lineSpark}</div>""";
        }));
        var title = block.Title is { Length: > 0 } t ? $"""<div class="rpt-kpi-title">{H(t)}</div>""" : "";
        // "X% to plan" alone, as a subtitle; only for a single-measure flat kpi (PrimaryValue is null for a strip, which has no one "the value").
        // A flat kpi keeps Plan as its OWN bordered row (see extraRows); a breakdown card combines both into one line (RenderKpiBreakdown).
        var subtitle = block.PrimaryValue is { } av && block.PlanValue is { } pv0
            ? $"""<div class="rpt-kpi-subtitle">{RenderPctToPlan(av, pv0)}</div>"""
            : "";

        var extra = (block.PlanValue is { } pv ? RenderKpiExtraRow(block.PlanLabel ?? "Plan", FormatBreakdownValue(pv, block.KpiValueType)) : "")
            + (block.TotalCount is not null || block.TotalValue is not null
                ? RenderKpiExtraRow(block.TotalLabel ?? "Total", FormatTotal(block.TotalCount, block.TotalValue, block.KpiValueType))
                : "");

        var caption = RenderCaption(block.Caption);

        // "sparkline" ADDS a compact trend line below the value(s) — never replaces
        // them, and never blocks rendering on its own guardrail (SparklineChart.
        // CanRender): the value(s) already carry the exact figure either way, so a
        // trend the sparkline can't honestly show (Dimension unset, fewer than 2
        // points) just means no trend line, not a degraded card. See
        // CanvasLeafQuery.RenderAs.
        var sparkline = block.RenderAs == "sparkline" && block.SparklinePoints is { } sp && SparklineChart.CanRender(sp)
            ? $"""<div class="rpt-kpi-spark-wrap">{SparklineChart.Render(sp)}</div>"""
            : "";
        if (block.RenderAs == "sparkline" && sparkline.Length == 0 && block.KpiValues is { Count: 1 })
            CanvasRenderNotes.Fallback(block.Id, "sparkline", "value",
                block.SparklinePoints is null ? "no trend column (query.dimension) was given, so no trend was queried" : "the trend has fewer than 2 points");

        // The id publishes this block's own recipe id as a plain HTML attribute; CanvasPage still knows nothing of report ids or the check panel.
        // WHY: the host application uses it to locate this wrapper and splice in an inline "check this number" link (the bottom-of-page list was easy to miss).
        var (stClass, status) = block.KpiStatus is "ok" or "watch" or "bad"
            ? (" st-" + block.KpiStatus, $"""<div class="rpt-kpi-st">{(block.KpiStatus == "bad" ? "Bad" : block.KpiStatus == "watch" ? "Watch" : "OK")}{(string.IsNullOrWhiteSpace(block.KpiStatusText) ? "" : " · " + H(block.KpiStatusText))}</div>""")
            : ("", "");
        return $"""<div class="rpt-kpi{stClass}" id="cv-{H(block.Id)}">{title}{lines}{status}{sparkline}{subtitle}{caption}{extra}</div>""";
    }

    private static string RenderKpiBreakdown(CanvasBlock block)
    {
        var rows = block.KpiBreakdownRows!;
        var title = block.Title is { Length: > 0 } t ? $"""<div class="rpt-kpi-title">{H(t)}</div>""" : "";

        if (rows.Count == 0)
            return $"""<div class="rpt-kpi rpt-kpi-breakdown" id="cv-{H(block.Id)}">{title}{EmptyMsg}</div>""";

        // A breakdown card's implicit headline: the rows' own $ total shown big above them (a Green/Yellow/Red split of $19.10M shows $19.10M first).
        // Computed here, not stored on CanvasBlock; the rows already carry everything needed.
        var headlineSum = rows.Sum(r => r.Value);
        var headline = $"""<div class="rpt-kpi-val rpt-kpi-headline">{H(FormatBreakdownValue(headlineSum, block.KpiValueType))}</div>""";

        // Plan lives in the subtitle line here (combined with the % when the headline is
        // non-zero), never a separate bordered row like the flat-kpi case above — keeps a
        // dense breakdown card from stacking yet another row when the category rows are
        // already the bulk of it.
        var subtitle = block.PlanValue is { } pv
            ? $"""<div class="rpt-kpi-subtitle">{(headlineSum != 0 ? RenderPctToPlan(headlineSum, pv) + " · " : "")}{H(block.PlanLabel ?? "Plan")} {H(FormatBreakdownValue(pv, block.KpiValueType))}</div>"""
            : "";

        // "proportionalBar" ADDS a thin summary bar above the rows — never replaces
        // them, and never actually blocks rendering on its own guardrail (ProportionalBar.
        // CanRender): the rows already carry the exact figures either way, so a data
        // shape the bar can't honestly show (a negative value, too many categories) just
        // means no bar, not a degraded card. See CanvasLeafQuery.RenderAs.
        var bucketBar = block.RenderAs == "proportionalBar"
            ? ProportionalBar.Render(rows.Select(r => (r.Label, r.Value, r.Color)).ToList())
            : "";
        if (block.RenderAs == "proportionalBar" && bucketBar.Length == 0)
            CanvasRenderNotes.Fallback(block.Id, "proportionalBar", "rows",
                rows.Any(r => r.Value < 0) ? "a value is negative" : rows.Count > 8 ? "more than 8 categories" : "the data cannot be shown as a proportional bar");

        // Per-row sparkline ADDS a compact trend line to a row — never replaces the
        // count/value columns, and never blocks on its own guardrail (SparklineChart.
        // CanRender): a row without a usable trend (fewer than 2 points, or the recipe
        // never set Dimension) just renders without one. Independent of RenderAs=="
        // proportionalBar" — the bucket-bar summary above and per-row trends below
        // combine freely; see CanvasRecipeRenderer's breakdown branch.
        var rowsHtml = string.Concat(rows.Select(r =>
        {
            var rowSpark = $"""<span class="rpt-kpi-brk-spark">{(r.Sparkline is { } sp && SparklineChart.CanRender(sp) ? SparklineChart.Render(sp) : "")}</span>""";
            return $"""
            <div class="rpt-kpi-brk-row">
             <span class="rpt-kpi-brk-dot" style="background:{CanvasCss.SafeCssColor(r.Color)}"></span>
             <span class="rpt-kpi-brk-label">{H(r.Label)}</span>
             {rowSpark}
             <span class="rpt-kpi-brk-count">{H(FormatCount(r.Count))}</span>
             <span class="rpt-kpi-brk-val">{H(FormatBreakdownValue(r.Value, block.KpiValueType))}</span>
            </div>
            """;
        }));

        var total = block.TotalCount is not null || block.TotalValue is not null
            ? RenderKpiExtraRow(block.TotalLabel ?? "Total", FormatTotal(block.TotalCount, block.TotalValue, block.KpiValueType))
            : "";

        var caption = RenderCaption(block.Caption);
        return $"""<div class="rpt-kpi rpt-kpi-breakdown" id="cv-{H(block.Id)}">{title}{headline}{subtitle}{bucketBar}{rowsHtml}{total}{caption}</div>""";
    }

    /// <summary>Segment fill colors, in order — "Primary" (always segment #0 when
    /// CanvasLeafQuery.SegmentSources is set) gets the same accent every other single-fill
    /// rankedCards bar already uses, so a 2-segment bar's first color matches a 1-segment
    /// bar's only color; later segments cycle the same categorical palette
    /// StackedComboChart's own unnamed-series colors use, for one consistent "extra
    /// series" look across this file rather than a second palette convention.</summary>
    private static readonly string[] RankCardSegmentPalette = { "var(--accent)", "#8e6bb0", "#3a9188", "#c07a3a", "#6b7b86" };

    /// <summary>rankedCards: one row per CanvasRankedCardRow — name, optional sparkline,
    /// a proportional-width bar (BarPct is already scaled to the widest row's own TOTAL,
    /// i.e. primary + every segment) split into its Segments (or one plain fill when
    /// Segments is null, unchanged from before that field existed), an optional colored
    /// margin-% column, and the formatted value at the end. Same per-row sparkline
    /// fallback as everywhere else in this file (SparklineChart.CanRender): fewer than 2
    /// points just means no trend line for that row, never a degraded row.</summary>
    private static string RenderRankedCards(IReadOnlyList<CanvasRankedCardRow> rows) => string.Concat(rows.Select(r =>
    {
        var spark = r.Sparkline is { } sp && SparklineChart.CanRender(sp)
            ? $"""<span class="rpt-rankcard-spark">{SparklineChart.Render(sp)}</span>"""
            : """<span class="rpt-rankcard-spark"></span>""";

        string fills;
        if (r.Segments is { Count: > 0 } segs)
        {
            var left = 0.0;
            var pieces = new List<string>();
            for (var i = 0; i < segs.Count; i++)
            {
                var widthOfTrack = r.BarPct * segs[i].Pct / 100;
                pieces.Add($"""<span class="rpt-rankcard-fill" style="left:{left.ToString("0.##", CultureInfo.InvariantCulture)}%;width:{widthOfTrack.ToString("0.##", CultureInfo.InvariantCulture)}%;background:{RankCardSegmentPalette[i % RankCardSegmentPalette.Length]}" title="{H(segs[i].Label)}"></span>""");
                left += widthOfTrack;
            }
            fills = string.Concat(pieces);
        }
        else
        {
            fills = $"""<span class="rpt-rankcard-fill" style="left:0;width:{r.BarPct.ToString("0.##", CultureInfo.InvariantCulture)}%;background:var(--accent)"></span>""";
        }

        var margin = r.MarginPct is { } m
            ? $"""<span class="rpt-rankcard-margin {(m >= 0 ? "good" : "danger")}">{(m >= 0 ? "+" : "")}{m.ToString("0.#", CultureInfo.InvariantCulture)}%</span>"""
            : """<span class="rpt-rankcard-margin"></span>""";

        return $"""
            <div class="rpt-rankcard-row{(r.MarginPct is not null ? " rpt-rankcard-row-margin" : "")}">
             <span class="rpt-rankcard-label">{H(r.Label)}</span>
             {spark}
             <span class="rpt-rankcard-track">{fills}</span>
             {margin}
             <span class="rpt-rankcard-val">{H(r.ValueText)}</span>
            </div>
            """;
    }));

    /// <summary>A bordered "label — value" row, shared by Plan/Total in both flat and breakdown kpi cards.</summary>
    private static string RenderKpiExtraRow(string label, string valueText) =>
        $"""<div class="rpt-kpi-extra-row"><span>{H(label)}</span><span>{H(valueText)}</span></div>""";

    private static string RenderCaption(string? caption) =>
        caption is { Length: > 0 } c ? $"""<div class="rpt-kpi-caption">{H(c)}</div>""" : "";

    /// <summary>"143 · $2.20M" (both), "143" (count only), or "$2.20M" (value only); a Total row may set either half alone.
    /// INVARIANT: middle dot, matching the "X% to plan · Budget $Y" subtitle, not a double-space that reads as a typo.</summary>
    private static string FormatTotal(double? count, double? value, string? valueType = null) =>
        count is { } c && value is { } v ? $"{FormatCount(c)} · {FormatBreakdownValue(v, valueType)}"
        : count is { } c2 ? FormatCount(c2)
        : value is { } v2 ? FormatBreakdownValue(v2, valueType) : "";

    private static string FormatMoney(double v)
    {
        // INVARIANT: the sign goes BEFORE the currency symbol ("-$5.5K", never "$-5.5K").
        var abs = Math.Abs(v);
        var sign = v < 0 && Math.Round(abs, 1) != 0 ? "-" : "";
        return abs >= 999_950 ? FormattableString.Invariant($"{sign}${abs / 1_000_000:0.00}M") : abs >= 1_000 ? FormattableString.Invariant($"{sign}${abs / 1_000:0.#}K") : FormattableString.Invariant($"{sign}${abs:0.#}");
    }

    /// <summary>Breakdown-kpi headline/row value per CanvasBlock.KpiValueType: "count" = thousands-separated number (no $),
    /// "percent" = bare one-decimal number (no $, no grouping), anything else (null included) = FormatMoney.
    /// INVARIANT: the null default stays FormatMoney so existing dollar-breakdown recipes are unaffected.
    /// WHY: a Conversion Rate % Kpi showed "97.3" as headline but "$95.7" on its Plan row (this function had no non-money fallback).</summary>
    private static string FormatBreakdownValue(double v, string? valueType) => valueType switch
    {
        "count" => v.ToString("#,0", CultureInfo.InvariantCulture),
        "percent" => v.ToString("0.#", CultureInfo.InvariantCulture),
        _ => FormatMoney(v),
    };

    private static string FormatCount(double v) => v.ToString("0", CultureInfo.InvariantCulture);

    /// <summary>A colored "▲ X% to plan" / "▼ X% to plan" fragment (already-escaped HTML; every part is our own generated text).
    /// INVARIANT: green at-or-above 100%, red below; a neutral progress convention, not good vs bad. NEVER guess whether the measure wants to be ahead of plan (revenue) or behind (a cost).</summary>
    private static string RenderPctToPlan(double actual, double plan)
    {
        if (plan == 0) return "—";
        var pct = actual / plan * 100;
        var cls = pct >= 100 ? "rpt-kpi-up" : "rpt-kpi-down";
        var arrow = pct >= 100 ? "▲" : "▼";
        // INVARIANT: a TINY (non-zero) Plan divides out to an absurd magnitude ("9999900% to plan"); cap the DISPLAYED text only (> 999 / < -999), arrow/color keep the real relationship.
        // WHY: HTML entities, not literal >/<: this span is not run through H() (own generated text), but a literal "<" would be parsed as a tag and break the markup.
        var pctText = pct switch { > 999 => "&gt;999", < -999 => "&lt;-999", _ => FormattableString.Invariant($"{pct:0}") };
        return $"""<span class="{cls}">{arrow} {pctText}% to plan</span>""";
    }

    /// <summary>A valid recipe can still draw a chart with nothing in it (a filter that matches no rows, a period with no data, a column that is all zero). Say so in the render notes,
    /// so the person is told before they send a blank chart to someone. Returns "" so it can sit in an expression. The page itself is unchanged.</summary>
    private static string NoteEmptyChart(CanvasBlock block)
    {
        var points = block.Points ?? Array.Empty<(string Label, double Value)>();
        if (points.Count == 0) CanvasRenderNotes.Fallback(block.Id, "values", "none", "the chart has no values: check the filter and the period");
        else if (points.All(p => p.Value == 0)) CanvasRenderNotes.Fallback(block.Id, "values", "all zero", "every value is zero: check the column and the filter");
        return "";
    }

    /// <summary>A one-series Line. INVARIANT: a line needs two points; with one the page shows the empty placeholder and a render note says there was one point, so it is not read as no data.</summary>
    private static string RenderPlainLine(CanvasBlock block)
    {
        var points = block.Points ?? Array.Empty<(string, double)>();
        NoteEmptyChart(block);
        if (points.Count == 1) CanvasRenderNotes.Fallback(block.Id, "line", "no line", "there is only one point, and a line needs at least two; use a Bar or a Kpi");
        return RenderChart(block, LineChart.Render(points, HighlightMap(block)), valuesMaySparse: points.Count > 8);
    }

    /// <summary>A plain (non-stacked) Bar block: draws as a treemap when the recipe asked
    /// for one AND the data can honestly be shown that way (see
    /// TreemapChart.CanRender) — silently falls back to the ordinary bar chart
    /// otherwise, same "no data" -&gt; EmptyMsg posture the rest of this file already
    /// uses for "can't render this the way it was asked, but something reasonable still
    /// shows up" rather than an error or a blank gap.</summary>
    private static string RenderPlainBarOrTreemap(CanvasBlock block)
    {
        var points = block.Points ?? Array.Empty<(string, double)>();
        NoteEmptyChart(block);
        if (block.RenderAs == "treemap" && TreemapChart.CanRender(points))
        {
            NoteHighlightsNotDrawn(block, "a treemap does not draw highlights; use a bar chart");
            return RenderChart(block, TreemapChart.Render(points));
        }
        if (block.RenderAs == "treemap")
            CanvasRenderNotes.Fallback(block.Id, "treemap", "bar",
                points.Any(p => p.Value < 0) ? "a value is negative (area cannot show a negative)" : points.Count > 8 ? "more than 8 categories" : "the data cannot be shown as a treemap");
        if (block.RenderAs is "pie" or "donut")
        {
            if (PieChart.CanRender(points))
            {
                NoteHighlightsNotDrawn(block, $"a {block.RenderAs} does not draw highlights; use a bar chart");
                return RenderChart(block, PieChart.Render(points, donut: block.RenderAs == "donut"));
            }
            CanvasRenderNotes.Fallback(block.Id, block.RenderAs, "bar", PieChart.WhyNot(points));
        }
        return RenderChart(block, BarChart.Render(points, HighlightMap(block)), valuesMaySparse: points.Count > 8);
    }

    /// <summary>Label to colour name for a plain Bar or Line (matched ignoring case, to the label as drawn). A highlight that names no bar or point is reported in the render notes,
    /// never silently dropped. A block drawn as a treemap, or any other chart that cannot show highlights, is told so in the notes by <see cref="NoteHighlightsNotDrawn"/>.</summary>
    private static Dictionary<string, string>? HighlightMap(CanvasBlock block)
    {
        if (block.Highlights is not { Count: > 0 } list) return null;
        var labels = (block.Points ?? Array.Empty<(string Label, double Value)>()).Select(p => p.Label).ToList();
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (label, color) in list)
        {
            var name = CanvasHighlight.Colors.FirstOrDefault(c => string.Equals(c, color, StringComparison.OrdinalIgnoreCase));   // INVARIANT: only a known name reaches a class attribute
            var hit = labels.FirstOrDefault(l => string.Equals(l, label, StringComparison.OrdinalIgnoreCase));
            if (name is null) CanvasRenderNotes.Fallback(block.Id, $"highlight '{label}'", "not drawn", $"'{color}' is not a colour name ({string.Join(", ", CanvasHighlight.Colors)})");
            else if (hit is null) CanvasRenderNotes.Fallback(block.Id, $"highlight '{label}' ({name})", "not drawn", "no bar or point has that label (check the spelling against the chart)");
            else map[hit] = name;
        }
        return map.Count > 0 ? map : null;
    }

    private static void NoteHighlightsNotDrawn(CanvasBlock block, string why)
    {
        if (block.Highlights is { Count: > 0 })
            CanvasRenderNotes.Fallback(block.Id, "highlights", "not drawn", why);
    }

    /// <summary>A stacked/combo Bar block: draws as a heat-matrix table when the recipe
    /// asked for one AND the data can honestly be shown that way (see
    /// HeatMatrixChart.CanRender) — same query/pivot either way, only the drawing
    /// differs. Falls back to the ordinary stacked-bars-plus-overlay-lines rendering
    /// otherwise, unchanged from before RenderAs existed. Overlay/Overlay2 lines and the
    /// series-swatch legend are both skipped in heat-matrix mode — a line drawn over a
    /// table has no clear meaning, and the series names are already the table's own row
    /// labels, so a separate legend would just repeat them.</summary>
    private static string RenderStackedBarOrHeatMatrix(CanvasBlock block, IReadOnlyList<string> categories)
    {
        if (block.RenderAs == "heatCells" && HeatMatrixChart.CanRender(categories, block.StackedSeries))
            return RenderChart(block, HeatMatrixChart.Render(categories, block.StackedSeries));
        if (block.RenderAs == "heatCells")
            CanvasRenderNotes.Fallback(block.Id, "heatCells", "stackedBars",
                (block.StackedSeries ?? []).Any(sr => sr.Values.Any(v => v < 0)) ? "a value is negative (the heat scale has no negative side)"
                : categories.Count * (block.StackedSeries?.Count ?? 0) > 300 ? "more than 300 cells" : "the data cannot be shown as heat cells");
        else if ((block.StackedSeries ?? []).Any(sr => sr.Values.Any(v => v < 0)))
            CanvasRenderNotes.Fallback(block.Id, "stackedBars", "stackedBars", "negative values are not drawn");

        return RenderChart(block, StackedComboChart.Render(categories, block.StackedSeries, block.OverlayLine, block.OverlayLabel,
            block.Overlay2Line, block.Overlay2Label), valuesMaySparse: categories.Count > 12,
            legendHtml: BuildStackedComboLegend(block));
    }

    // Same "no data" fallback wording every other empty block type shows — see EmptyMsg.
    private static string RenderChart(CanvasBlock block, string chartSvg, bool valuesMaySparse = false, string legendHtml = "")
    {
        // Title (and, once a Bar/StackedCombo chart HAS one, its legend) share one header
        // row — title/subtitle-shaped text on the left, the legend on the right, same
        // "chart-head" split every hand-built BPS-branded Canvas mockup already uses. A
        // chart with no title but a legend still gets the flex row (an empty left side),
        // so the legend doesn't collapse back to full-width alone.
        var title = block.Title is { Length: > 0 } t ? $"""<div class="rpt-canvas-chart-title">{H(t)}</div>""" : "";
        var subtitle = block.Subtitle is { Length: > 0 } st ? $"""<div class="rpt-canvas-chart-subtitle">{H(st)}</div>""" : "";
        var titleBlock = title.Length > 0 || subtitle.Length > 0 ? $"""<div>{title}{subtitle}</div>""" : "";
        var head = titleBlock.Length > 0 || legendHtml.Length > 0
            ? $"""<div class="rpt-chart-head">{titleBlock}{legendHtml}</div>"""
            : "";
        // chartSvg is "" for too-few/zero points (LineChart needs 2+, BarChart needs 1+) —
        // show the same explicit placeholder every other empty block type shows, instead of
        // silently rendering nothing (a gap in the page is indistinguishable from a bug).
        var body = chartSvg.Length == 0 ? EmptyMsg : chartSvg;
        // WHY: past CanvasCharts' "too many points to label every one" threshold most value labels are dropped and the exact number is only in the SVG <title> hover tooltip,
        // with no visual cue. A one-line static hint (no JS) closes that gap cheaply.
        var hint = chartSvg.Length > 0 && valuesMaySparse
            ? """<div class="rpt-chart-hint">Hover any point or bar for its exact value.</div>"""
            : "";
        return $"""<div class="rpt-chart-wrap" id="cv-{H(block.Id)}">{head}{body}{hint}{RenderCaption(block.Caption)}</div>""";
    }

    /// <summary>An HTML legend for a StackedComboChart Bar block: series swatches (colors from <see cref="StackedComboChart.SeriesColors"/>),
    /// plus a dashed/solid-line key for the overlay and overlay2 when present. Sits next to the chart title, not baked into the SVG bottom.</summary>
    private static string BuildStackedComboLegend(CanvasBlock block)
    {
        var items = new List<string>();
        foreach (var (name, color) in StackedComboChart.SeriesColors(block.StackedSeries))
            items.Add($"""<span class="rpt-chart-legend-item"><i class="rpt-chart-legend-swatch" style="background:{color}"></i>{H(name)}</span>""");
        if (block.OverlayLine is { Count: > 0 })
            items.Add($"""<span class="rpt-chart-legend-item"><i class="rpt-chart-legend-line rpt-chart-legend-line-dashed"></i>{H(block.OverlayLabel ?? "Overlay")}</span>""");
        if (block.Overlay2Line is { Count: > 0 })
            items.Add($"""<span class="rpt-chart-legend-item"><i class="rpt-chart-legend-line rpt-chart-legend-line-accent"></i>{H(block.Overlay2Label ?? "Overlay 2")}</span>""");
        return items.Count == 0 ? "" : $"""<div class="rpt-chart-legend">{string.Concat(items)}</div>""";
    }

    /// <summary>A Line block with several measures: the chart, a legend naming each line by its style, and the forecast window when the recipe names its start.</summary>
    private static string RenderMultiLine(CanvasBlock block)
    {
        var categories = block.Categories ?? Array.Empty<string>();
        var series = block.LineSeries!;
        if (series.All(s => s.Values.All(v => v is null)))
            CanvasRenderNotes.Fallback(block.Id, "values", "none", "the chart has no values: check the filter and the period");

        int? forecastAt = null;
        if (block.ForecastFrom is { Length: > 0 } from)
        {
            var at = categories.ToList().FindIndex(c => string.Equals(c, from, StringComparison.OrdinalIgnoreCase));
            if (at >= 0) forecastAt = at;
            else CanvasRenderNotes.Fallback(block.Id, "forecastFrom", "no forecast window", $"no bucket on the axis is '{from}'");
        }

        var items = series.Select(s => $"""<span class="rpt-chart-legend-item"><i class="rpt-chart-legend-line rpt-chart-legend-{CanvasCss.SafeCssClass(s.Style)}"></i>{H(s.Label)}</span>""").ToList();
        if (forecastAt is not null)
            items.Add("""<span class="rpt-chart-legend-item"><i class="rpt-chart-legend-swatch rpt-chart-legend-fc"></i>Forecast period</span>""");
        var legend = $"""<div class="rpt-chart-legend">{string.Concat(items)}</div>""";
        return RenderChart(block, MultiLineChart.Render(categories, series, forecastAt), valuesMaySparse: true, legendHtml: legend);
    }

    private static string RenderTable(CanvasBlock block)
    {
        var title = block.Title is { Length: > 0 } t ? $"""<div class="rpt-canvas-chart-title">{H(t)}</div>""" : "";
        if (block.RankedCardRows is { Count: > 0 })
            return $"""<div class="rpt-chart-wrap" id="cv-{H(block.Id)}">{title}{RenderRankedCards(block.RankedCardRows)}{RenderCaption(block.Caption)}</div>""";
        if (block.TableColumns is not { } tableColumns || block.TableRows is not { } tableRows)
            return $"""<div class="rpt-chart-wrap" id="cv-{H(block.Id)}">{title}{EmptyMsg}{RenderCaption(block.Caption)}</div>""";

        // "callout" ADDS an alternate compact presentation for the SAME (dimension, Value)
        // rows the ordinary table already has — never a different query. Falls back to the
        // ordinary thresholded table, silently, when the data can't honestly be shown as a
        // short ranked list (more than 2 columns, too many rows) — see
        // CanvasCharts.RankedCallout.CanRender. See CanvasLeafQuery.RenderAs.
        var valueColumnIndex = block.ValueColumnIndex ?? 0;
        if (block.RenderAs == "callout" && RankedCallout.CanRender(tableColumns, tableRows, valueColumnIndex))
        {
            var calloutBody = RankedCallout.Render(tableColumns, tableRows, valueColumnIndex);
            return $"""<div class="rpt-chart-wrap" id="cv-{H(block.Id)}">{title}{calloutBody}{RenderCaption(block.Caption)}</div>""";
        }
        if (block.RenderAs == "callout")
            CanvasRenderNotes.Fallback(block.Id, "callout", "table",
                (block.TableColumns?.Count ?? 0) > 2 ? "more than 2 columns" : (block.TableRows?.Count ?? 0) > 15 ? "more than 15 rows" : "the value column is not numeric");

        var table = ThresholdTable.Render(tableColumns, tableRows,
            valueColumnIndex, block.Thresholds, VisibleTableRowCap);
        var body = table.Length == 0 ? EmptyMsg : table;
        return $"""<div class="rpt-chart-wrap" id="cv-{H(block.Id)}">{title}{body}{RenderCaption(block.Caption)}</div>""";
    }

    /// <summary>A plain paragraph, unless Href is set — then a real hyperlink, the ONLY
    /// way to link out of a Canvas page (every other block HTML-escapes its own content).
    /// RenderAs=="nav" draws it as a compact pill instead of an inline text link — put
    /// several nav-mode Text+Href blocks in one Row for a page-link bar (e.g. "Overview |
    /// Jet A | Avgas"). Both are purely presentational: a link with no Href set just
    /// falls back to the ordinary paragraph, same guardrail posture as every other
    /// RenderAs mode in this file — a caller can never end up with a dead-looking link
    /// that goes nowhere.</summary>
    private static string RenderText(CanvasBlock block)
    {
        if (block.Text is not { Length: > 0 } t) return "";
        if (block.Href is not { Length: > 0 } href) return $"""<p class="rpt-canvas-text">{H(t)}</p>""";
        // INVARIANT: encoding keeps the attribute intact but does not stop `javascript:` on click; only http(s), mailto and relative targets are links, anything else is a plain paragraph.
        if (!CanvasCss.IsSafeHref(href)) return $"""<p class="rpt-canvas-text">{H(t)}</p>""";
        var cssClass = block.RenderAs == "nav" ? "rpt-canvas-nav-link" : "rpt-canvas-link";
        // E111: a link that leaves the page takes no window reference or referrer with it. No target="_blank": a stored page is served with CSP "sandbox" (no allow-popups), which silently blocks a new tab,
        // so the link would do nothing; without a target it opens in the same tab, which the sandbox allows.
        var external = href.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || href.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        var target = external ? " rel=\"noopener noreferrer\"" : "";
        return $"""<a class="{cssClass}" href="{H(href)}"{target}>{H(t)}</a>""";
    }

    /// <summary>A full, self-contained page: doctype + inline style, title, subtitle, then the root block's tree. No external CSS/JS, no host-app chrome.
    /// <paramref name="eyebrow"/> (short uppercase label ABOVE the title) and <paramref name="sourceLine"/> (right-aligned data-source block, wraps below on narrow viewports)
    /// are optional and additive: null keeps the masthead HTML byte-identical. NEVER markup: plain text through <see cref="H"/>; a literal "\n" in sourceLine becomes
    /// <c>&lt;br&gt;</c> here rather than trusting raw HTML from recipe JSON.</summary>
    public static string RenderPage(string title, string? subtitle, CanvasBlock root,
        string? eyebrow = null, string? sourceLine = null)
    {
        var sub = subtitle is { Length: > 0 } s ? $"""<p class="rpt-canvas-subtitle">{H(s)}</p>""" : "";
        var eyebrowHtml = eyebrow is { Length: > 0 } e ? $"""<div class="rpt-masthead-eyebrow">{H(e)}</div>""" : "";
        var sourceHtml = sourceLine is { Length: > 0 } src
            ? $"""<div class="rpt-masthead-src">{string.Join("<br>", src.Split('\n').Select(H))}</div>"""
            : "";
        var titleBlock = $"""
            <div>
            {eyebrowHtml}
            <h1>{H(title)}</h1>
            {sub}
            </div>
            """;
        // A source line ADDS a second flex item beside the title — without one, the
        // masthead stays exactly the single-block layout every recipe already produces
        // (no empty flex row, no extra wrapper the old layout didn't have).
        var mastheadBody = sourceHtml.Length == 0 ? titleBlock : $"""<div class="rpt-masthead-row">{titleBlock}{sourceHtml}</div>""";
        return $"""
            <!doctype html><html><head><meta charset="utf-8"><title>{H(title)}</title>
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; img-src data:; base-uri 'none'; form-action 'none'">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="color-scheme" content="light dark">
            <style>{Css}</style></head><body>
            <div class="rpt-masthead"><div class="rpt-masthead-inner">
            {mastheadBody}
            </div></div>
            <div class="rpt-page-inner">
            {RenderBlock(root)}
            </div>
            </body></html>
            """;
    }

    // Self-contained styling — a copy of the relevant subset of the host application's own
    // rpt-* visual language (same colors/spacing), not a shared file. A standalone
    // report page is supposed to carry its own styling; referencing an external
    // stylesheet would defeat the "open it anywhere, it just renders" point.
    private const string Css = """
 :root{
  --bg:#eef1f4; --panel:#ffffff; --line:#d8dee5; --line-soft:#e9edf1;
  --fg:#1f2933; --dim:#52606d; --faint:#7b8794;
  --accent:#1f4e79; --danger:#c62828; --good:#1aab40; --warn:#a66a00;
  --hl-yellow:#f2b705; --hl-orange:#e8730c; --hl-red:#c62828; --hl-green:#1aab40; --hl-blue:#2f7fd1; --hl-gray:#8a8f98;
  --masthead:#123a5c;
  /* A multi-measure line chart: plan is a quiet gray, forecast is amber, and the forecast window is a light amber wash. Actual uses --accent. */
  --plan:#8a94a0; --forecast:#b7791f; --forecast-band:rgba(183,121,31,.10);
  /* Figures and axis text: a monospace stack that exists on Windows, macOS and Linux, so nothing is fetched. */
  --mono: Consolas,"SF Mono",Menlo,"DejaVu Sans Mono","Liberation Mono",monospace;
  --sans: "Segoe UI",system-ui,-apple-system,"Helvetica Neue",Arial,sans-serif;
 }
 @media (prefers-color-scheme: dark){
  :root{
   --bg:#14181b; --panel:#1b2024; --line:#2c3338; --line-soft:#232a2e;
   --fg:#e6eaed; --dim:#93a1ab; --faint:#6b7b86;
   --accent:#5b9bd5; --danger:#e05c5c; --good:#3fb950; --warn:#d4a72c;
   --hl-yellow:#f5c518; --hl-orange:#f08a2c; --hl-red:#e05c5c; --hl-green:#3fb950; --hl-blue:#5b9bd5; --hl-gray:#9aa3ad;
   --masthead:#123a5c;
   --plan:#8b98a5; --forecast:#e0a43a; --forecast-band:rgba(224,164,58,.14);
  }
 }
 body{font:14px/1.6 var(--sans);margin:0;padding:0;
  color:var(--fg);background:var(--bg)}
 /* A colored band across the top of every Canvas report, same "deliberately fixed, not
  neutral chrome" choice a client-facing masthead makes elsewhere in this product — a
  report is meant to read as branded output, not a bare query dump, regardless of which
  page theme (light/dark) the viewer is on. Added live to match the hand-built BPS
  mockup this renderer is meant to visually match. */
 .rpt-masthead{background:var(--masthead);padding:1.15rem 1rem}
 .rpt-masthead-inner{max-width:1200px;margin:0 auto}
 .rpt-page-inner{max-width:1200px;margin:0 auto;padding:1.5rem 1rem 2rem}
 h1{font-size:24px;line-height:1.25;font-weight:700;letter-spacing:-.01em;margin:0 0 .3rem;color:#fff}
 .rpt-canvas-subtitle{color:rgba(255,255,255,.78);margin:0;font-size:13px}
 /* Eyebrow + source line.
    Both additive/opt-in (see RenderPage): a recipe that never sets them renders the
    exact single-block masthead every recipe already produced. */
 .rpt-masthead-row{display:flex;align-items:center;justify-content:space-between;gap:1.25rem;flex-wrap:wrap}
 .rpt-masthead-eyebrow{font-size:11.5px;letter-spacing:.09em;text-transform:uppercase;
  color:var(--warn);font-weight:600;font-family:var(--mono);margin-bottom:.15rem}
 .rpt-masthead-src{font-size:11.5px;color:rgba(255,255,255,.72);text-align:right;
  line-height:1.5;font-family:var(--mono);flex:0 0 auto}
 .rpt-canvas-row{display:flex;gap:1rem;flex-wrap:wrap;margin:0 0 1.25rem}
 .rpt-canvas-row>*{flex:1 1 220px}
 .rpt-canvas-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(220px,1fr));gap:1rem;margin:0 0 1.25rem}
 /* A Grid block's explicit `columns` count (RenderGrid's inline style) fixes N equal-width
    tracks regardless of viewport — fine on desktop, but N=4 on a 375px phone gives ~85px
    columns and every card overflows. Found by checking the page with the browser's
    own mobile emulation, not just read from the CSS. Beat the inline style back to the same
    auto-fit/minmax responsive behavior the no-columns default already has, but only once the
    viewport is too narrow for a fixed count to make sense — desktop keeps the author's choice. */
 @media (max-width:480px){.rpt-canvas-grid{grid-template-columns:repeat(auto-fit,minmax(220px,1fr))!important}
  h1{font-size:20px} .rpt-page-inner{padding:1rem .75rem 1.5rem} .rpt-masthead-src{text-align:left}}
 .rpt-canvas-section{margin:0 0 1.5rem}
 .rpt-canvas-section-title{font-size:16px;font-weight:600;margin:0 0 .6rem;color:var(--fg)}
 /* Section-tag divider:
    RenderAs=="tag" on a Row/Grid/Section swaps the bold heading above for this compact
    uppercase label instead — a lightweight divider between report sections, not a
    card/heading. Generous top margin since it's meant to visually separate whatever
    came before it, unlike section-title which sits snug against its own section. */
 .rpt-canvas-section-tag{font-size:12px;letter-spacing:.08em;text-transform:uppercase;
  color:var(--dim);margin:2.25rem 0 .65rem;font-family:var(--mono)}
 .rpt-chart-head{display:flex;justify-content:space-between;align-items:flex-start;
  flex-wrap:wrap;gap:.6rem;margin:0 0 .5rem}
 .rpt-canvas-chart-title{font-size:14px;font-weight:600;color:var(--fg);margin:0}
 .rpt-canvas-chart-subtitle{font-size:12px;color:var(--dim);margin:.15rem 0 0;max-width:52ch}
 .rpt-chart-legend{display:flex;gap:.9rem;flex-wrap:wrap;align-items:center;
  font-size:12px;color:var(--dim)}
 .rpt-chart-legend-line.rpt-chart-legend-actual{border-top:3px solid var(--accent)}
 .rpt-chart-legend-line.rpt-chart-legend-plan{border-top:2px solid var(--plan)}
 .rpt-chart-legend-line.rpt-chart-legend-forecast{border-top:2px dashed var(--forecast)}
 .rpt-chart-legend-swatch.rpt-chart-legend-fc{background:var(--forecast-band);border:1px dashed var(--forecast);width:11px;height:9px}
 .rpt-chart-legend-item{display:flex;align-items:center;gap:.35rem}
 .rpt-chart-legend-swatch{width:9px;height:9px;border-radius:2px;display:inline-block}
 .rpt-chart-legend-line{width:15px;height:0;display:inline-block;border-top:2px solid var(--fg)}
 .rpt-chart-legend-line-dashed{border-top-style:dashed}
 .rpt-chart-legend-line-accent{border-top-color:var(--accent)}
 .rpt-canvas-text{color:var(--dim);font-size:13px;line-height:1.6}
 .rpt-canvas-link{color:var(--accent);font-size:13px;text-decoration:underline}
 .rpt-canvas-nav-link{display:inline-block;color:var(--fg);background:var(--band,rgba(127,127,127,.15));border:1px solid var(--border);border-radius:6px;padding:.4rem .9rem;font-size:13px;font-weight:600;text-decoration:none;margin:0 .35rem .35rem 0}
 .rpt-canvas-nav-link:hover{background:var(--accent);color:#fff;border-color:var(--accent)}
 .rpt-kpi-row{display:grid;grid-template-columns:repeat(auto-fit,minmax(140px,1fr));gap:.75rem;margin:0 0 1.25rem}
 /* Top accent bar + a bigger number distinguish a KPI (the headline figure) from a chart
  or table (supporting detail) — before this, both got the identical bordered-box
  treatment and nothing signaled "read this one first." Found in a design review. */
 .rpt-kpi{background:var(--panel);border:1px solid var(--line);border-left:3px solid var(--accent);
  border-radius:6px;padding:.85rem 1rem;box-shadow:0 1px 2px rgba(16,24,40,.05)}
 .rpt-kpi-title{font-size:12px;color:var(--dim);margin-bottom:.25rem}
 .rpt-kpi-label{font-size:12px;color:var(--dim);margin-bottom:.25rem}
 .rpt-kpi-val{font-size:26px;line-height:1.2;font-weight:600;color:var(--fg);font-variant-numeric:tabular-nums;letter-spacing:-.01em}
 .rpt-kpi.st-bad{border-left:5px solid var(--bad,#b3261e)}.rpt-kpi.st-watch{border-left:5px solid var(--warn,#a66a00)}.rpt-kpi.st-ok{border-left:5px solid var(--good,#2e7d32)}
 .rpt-kpi-st{margin-top:.3rem;font-size:12px;font-weight:600}.st-bad .rpt-kpi-st{color:var(--bad,#b3261e)}.st-watch .rpt-kpi-st{color:var(--warn,#a66a00)}.st-ok .rpt-kpi-st{color:var(--good,#2e7d32)}
 /* Richer KPI card fields — subtitle ("X% to plan"), Plan/Total bordered rows, and a
  static caption — added to match a denser dashboard KPI style. */
 .rpt-kpi-subtitle{font-size:12px;color:var(--dim);margin-top:.15rem}
 .rpt-kpi-up{color:var(--good);font-weight:600}
 .rpt-kpi-down{color:var(--danger);font-weight:600}
 .rpt-kpi-caption{font-size:11.5px;color:var(--faint);margin-top:.4rem;line-height:1.5}
 .rpt-kpi-extra-row{display:flex;justify-content:space-between;align-items:baseline;
  margin-top:.5rem;padding-top:.5rem;border-top:1px solid var(--line-soft);font-size:13px}
 .rpt-kpi-extra-row span:first-child{color:var(--dim)}
 .rpt-kpi-extra-row span:last-child{color:var(--fg);font-weight:600;font-variant-numeric:tabular-nums;font-family:var(--mono)}
 .rpt-kpi-headline{margin-bottom:.2rem}
 .rpt-chart-wrap{margin:0 0 1rem;padding:.75rem .5rem .25rem;background:var(--panel);
  border:1px solid var(--line);border-radius:6px;overflow-x:auto;
  box-shadow:0 1px 2px rgba(16,24,40,.05)}
 .rpt-chart{display:block;max-height:260px}
 .rpt-chart-axis{stroke:var(--line);stroke-width:1}
 .rpt-chart-grid{stroke:var(--line-soft);stroke-width:1;stroke-dasharray:2 3}
 .rpt-chart-tick{fill:var(--faint);font:8px 'Consolas','Segoe UI',monospace}
 @media print{
  body{background:#fff}
  .rpt-masthead{-webkit-print-color-adjust:exact;print-color-adjust:exact}
  .rpt-chart-wrap,.rpt-kpi,.rpt-canvas-section-title{break-inside:avoid;page-break-inside:avoid}
  .rpt-chart-hint{display:none}
  .rpt-page-inner{padding-top:.75rem}
  .rpt-chart-wrap,.rpt-kpi{box-shadow:none}
  .rpt-chart-fc-band,.rpt-chart-legend-fc{-webkit-print-color-adjust:exact;print-color-adjust:exact}
  .rpt-thresh-table tr{break-inside:avoid;page-break-inside:avoid}
 }
 /* Multi-measure line chart. Each style differs by pattern and point shape as well as colour. */
 .rpt-chart-ml{stroke-linejoin:round;stroke-linecap:round}
 .rpt-chart-ml-actual{stroke:var(--accent);stroke-width:2.5}
 .rpt-chart-ml-plan{stroke:var(--plan);stroke-width:1.5}
 .rpt-chart-ml-forecast{stroke:var(--forecast);stroke-width:2;stroke-dasharray:6 4}
 .rpt-chart-ml-join{stroke-width:1.5;opacity:.7}
 .rpt-chart-mp-actual{fill:var(--accent)}
 .rpt-chart-mp-plan{fill:var(--plan)}
 .rpt-chart-mp-forecast{fill:var(--panel);stroke:var(--forecast);stroke-width:1.75}
 .rpt-chart-fc-band{fill:var(--forecast-band)}
 .rpt-chart-fc-edge{stroke:var(--forecast);stroke-width:1;stroke-dasharray:2 3}
 .rpt-chart-fc-lbl{fill:var(--forecast);font:600 8px var(--sans)}
 /* A dense multi-measure chart: it fills the card's width, and its text is sized here (viewBox units), larger on a narrow screen where the whole chart is scaled down. */
 .rpt-chart-wide{width:100%;max-height:340px}
 .rpt-chart-wide text{font-size:10.5px}
 @media (max-width:600px){.rpt-chart-wide text{font-size:15px}}
 .rpt-chart-bar{fill:var(--accent)}
 .rpt-chart-bar-max{fill:var(--danger)}
 .rpt-chart-line{stroke:var(--accent);stroke-width:2}
 .rpt-chart-pt{fill:var(--accent)}
 /* recipe highlights: after every default bar/point fill so they win, whatever the chart type */
 .rpt-hl-yellow{fill:var(--hl-yellow)} .rpt-hl-orange{fill:var(--hl-orange)} .rpt-hl-red{fill:var(--hl-red)}
 .rpt-hl-green{fill:var(--hl-green)} .rpt-hl-blue{fill:var(--hl-blue)} .rpt-hl-gray{fill:var(--hl-gray)}
 .rpt-chart-val{fill:var(--dim);font:600 8px 'Consolas','Segoe UI',monospace}
 .rpt-chart-lbl{fill:var(--faint);font:8px "Segoe UI",system-ui,sans-serif}
 .rpt-chart-seg-val{fill:#fff;font:600 9px 'Consolas','Segoe UI',monospace}
 .rpt-chart-overlay-line{stroke:var(--fg);stroke-width:2;stroke-dasharray:5 4}
 .rpt-chart-overlay-pt{fill:var(--panel);stroke:var(--fg);stroke-width:1.5}
 .rpt-chart-overlay2-line{stroke:var(--accent);stroke-width:2}
 .rpt-chart-overlay2-pt{fill:var(--accent)}
 .rpt-chart-lbl2{fill:var(--faint);font:8px "Segoe UI",system-ui,sans-serif}
 .rpt-kpi-bucketbar{height:6px;border-radius:3px;overflow:hidden;display:flex;
  background:var(--line);margin:.4rem 0}
 .rpt-kpi-bucketbar span{height:100%}
 .rpt-kpi-spark-wrap{margin:.3rem 0 .1rem}
 .rpt-kpi-spark{display:block}
 .rpt-kpi-line-spark{display:inline-flex;align-items:center;margin-left:.5rem;vertical-align:middle}
 .rpt-kpi-line-spark .rpt-kpi-spark{width:44px;height:16px}
 .rpt-kpi-spark-area{fill:var(--accent);opacity:.12;stroke:none}
 .rpt-kpi-spark-line{fill:none;stroke:var(--accent);stroke-width:1.4}
 .rpt-kpi-spark-dot{fill:var(--accent)}
 .rpt-kpi-breakdown{padding:.85rem 1rem 1rem}
 .rpt-kpi-brk-row{display:grid;grid-template-columns:14px 1fr auto auto auto;gap:.5rem;align-items:center;padding:.25rem 0;font-size:12.5px}
 .rpt-kpi-brk-dot{width:9px;height:9px;border-radius:50%;display:inline-block}
 .rpt-kpi-brk-label{color:var(--fg)}
 .rpt-kpi-brk-spark{display:inline-flex;align-items:center}
 .rpt-kpi-brk-spark .rpt-kpi-spark{width:44px;height:16px}
 .rpt-kpi-brk-count{color:var(--dim);text-align:right;font-variant-numeric:tabular-nums;font-family:var(--mono)}
 .rpt-kpi-brk-val{color:var(--fg);font-weight:600;text-align:right;font-variant-numeric:tabular-nums;font-family:var(--mono)}
 .rpt-thresh-table{width:100%;border-collapse:collapse;font-size:13px}
 .rpt-thresh-table th{text-align:left;padding:.45rem .6rem;border-bottom:1px solid var(--line);
  color:var(--dim);font-size:12px;font-weight:600;white-space:nowrap}
 .rpt-thresh-table td{padding:.4rem .6rem;border-bottom:1px solid var(--line-soft)}
 .rpt-thresh-table tbody tr:last-child td{border-bottom:none}
 /* The first column is the label; every other column holds figures, so they line up on the right. */
 .rpt-thresh-table th:not(:first-child),.rpt-thresh-table td:not(:first-child){text-align:right;font-variant-numeric:tabular-nums}
 .rpt-thresh-table td:first-child{white-space:nowrap}
 .rpt-thresh-good{border-left:3px solid var(--good)}
 .rpt-thresh-warn{border-left:3px solid var(--warn)}
 .rpt-thresh-bad{border-left:3px solid var(--danger)}
 .rpt-empty{color:var(--faint);font-style:italic;font-size:13px;padding:.4rem 0}
 .rpt-thresh-more{margin-top:.3rem}
 .rpt-thresh-more>summary{cursor:pointer;color:var(--dim);font-size:12px;padding:.3rem 0;list-style:none}
 .rpt-thresh-more>summary::-webkit-details-marker{display:none}
 .rpt-thresh-more>summary::before{content:"▸ ";display:inline-block}
 .rpt-thresh-more[open]>summary::before{content:"▾ "}
 .rpt-thresh-more>summary:hover{color:var(--fg)}
 .rpt-chart-hint{color:var(--faint);font-size:11px;font-style:italic;margin-top:.3rem}
 .rpt-rankcard-row{display:grid;grid-template-columns:150px 70px 1fr 72px;align-items:center;gap:12px;padding:7px 4px}
 .rpt-rankcard-row-margin{grid-template-columns:150px 70px 1fr 52px 72px}
 .rpt-rankcard-row+.rpt-rankcard-row{border-top:1px solid var(--border)}
 .rpt-rankcard-label{font-size:12px;font-weight:600;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
 .rpt-rankcard-spark svg{width:70px;height:20px;display:block}
 .rpt-rankcard-track{position:relative;height:10px;border-radius:5px;background:var(--band,rgba(127,127,127,.15));overflow:hidden}
 .rpt-rankcard-fill{position:absolute;top:0;bottom:0;border-radius:5px}
 .rpt-rankcard-margin{font-size:12px;font-weight:700;text-align:right;font-variant-numeric:tabular-nums;white-space:nowrap}
 .rpt-rankcard-margin.good{color:var(--good)}
 .rpt-rankcard-margin.danger{color:var(--danger)}
 .rpt-rankcard-val{font-size:12px;font-weight:600;text-align:right;font-variant-numeric:tabular-nums;white-space:nowrap}
 .rpt-treemap{display:flex;gap:3px;width:100%}
 .rpt-treemap-grid{display:grid;gap:3px}
 .rpt-treemap-tile{display:flex;flex-direction:column;justify-content:flex-end;
  padding:.6rem .7rem;border-radius:4px;color:#fff;overflow:hidden;min-width:0;
  min-height:0;height:100%;box-sizing:border-box}
 .rpt-treemap-pct{font-size:19px;font-weight:600;font-variant-numeric:tabular-nums}
 .rpt-treemap-label{font-size:12.5px;font-weight:600;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
 .rpt-treemap-val{font-size:10.5px;opacity:.85;font-variant-numeric:tabular-nums;font-family:var(--mono)}
.rpt-pie{display:flex;align-items:center;gap:24px;flex-wrap:wrap}
 .rpt-pie-svg{width:220px;height:220px;flex:none}
 .rpt-pie-slice{stroke:var(--panel);stroke-width:2}
 .rpt-pie-hole{fill:var(--panel)}
 .rpt-pie-total{font-size:20px;font-weight:600;fill:var(--fg);font-variant-numeric:tabular-nums}
 .rpt-pie-total-label{font-size:11px;fill:var(--dim);opacity:.8}
 .rpt-pie-legend{list-style:none;margin:0;padding:0;display:flex;flex-direction:column;gap:6px;min-width:180px;flex:1}
 .rpt-pie-legend li{display:flex;align-items:center;gap:8px;font-size:12.5px}
 .rpt-pie-dot{width:10px;height:10px;border-radius:50%;flex:none}
 .rpt-pie-label{font-weight:600;min-width:0;overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
 .rpt-pie-val{margin-left:auto;font-variant-numeric:tabular-nums;font-family:var(--mono);font-size:11.5px;opacity:.85}
 .rpt-heatmatrix{border-collapse:collapse;width:100%;font-size:11.5px;font-variant-numeric:tabular-nums;font-family:var(--mono)}
 .rpt-heatmatrix th,.rpt-heatmatrix td{padding:.45rem .55rem;text-align:right;white-space:nowrap}
 .rpt-heatmatrix thead th{color:var(--dim);font-size:11px;font-weight:600;border-bottom:1px solid var(--line);font-family:"Segoe UI",system-ui,sans-serif}
 .rpt-gauge-wrap{display:flex;flex-direction:column;align-items:center;gap:.4rem}
 .rpt-gauge{width:100%;max-width:260px;height:auto}
 .rpt-gauge-labels{display:flex;justify-content:space-between;width:100%;max-width:260px}
 .rpt-gauge-label-left,.rpt-gauge-label-right{display:flex;flex-direction:column}
 .rpt-gauge-label-right{align-items:flex-end;text-align:right}
 .rpt-gauge-label-tag{font-size:11px;color:var(--dim)}
 .rpt-gauge-label-val{font-size:18px;font-weight:700;font-variant-numeric:tabular-nums}
 .rpt-heatmatrix thead th:first-child,.rpt-heatmatrix tbody th{text-align:left}
 .rpt-heatmatrix tbody th{color:var(--fg);font-weight:600;font-size:12px;font-family:"Segoe UI",system-ui,sans-serif}
 .rpt-heatmatrix tfoot{border-top:1px solid var(--line);font-weight:600}
 .rpt-heatmatrix tfoot th{text-align:left;font-family:"Segoe UI",system-ui,sans-serif}
 .rpt-heatmatrix-total{font-weight:600}
 .rpt-callout{list-style:none;margin:0;padding:0;display:flex;flex-direction:column;gap:.1rem}
 .rpt-callout-row{display:grid;grid-template-columns:20px 1fr auto;gap:.6rem;align-items:center;
  padding:.4rem .2rem;font-size:13px;border-bottom:1px solid var(--line-soft)}
 .rpt-callout-row:last-child{border-bottom:none}
 .rpt-callout-rank{color:var(--faint);font-size:11px;font-weight:600;text-align:right;font-family:var(--mono)}
 .rpt-callout-label{color:var(--fg)}
 .rpt-callout-val{font-weight:600;text-align:right;font-variant-numeric:tabular-nums;
  display:flex;align-items:center;justify-content:flex-end;gap:.3rem;font-family:var(--mono)}
 .rpt-callout-up{color:var(--good)}
 .rpt-callout-down{color:var(--danger)}
""";
}
