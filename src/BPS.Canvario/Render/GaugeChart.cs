using System.Globalization;
using System.Linq;
using System.Text;
using static BPS.Canvario.CanvasHtml;

namespace BPS.Canvario;

/// <summary>A half-circle gauge for a flat Kpi: Actual (needle) against PlanValue, whatever <see cref="CanvasLeafQuery.PlanMeasure"/> points at.
/// INVARIANT: the LABEL travels with the data, so a gauge never claims "Budget" for a number that is last month's actual.
/// Reuses the PrimaryValue/PlanValue/PlanLabel pair of <see cref="CanvasPage.RenderKpiValues"/>'s "X% to plan" subtitle; no new query builder or recipe field beyond RenderAs.
/// SEE: docs/decisions/canvas-library.md</summary>
public static class GaugeChart
{
    /// <summary>A gauge's needle position and banding both need a positive scale to sit
    /// on — same "no honest reading for a negative" guardrail TreemapChart's area and
    /// HeatMatrixChart's shade already apply, and PlanValue (whether Budget or Prior
    /// Period) has to exist or there is nothing to compare the needle against. Falls back
    /// to the ordinary flat-Kpi card, silently, exactly like every other RenderAs
    /// guardrail in this file.</summary>
    public static bool CanRender(double? actual, double? plan) =>
        actual is { } a && plan is { } p && a >= 0 && p > 0;

    /// <summary>Three equal red/amber/green bands across [0, scale] — a NEUTRAL
    /// low-to-high reading, not a "good/bad" one, for the same reason RenderPctToPlan's
    /// own to-plan coloring is neutral: this schema cannot know whether the measure is
    /// one you want ahead of the comparison figure (revenue, units) or behind it (a
    /// cost). The needle's own position relative to Plan is what conveys "ahead/behind";
    /// the bands just make the dial readable at a glance.</summary>
    public static string Render(double actual, double plan, string? planLabel, string valueText, string planValueText)
    {
        if (!CanRender(actual, plan)) return "";

        var scale = Math.Max(actual, plan) * 1.15;
        if (scale <= 0) return "";

        const double cx = 150, cy = 130, r = 110;
        static (double X, double Y) PointOnArc(double cx, double cy, double r, double fractionOfHalfCircle)
        {
            var angle = Math.PI - fractionOfHalfCircle * Math.PI; // 180deg (left) -> 0deg (right)
            return (cx + r * Math.Cos(angle), cy - r * Math.Sin(angle));
        }
        string Arc(double fromFrac, double toFrac, string color)
        {
            var (x1, y1) = PointOnArc(cx, cy, r, fromFrac);
            var (x2, y2) = PointOnArc(cx, cy, r, toFrac);
            return $"""<path d="M {F(x1)} {F(y1)} A {F(r)} {F(r)} 0 0 1 {F(x2)} {F(y2)}" stroke="{color}" stroke-width="22" fill="none" stroke-linecap="butt"/>""";
        }

        var bands = Arc(0, 1.0 / 3, "var(--danger)") + Arc(1.0 / 3, 2.0 / 3, "var(--warn)") + Arc(2.0 / 3, 1, "var(--good)");

        var needleFrac = Math.Clamp(actual / scale, 0, 1);
        var (nx, ny) = PointOnArc(cx, cy, r - 30, needleFrac);
        var needle = $"""<line x1="{F(cx)}" y1="{F(cy)}" x2="{F(nx)}" y2="{F(ny)}" stroke="var(--fg)" stroke-width="4" stroke-linecap="round"/><circle cx="{F(cx)}" cy="{F(cy)}" r="6" fill="var(--fg)"/>""";

        var svg = $"""
            <svg class="rpt-gauge" viewBox="0 0 300 150" xmlns="http://www.w3.org/2000/svg">
             {bands}{needle}
            </svg>
            """;

        return $"""
            <div class="rpt-gauge-wrap">
             {svg}
             <div class="rpt-gauge-labels">
              <div class="rpt-gauge-label-left"><span class="rpt-gauge-label-tag">Actual</span><span class="rpt-gauge-label-val">{H(valueText)}</span></div>
              <div class="rpt-gauge-label-right"><span class="rpt-gauge-label-tag">{H(planLabel ?? "Plan")}</span><span class="rpt-gauge-label-val">{H(planValueText)}</span></div>
             </div>
            </div>
            """;
    }

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>A stacked bar chart with an optional line overlay (the combo). Same geometry family as <see cref="BarChart"/>/<see cref="LineChart"/>
/// (shared viewBox, padding, CSS classes) so a Bar, a Line and this combo read as one visual language.
/// SEE: docs/decisions/canvas-library.md</summary>
public static class StackedComboChart
{
    // Known semantic names map to this app's own good/warn/danger tokens (the same ones the
    // usage-page outcome bar and DAX Review badges already use) rather than an arbitrary
    // palette color, so "Green"/"Yellow"/"Red" data reads with the SAME meaning as every other
    // green/yellow/red in this product. Anything else falls through to the categorical list.
    private static readonly Dictionary<string, string> NamedColors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["green"] = "var(--good)", ["good"] = "var(--good)",
        ["yellow"] = "var(--warn)", ["amber"] = "var(--warn)", ["warn"] = "var(--warn)", ["warning"] = "var(--warn)",
        ["red"] = "var(--danger)", ["bad"] = "var(--danger)", ["danger"] = "var(--danger)",
    };

    private static readonly string[] CategoricalPalette =
        { "var(--accent)", "#8e6bb0", "#3a9188", "#c07a3a", "#6b7b86" };

    private static string ColorFor(string seriesName, int indexAmongUnnamed) =>
        NamedColors.TryGetValue(seriesName.Trim(), out var known)
            ? known
            : CategoricalPalette[indexAmongUnnamed % CategoricalPalette.Length];

    /// <summary>SVG-fill-only substitution: the "danger"/red named color gets the
    /// diagonal-hatch pattern this chart's own &lt;defs&gt; declares (see Render), so a
    /// red-green colorblind viewer has a second cue beyond hue. Deliberately NOT folded
    /// into <see cref="ColorFor"/>/<see cref="ColorForCategory"/> — those are also used
    /// as plain CSS `background:` values (e.g. a KPI breakdown row's dot), where an SVG
    /// pattern url() reference doesn't work; this stays scoped to actual SVG fill
    /// attributes inside THIS chart's own document.</summary>
    private static string SvgFill(string color) => color == "var(--danger)" ? "url(#rpt-pat-danger)" : color;

    /// <summary>Public single-name lookup for a standalone swatch (e.g. a KPI breakdown
    /// card's row dot) that isn't drawing a whole chart's series list and so has no
    /// "index among unnamed series" to hand <see cref="ColorFor"/> — falls back to a
    /// deterministic hash pick from the same categorical palette instead.</summary>
    public static string ColorForCategory(string name) =>
        NamedColors.TryGetValue(name.Trim(), out var known)
            ? known
            : CategoricalPalette[(int)(StableHash(name) % (uint)CategoricalPalette.Length)];

    // FNV-1a: string.GetHashCode differs per process, so a category would change color between the viewer and the scheduler.
    private static uint StableHash(string s)
    {
        var h = 2166136261u;
        foreach (var c in s) h = (h ^ c) * 16777619u;
        return h;
    }

    /// <summary>Same series-&gt;color assignment <see cref="Render"/> uses internally,
    /// exposed so a caller (CanvasPage, building the chart-card's HTML legend above the
    /// SVG rather than inside it) can label the same colors the bars themselves use,
    /// without re-deriving the "named RAG color first, else categorical-by-index" rule
    /// in a second place. Moved out of the SVG live — a legend baked into the chart
    /// image couldn't sit next to the card's title the way every other Canvas chart
    /// card's header does.</summary>
    public static IReadOnlyList<(string Name, string Color)> SeriesColors(
        IReadOnlyList<(string SeriesName, IReadOnlyList<double> Values)>? series)
    {
        var seriesList = series ?? Array.Empty<(string, IReadOnlyList<double>)>();
        var unnamedIdx = 0;
        return seriesList.Select(s =>
        {
            var color = NamedColors.ContainsKey(s.SeriesName.Trim()) ? ColorFor(s.SeriesName, 0) : ColorFor(s.SeriesName, unnamedIdx++);
            return (s.SeriesName, color);
        }).ToList();
    }

    public static string Render(
        IReadOnlyList<string> categories,
        IReadOnlyList<(string SeriesName, IReadOnlyList<double> Values)>? series,
        IReadOnlyList<double>? overlayLine,
        string? overlayLabel,
        IReadOnlyList<double>? overlay2Line = null,
        string? overlay2Label = null)
    {
        if (categories.Count == 0) return "";
        var seriesList = series ?? Array.Empty<(string, IReadOnlyList<double>)>();
        var hasOverlay2 = overlay2Line is { Count: > 0 };

        const double barW = 34, gap = 14, chartH = 190, leftPad = 8, topPad = 26, labelH = 46;
        var rightPad = hasOverlay2 ? 30.0 : leftPad;
        // Only positive segments are drawn, so the total and the axis max count only those.
        var stackTotals = categories.Select((_, i) => seriesList.Sum(s => i < s.Values.Count ? Math.Max(0, s.Values[i]) : 0)).ToList();
        var overlayMax = overlayLine is { Count: > 0 } ov ? ov.Max() : 0;
        var max = Math.Max(1, Math.Max(stackTotals.Count > 0 ? stackTotals.Max() : 0, overlayMax));

        var width = leftPad + rightPad + categories.Count * (barW + gap);
        // No legendH here any more — the legend moved to an HTML row in the chart card's
        // header (see CanvasPage.RenderChart/BuildChartLegendHtml), next to the title,
        // instead of being baked into the bottom of this SVG.
        var height = topPad + chartH + labelH;

        double Y(double v) => topPad + chartH - v / max * chartH;
        // Overlay2 is always a secondary 0-100% axis (e.g. a margin %) — a genuinely
        // independent scale from the bars' own $ range, not another value squeezed onto Y.
        double Y2(double v) => topPad + chartH - v / 100.0 * chartH;

        var sb = new StringBuilder();
        sb.Append($"""<svg viewBox="0 0 {F(width)} {F(height)}" xmlns="http://www.w3.org/2000/svg" class="rpt-chart">""");
        // WHY: diagonal hatch for the "danger"/red segments only; RAG red/green relies on hue alone, which a red-green colorblind viewer cannot tell apart.
        // Green/yellow stay solid (texturing every segment is noise). Always emitted, even unused: defs cost nothing.
        sb.Append("""
            <defs><pattern id="rpt-pat-danger" width="6" height="6" patternUnits="userSpaceOnUse" patternTransform="rotate(45)">
             <rect width="6" height="6" fill="var(--danger)" /><line x1="0" y1="0" x2="0" y2="6" stroke="#fff" stroke-opacity=".5" stroke-width="1.5" />
            </pattern></defs>
            """);
        sb.Append($"""<line x1="{F(leftPad)}" y1="{F(Y(0))}" x2="{F(width - rightPad)}" y2="{F(Y(0))}" class="rpt-chart-axis" />""");

        // Assign colors up front so the HTML legend (built separately by CanvasPage from
        // SeriesColors, same method) and the bars agree on which color is which series.
        var seriesColors = SeriesColors(series);

        var x = leftPad;
        var rotateLabels = categories.Count > 16;
        for (var i = 0; i < categories.Count; i++)
        {
            var yCursor = Y(0);
            for (var s = 0; s < seriesList.Count; s++)
            {
                var v = i < seriesList[s].Values.Count ? seriesList[s].Values[i] : 0;
                if (v <= 0) continue;
                var barH = v / max * chartH;
                var segY = yCursor - barH;
                sb.Append($"""<rect x="{F(x)}" y="{F(segY)}" width="{F(barW)}" height="{F(Math.Max(barH, 1))}" fill="{SvgFill(seriesColors[s].Color)}"><title>{H(categories[i])} — {H(seriesList[s].SeriesName)}: {H(FormatValue(v))}</title></rect>""");
                if (categories.Count <= 12 && barH >= 13)
                    sb.Append($"""<text x="{F(x + barW / 2)}" y="{F(segY + barH / 2 + 3)}" class="rpt-chart-seg-val" text-anchor="middle">{H(FormatValue(v))}</text>""");
                yCursor = segY;
            }

            // Bar TOTAL (sum of every series' segment), shown above the stack's top edge —
            // matches the per-category segment values already shown inside each segment; a
            // viewer scanning a RAG-stacked bar reads the total at a glance the same way the
            // per-segment breakdown reads at a glance. Only drawn when a total actually differs
            // from a single segment's own label (i.e. more than one non-zero segment), so a
            // one-series plain-colored bar doesn't get a redundant duplicate label.
            var nonZeroSegs = seriesList.Count(s => i < s.Values.Count && s.Values[i] > 0);
            if (categories.Count <= 12 && nonZeroSegs > 1)
            {
                var total = stackTotals[i];
                sb.Append($"""<text x="{F(x + barW / 2)}" y="{F(yCursor - 8)}" class="rpt-chart-val" text-anchor="middle">{H(FormatValue(total))}</text>""");
            }

            var lx = x + barW / 2;
            var ly = topPad + chartH + 14;
            var text = categories[i].Length > 14 ? categories[i][..14] + "…" : categories[i];
            sb.Append(rotateLabels
                ? $"""<text x="{F(lx)}" y="{F(ly)}" class="rpt-chart-lbl" text-anchor="end" transform="rotate(-55 {F(lx)} {F(ly)})">{H(text)}<title>{H(categories[i])}</title></text>"""
                : $"""<text x="{F(lx)}" y="{F(ly)}" class="rpt-chart-lbl" text-anchor="middle">{H(text)}<title>{H(categories[i])}</title></text>""");

            x += barW + gap;
        }

        if (overlayLine is { Count: > 0 })
        {
            var path = new StringBuilder("M ");
            for (var i = 0; i < categories.Count && i < overlayLine.Count; i++)
            {
                if (i > 0) path.Append(" L ");
                path.Append(F(leftPad + i * (barW + gap) + barW / 2)).Append(' ').Append(F(Y(overlayLine[i])));
            }
            sb.Append($"""<path d="{path}" class="rpt-chart-overlay-line" fill="none" />""");
            for (var i = 0; i < categories.Count && i < overlayLine.Count; i++)
            {
                var px = leftPad + i * (barW + gap) + barW / 2;
                sb.Append($"""<circle cx="{F(px)}" cy="{F(Y(overlayLine[i]))}" r="2.5" class="rpt-chart-overlay-pt"><title>{H(overlayLabel ?? "Overlay")} — {H(categories[i])}: {H(FormatValue(overlayLine[i]))}</title></circle>""");
            }
        }

        if (hasOverlay2)
        {
            var path2 = new StringBuilder("M ");
            for (var i = 0; i < categories.Count && i < overlay2Line!.Count; i++)
            {
                if (i > 0) path2.Append(" L ");
                path2.Append(F(leftPad + i * (barW + gap) + barW / 2)).Append(' ').Append(F(Y2(overlay2Line[i])));
            }
            sb.Append($"""<path d="{path2}" class="rpt-chart-overlay2-line" fill="none" />""");
            for (var i = 0; i < categories.Count && i < overlay2Line!.Count; i++)
            {
                var px = leftPad + i * (barW + gap) + barW / 2;
                sb.Append($"""<circle cx="{F(px)}" cy="{F(Y2(overlay2Line[i]))}" r="2.5" class="rpt-chart-overlay2-pt"><title>{H(overlay2Label ?? "Overlay 2")} — {H(categories[i])}: {F(overlay2Line[i])}%</title></circle>""");
            }

            var rightAxisX = width - rightPad;
            foreach (var pct in new[] { 0, 25, 50, 75, 100 })
                sb.Append($"""<text x="{F(rightAxisX + 4)}" y="{F(Y2(pct) + 3)}" class="rpt-chart-lbl2">{pct}%</text>""");
        }

        sb.Append("</svg>");
        return sb.ToString();
    }

    private static string FormatValue(double v) =>
        Math.Abs(v) >= 1000 ? FormattableString.Invariant($"{v / 1000:0.#}K") : v.ToString("0.#", CultureInfo.InvariantCulture);

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>
/// A plain HTML table with value-based color bands on one column — the Canvas recipe
/// schema's `LeafFormat.Thresholds` ("the highest matching threshold wins"), reused
/// here verbatim rather than inventing a different coloring rule. Covers the plan's
/// `Table`/`Matrix` block types; a real crosstab (two dimensions) is just a table with
/// more columns, not a different renderer.
/// </summary>
public static class ThresholdTable
{
    /// <summary>One color band: rows whose value is &gt;= <see cref="At"/> get
    /// <see cref="CssClass"/> — the LAST matching (highest) threshold wins.</summary>
    public sealed record Threshold(double At, string CssClass);

    /// <summary>Rows beyond <paramref name="visibleRowCap"/> render into a native <c>&lt;details&gt;</c> fold instead of being dropped.
    /// WHY: a no-client-JS report has no sort/search/pagination, so the only alternatives were one huge page or silently truncated data.
    /// The fold keeps every row reachable and says exactly how many are behind it.</summary>
    public static string Render(
        IReadOnlyList<string> columns,
        IReadOnlyList<IReadOnlyList<string>> rows,
        int valueColumnIndex,
        IReadOnlyList<Threshold>? thresholds = null,
        int? visibleRowCap = null)
    {
        if (columns.Count == 0 || rows.Count == 0) return "";

        if (visibleRowCap is { } cap && cap > 0 && rows.Count > cap)
        {
            var visible = RenderTable(columns, rows.Take(cap).ToList(), valueColumnIndex, thresholds);
            var rest = RenderTable(columns, rows.Skip(cap).ToList(), valueColumnIndex, thresholds);
            var hiddenCount = rows.Count - cap;
            return $"""{visible}<details class="rpt-thresh-more"><summary>Show {hiddenCount} more row{(hiddenCount == 1 ? "" : "s")} (of {rows.Count} total)</summary>{rest}</details>""";
        }

        return RenderTable(columns, rows, valueColumnIndex, thresholds);
    }

    private static string RenderTable(
        IReadOnlyList<string> columns,
        IReadOnlyList<IReadOnlyList<string>> rows,
        int valueColumnIndex,
        IReadOnlyList<Threshold>? thresholds)
    {
        var sb = new StringBuilder();
        sb.Append("""<table class="rpt-thresh-table">""");
        sb.Append("<thead><tr>");
        foreach (var col in columns) sb.Append($"<th>{H(col)}</th>");
        sb.Append("</tr></thead><tbody>");

        foreach (var row in rows)
        {
            var rowClass = "";
            if (thresholds is { Count: > 0 } && valueColumnIndex < row.Count
                && RankedCallout.TryParseDisplayed(row[valueColumnIndex] ?? "", out var v))
            {
                // Sort by At first — the highest MATCHING threshold must win regardless of
                // what order the recipe author listed them in (a plain loop that just
                // overwrites rowClass silently picks "last in the array" instead of
                // "highest value" whenever thresholds aren't already sorted ascending).
                foreach (var t in thresholds.OrderBy(t => t.At))
                    if (v >= t.At) rowClass = t.CssClass;
            }

            var safeClass = CanvasCss.SafeCssClass(rowClass);   // recipe text inside an attribute (R3)
            sb.Append(safeClass.Length > 0 ? $"""<tr class="{safeClass}">""" : "<tr>");
            for (var c = 0; c < columns.Count; c++)
                sb.Append($"<td>{H(c < row.Count ? row[c] : "")}</td>");
            sb.Append("</tr>");
        }

        sb.Append("</tbody></table>");
        return sb.ToString();
    }
}

/// <summary>
/// A compact ranked list for a Table/Matrix leaf — RenderAs=="callout", the Table
/// shape's sibling to ProportionalBar/TreemapChart: same SAME (dimension, Value) rows
/// ThresholdTable already renders from (see CanvasResultShaper.ShapeTable), drawn a
/// second way — no new query, no new shaping. The rows arrive PRE-RANKED (the recipe's
/// own Sort/SortDir/Limit already ordered and capped them server-side); this renderer
/// only draws rank badges and a signed ▲/▼ on the value, it never re-sorts or re-filters.
/// Deliberately Table-only (not a general "any table can be a callout" thing): a callout
/// reads well only for a genuinely SHORT, single-value-per-row list — a multi-column
/// crosstab has nothing a rank badge would clarify.
/// </summary>
public static class RankedCallout
{
    /// <summary>A callout reads as "the top few," not a data dump — cap matches
    /// SparklineChart/ProportionalBar's own "guardrail, not a UI limit" posture: past
    /// this many rows the compact list stops being scannable and a real table is the
    /// honest presentation instead.</summary>
    public const int MaxRows = 15;

    public static bool CanRender(IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyList<string>> rows, int valueColumnIndex) =>
        columns.Count == 2
        && valueColumnIndex is 0 or 1
        && rows.Count is > 0 and <= MaxRows
        && rows.All(r => r.Count == 2 && TryParseDisplayed(r[valueColumnIndex], out _));

    /// <summary>Reads a Table value back as a number AFTER CanvasResultShaper formatted it for
    /// display — thousands separators ("18,625") and, for valueType "money", "$" plus K/M/B
    /// scaling ("-$4.2K"). A plain invariant parse rejected every formatted value, so CanRender
    /// failed and a callout silently rendered as an ordinary table. Only the sign and "is it a
    /// number" matter here; the displayed text itself is what gets drawn.</summary>
    internal static bool TryParseDisplayed(string s, out double value)
    {
        var t = s.Replace(",", "").Replace("$", "").Replace(" ", "").Trim();
        var scale = 1d;
        if (t.Length > 1)
        {
            scale = char.ToUpperInvariant(t[^1]) switch { 'K' => 1e3, 'M' => 1e6, 'B' => 1e9, _ => 1d };
            if (scale != 1d) t = t[..^1];
        }
        var ok = double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var n);
        value = n * scale;
        return ok;
    }

    public static string Render(IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyList<string>> rows, int valueColumnIndex)
    {
        if (!CanRender(columns, rows, valueColumnIndex)) return "";
        var labelColumnIndex = valueColumnIndex == 0 ? 1 : 0;

        var sb = new StringBuilder();
        sb.Append("""<ol class="rpt-callout">""");
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            TryParseDisplayed(row[valueColumnIndex], out var value);
            // A signed value reads as a mover (a delta, a change) — an unsigned one (e.g.
            // plain revenue) gets no arrow at all rather than a misleading "▲ 18705.9" on
            // every single row. CanRender doesn't require a mix of signs; this just adapts
            // per row.
            var arrow = value > 0 ? """<span class="rpt-callout-up">▲</span>"""
                : value < 0 ? """<span class="rpt-callout-down">▼</span>"""
                : "";
            sb.Append($"""
                <li class="rpt-callout-row">
                 <span class="rpt-callout-rank">{i + 1}</span>
                 <span class="rpt-callout-label">{H(row[labelColumnIndex])}</span>
                 <span class="rpt-callout-val">{arrow}{H(row[valueColumnIndex])}</span>
                </li>
                """);
        }
        sb.Append("</ol>");
        return sb.ToString();
    }
}
