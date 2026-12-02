using System.Globalization;
using System.Linq;
using System.Text;
using static BPS.Canvario.CanvasHtml;

namespace BPS.Canvario;

/// <summary>Several lines over one axis (actual, plan, forecast), with an optional shaded forecast window. Same geometry family as <see cref="LineChart"/>; static SVG, no script.
/// INVARIANT: a null value is a gap: the line breaks there and no point is drawn. Nothing is interpolated and nothing reads as zero.
/// INVARIANT: each style differs by line pattern and point shape as well as colour, and the window carries the word "Forecast", so the chart reads without colour.</summary>
public static class MultiLineChart
{
    /// <summary>Value labels are drawn on forecast points only while there are at most this many, so they never crowd.</summary>
    internal const int MaxForecastValueLabels = 8;

    /// <summary>More buckets than this draw on LineChart's fixed-width canvas with its larger text and thinned axis labels.</summary>
    internal const int DenseAbove = 12;

    /// <summary>Fixed viewBox width of a dense chart: wide enough to fill a full-width card on a desktop without growing tall.</summary>
    internal const double WideWidth = 760;

    /// <param name="forecastFromIndex">Index of the first forecast category; the window runs from halfway between it and the category before, to the right edge. Null = no window.</param>
    public static string Render(IReadOnlyList<string> categories, IReadOnlyList<CanvasLineSeries> series, int? forecastFromIndex = null)
    {
        var n = categories.Count;
        var present = series.SelectMany(s => s.Values.Take(n)).Where(v => v is not null).Select(v => v!.Value).ToList();
        if (n < 2 || present.Count == 0) return "";

        // WHY a lower limit than LineChart: several lines plus the forecast labels need the larger text of the fixed-width canvas sooner, or a phone shows axis text about 3px tall.
        // INVARIANT: a dense chart sets no font size in the markup. The page's .rpt-chart-wide rules size its text, larger on a narrow screen, and the paddings below leave room for that larger size.
        var dense = n > DenseAbove;
        var chartH = dense ? 230.0 : 170.0;
        var leftPad = dense ? 48.0 : 40.0;
        var topPad = dense ? 30.0 : 24.0;
        var labelH = dense ? 34.0 : 46.0;
        var rightPad = dense ? 44.0 : 28.0;
        var (min, max, ticks) = ChartAxis.Nice(present.Min(), present.Max());
        var range = max - min;
        var pointGap = dense ? (WideWidth - leftPad - rightPad) / (n - 1) : Math.Max(46.0, (LineChart.MinWidth - leftPad - rightPad) / (n - 1));
        var width = leftPad + rightPad + (n - 1) * pointGap;
        var height = topPad + chartH + labelH;
        var labelStep = dense ? (int)Math.Ceiling(n / 6.0) : 1;
        const string styleAttr = "";

        double X(int i) => leftPad + i * pointGap;
        double Y(double v) => topPad + chartH - (v - min) / range * chartH;
        double? At(CanvasLineSeries s, int i) => i >= 0 && i < s.Values.Count ? s.Values[i] : null;

        var sb = new StringBuilder();
        sb.Append($"""<svg viewBox="0 0 {F(width)} {F(height)}" xmlns="http://www.w3.org/2000/svg" class="{(dense ? "rpt-chart rpt-chart-wide" : "rpt-chart")}">""");

        // The forecast window sits under everything else, so the grid and the lines stay readable on top of it.
        if (forecastFromIndex is { } fc && fc >= 0 && fc < n)
        {
            var x0 = fc == 0 ? leftPad : (X(fc - 1) + X(fc)) / 2;
            var x1 = Math.Min(width, X(n - 1) + rightPad / 2);
            sb.Append($"""<rect x="{F(x0)}" y="{F(topPad)}" width="{F(x1 - x0)}" height="{F(chartH)}" class="rpt-chart-fc-band"><title>Forecast period, from {H(categories[fc])}</title></rect>""");
            sb.Append($"""<line x1="{F(x0)}" y1="{F(topPad)}" x2="{F(x0)}" y2="{F(topPad + chartH)}" class="rpt-chart-fc-edge" />""");
            sb.Append($"""<text x="{F(x0 + 4)}" y="{F(topPad - 6)}" class="rpt-chart-fc-lbl"{styleAttr}>Forecast</text>""");
        }

        ChartAxis.AppendGrid(sb, ticks, Y, leftPad, width - rightPad);
        sb.Append($"""<line x1="{F(leftPad)}" y1="{F(Y(0))}" x2="{F(width - rightPad)}" y2="{F(Y(0))}" class="rpt-chart-axis" />""");

        // Drawn plan first, forecast next, actual last, so the actual line is never hidden. The legend keeps the recipe's order.
        static int Layer(string style) => style switch { "plan" => 0, "forecast" => 1, _ => 2 };
        var ordered = series.OrderBy(s => Layer(s.Style)).ToList();
        var actual = series.FirstOrDefault(s => s.Style == "actual");

        foreach (var s in ordered)
        {
            var cls = CanvasCss.SafeCssClass(s.Style);
            var path = new StringBuilder();
            var open = false;
            for (var i = 0; i < n; i++)
            {
                if (At(s, i) is not { } v) { open = false; continue; }
                path.Append(open ? " L " : path.Length > 0 ? " M " : "M ").Append(F(X(i))).Append(' ').Append(F(Y(v)));
                open = true;
            }
            if (path.Length > 0)
                sb.Append($"""<path d="{path}" class="rpt-chart-ml rpt-chart-ml-{cls}" fill="none" />""");

            // A forecast that starts right after the last actual value is joined to it by a connector in the forecast's own style. It is a guide for the eye, not a value.
            if (s.Style == "forecast" && actual is not null)
            {
                var first = Enumerable.Range(0, n).FirstOrDefault(i => At(s, i) is not null, -1);
                if (first > 0 && At(s, first - 1) is null && At(actual, first - 1) is { } last)
                    sb.Append($"""<path d="M {F(X(first - 1))} {F(Y(last))} L {F(X(first))} {F(Y(At(s, first)!.Value))}" class="rpt-chart-ml rpt-chart-ml-{cls} rpt-chart-ml-join" fill="none" />""");
            }
        }

        var forecastPoints = series.Where(s => s.Style == "forecast").Sum(s => s.Values.Take(n).Count(v => v is not null));
        foreach (var s in ordered)
        {
            var cls = CanvasCss.SafeCssClass(s.Style);
            var r = s.Style == "plan" ? "2" : dense ? "2.5" : "3";
            var lastAt = Enumerable.Range(0, n).LastOrDefault(i => At(s, i) is not null, -1);
            for (var i = 0; i < n; i++)
            {
                if (At(s, i) is not { } v) continue;
                var text = ChartAxis.Compact(v);
                sb.Append($"""<circle cx="{F(X(i))}" cy="{F(Y(v))}" r="{r}" class="rpt-chart-mp rpt-chart-mp-{cls}"><title>{H(categories[i])}, {H(s.Label)}: {H(text)}</title></circle>""");
                var labelled = (s.Style == "forecast" && forecastPoints <= MaxForecastValueLabels) || (s.Style == "actual" && i == lastAt);
                if (labelled)
                    sb.Append($"""<text x="{F(X(i))}" y="{F(Y(v) - 8)}" class="rpt-chart-val" text-anchor="middle"{styleAttr}>{H(text)}</text>""");
            }
        }

        for (var i = 0; i < n; i += labelStep)
        {
            var label = categories[i];
            var shown = label.Length > 14 ? label[..14] + "…" : label;
            sb.Append($"""<text x="{F(X(i))}" y="{F(topPad + chartH + (dense ? 22 : 14))}" class="rpt-chart-lbl" text-anchor="middle"{styleAttr}>{H(shown)}<title>{H(label)}</title></text>""");
        }

        sb.Append("</svg>");
        return sb.ToString();
    }

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>
/// A points-based bar chart, same geometry family as <see cref="LineChart"/>. Mirrors
/// (rather than reuses) <see cref="ReportChart"/>'s drawing logic: that type is coupled
/// to <c>ReportSnapshotStore.ReportSnapshot</c> (string columns/rows) for its own
/// call site, and forcing a Canvas block's already-typed points through that shape
/// would be the awkward direction. Small, deliberate duplication rather than a risky
/// refactor of a working, already-used renderer.
/// </summary>
public static class BarChart
{
    public static string Render(IReadOnlyList<(string Label, double Value)> points, IReadOnlyDictionary<string, string>? highlights = null)
    {
        if (points.Count == 0) return "";

        // leftPad also holds the y-axis tick labels now.
        const double chartH = 170, leftPad = 40, rightPad = 8, topPad = 24, labelH = 46;
        var maxValue = points.Max(p => p.Value);
        var (min, max, ticks) = ChartAxis.Nice(points.Min(p => p.Value), maxValue);
        var range = max - min;

        // Each bar gets a slot; slots stretch so a short series fills the minimum width
        // instead of sitting small in the middle of a wide container.
        var slot = Math.Max(36, (LineChart.MinWidth - leftPad - rightPad) / points.Count);
        var barW = Math.Min(slot * 0.72, 56);
        var gap = slot - barW;

        var width = leftPad + rightPad + points.Count * slot;
        var height = topPad + chartH + labelH;

        var sb = new StringBuilder();
        sb.Append($"""<svg viewBox="0 0 {F(width)} {F(height)}" xmlns="http://www.w3.org/2000/svg" class="rpt-chart">""");

        double Y(double v) => topPad + chartH - (v - min) / range * chartH;
        var zeroY = Y(0);
        ChartAxis.AppendGrid(sb, ticks, Y, leftPad, width - rightPad);
        sb.Append($"""<line x1="{F(leftPad)}" y1="{F(zeroY)}" x2="{F(width - rightPad)}" y2="{F(zeroY)}" class="rpt-chart-axis" />""");

        var x = leftPad + gap / 2;
        var rotateLabels = points.Count > 16;
        for (var i = 0; i < points.Count; i++)
        {
            var (label, value) = points[i];
            var barH = Math.Abs(value) / range * chartH;
            var y = value >= 0 ? zeroY - barH : zeroY;
            var isMax = value == maxValue;

            var barClass = highlights is not null && highlights.TryGetValue(label, out var hl) ? $"rpt-chart-bar rpt-hl-{hl}"
                : isMax ? "rpt-chart-bar rpt-chart-bar-max" : "rpt-chart-bar";
            sb.Append($"""<rect x="{F(x)}" y="{F(y)}" width="{F(barW)}" height="{F(Math.Max(barH, 1))}" rx="2" class="{barClass}"><title>{H(label)}: {H(FormatValue(value))}</title></rect>""");

            if (isMax || points.Count <= 8)
                sb.Append($"""<text x="{F(x + barW / 2)}" y="{F(y - 4)}" class="rpt-chart-val" text-anchor="middle">{H(FormatValue(value))}</text>""");

            var lx = x + barW / 2;
            var ly = topPad + chartH + 14;
            var text = label.Length > 14 ? label[..14] + "…" : label;
            sb.Append(rotateLabels
                ? $"""<text x="{F(lx)}" y="{F(ly)}" class="rpt-chart-lbl" text-anchor="end" transform="rotate(-55 {F(lx)} {F(ly)})">{H(text)}<title>{H(label)}</title></text>"""
                : $"""<text x="{F(lx)}" y="{F(ly)}" class="rpt-chart-lbl" text-anchor="middle">{H(text)}<title>{H(label)}</title></text>""");

            x += barW + gap;
        }

        sb.Append("</svg>");
        return sb.ToString();
    }

    private static string FormatValue(double v) =>
        ChartAxis.Compact(v);

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>
/// Part-to-whole for a plain (dimension, value) series — the SAME data a
/// <see cref="BarChart"/> already draws, laid out as proportional-width tiles instead of
/// bars. Deliberately reuses BarChart's own query/shaping path (CanvasResultShaper.
/// ShapeSeries) rather than being a separate data shape: a Treemap is a presentation
/// choice on an existing shape, not a new capability with its own query. Flex-sized
/// tiles in one row, not a true squarified-rectangle layout — matches the simple
/// approach a hand-built BPS-branded Canvas mockup already used for this, and area
/// proportionality only has to survive up to <see cref="MaxCategories"/> tiles before
/// it stops being readable anyway (see <see cref="CanRender"/>).
/// </summary>
public static class TreemapChart
{
    /// <summary>Tiles beyond this count read as visual noise, not part-to-whole — see
    /// <see cref="CanRender"/>. Internal (not private): ProportionalBar reuses this same
    /// "how many is too many" number for the same size-encodes-share idea rather than
    /// inventing a second one.</summary>
    internal const int MaxCategories = 8;

    internal static IReadOnlyList<string> PaletteColours => Palette;

    private static readonly string[] Palette =
        { "var(--accent)", "#8e6bb0", "#3a9188", "#c07a3a", "#6b7b86", "#5b8c5a", "#a6763a", "#7a6ba6" };

    /// <summary>A treemap tile's area is the whole visual claim being made — a negative
    /// value has no honest area, and a category count past <see cref="MaxCategories"/>
    /// makes every tile too thin to read its own label. Both are real "this would
    /// misrepresent the data" conditions, not a style preference — callers should fall
    /// back to an ordinary bar chart rather than draw a treemap that fails either check,
    /// the same "valid presentation for THIS data" gate <see cref="StackedComboChart"/>'s
    /// own RAG-color assumptions implicitly rely on.</summary>
    public static bool CanRender(IReadOnlyList<(string Label, double Value)> points) =>
        points.Count is > 0 and <= MaxCategories && points.All(p => p.Value >= 0);

    public static string Render(IReadOnlyList<(string Label, double Value)> points)
    {
        if (!CanRender(points)) return "";

        var total = points.Sum(p => p.Value);
        if (total <= 0) return "";

        // INVARIANT: a REAL treemap gives every tile AREA: the largest tile spans the full height on the left, the rest stack in a right-hand column,
        // each row's HEIGHT proportional to its value. Sorts largest-first internally rather than trusting the caller's ORDER BY.
        // WHY: the old single-row flexbox gave a small category a sliver wide but full height, so its label had nowhere to go (a 95/3/1/1/0.05 split rendered "3.0"/"F.."/"1.5").
        const double height = 220;
        var ordered = points.OrderByDescending(p => p.Value).ToList();
        var big = ordered[0];
        var rest = ordered.Skip(1).ToList();
        var bigPct = big.Value / total * 100;

        var sb = new StringBuilder();
        if (rest.Count == 0)
        {
            sb.Append($"""<div class="rpt-treemap" style="height:{F(height)}px">""");
            sb.Append(Tile(big.Label, big.Value, bigPct, Palette[0], height));
            sb.Append("</div>");
            return sb.ToString();
        }

        // INVARIANT: minmax(18px, ...) rather than a bare fr; proportional height alone collapsed a tiny share (387 units beside 794,831, 2000:1) to a hairline.
        // A fixed pixel floor keeps every category a seeable sliver (color + hover tooltip); rows share the remaining space proportionally above it.
        var rowsTemplate = string.Join(' ', rest.Select(r => $"minmax(18px, {F(Math.Max(r.Value / total * 100, 0.1))}fr)"));
        sb.Append($"""<div class="rpt-treemap rpt-treemap-grid" style="height:{F(height)}px;grid-template-columns:{F(bigPct)}fr {F(100 - bigPct)}fr;grid-template-rows:{rowsTemplate}">""");
        // INVARIANT: every grid cell carries min-width:0. A nowrap one-line label otherwise sets the cell's minimum width and the column outgrows the card (a horizontal scrollbar).
        sb.Append($"""<div style="grid-column:1;grid-row:1 / span {rest.Count};min-width:0">{Tile(big.Label, big.Value, bigPct, Palette[0], height)}</div>""");
        // The right-hand rows share the column height in proportion to their value (the 18px floor above only lifts the tiniest); that estimate decides how much text fits.
        var restTotal = rest.Sum(r => r.Value);
        var stackH = height - 3.0 * (rest.Count - 1);
        for (var i = 0; i < rest.Count; i++)
        {
            var (label, value) = rest[i];
            var pct = value / total * 100;
            var color = Palette[(i + 1) % Palette.Length];
            var tileH = restTotal > 0 ? stackH * value / restTotal : 0;
            sb.Append($"""<div style="grid-column:2;grid-row:{i + 1};min-width:0">{Tile(label, value, pct, color, tileH)}</div>""");
        }
        sb.Append("</div>");
        return sb.ToString();
    }

    // INVARIANT: how much text a tile shows follows its PIXEL height, not its share: full (percent, label, value) needs about 70px with the tile padding, one "label · percent" line needs about 36px, anything shorter shows colour only.
    // WHY: a 12.7% tile is only ~55px tall in a 220px stack, so the old share rule (6%) printed three lines into it and clipped the percent off the top.
    // The tile's colour and native title="" tooltip still carry the exact figures on hover, the same "always recoverable, never a blind cut" posture BarChart/LineChart use for a too-long axis label.
    private const double FullTextPx = 70, OneLinePx = 36;

    private static string Tile(string label, double value, double pct, string color, double heightPx)
    {
        var text = heightPx >= FullTextPx
            ? $"""
               <div class="rpt-treemap-pct">{F(pct)}%</div>
               <div class="rpt-treemap-label">{H(label)}</div>
               <div class="rpt-treemap-val">{H(FormatValue(value))}</div>
               """
            : heightPx >= OneLinePx
                ? $"""<div class="rpt-treemap-label">{F(pct)}% · {H(label)}</div>"""   // percent first, so an ellipsis cuts the name and never the number
                : "";
        return $"""
            <div class="rpt-treemap-tile" style="background:{color}" title="{H(label)}: {H(FormatValue(value))} ({F(pct)}%)">
             {text}
            </div>
            """;
    }

    private static string FormatValue(double v) =>
        Math.Abs(v) >= 1000 ? FormattableString.Invariant($"{v / 1000:0.#}K") : v.ToString("0.#", CultureInfo.InvariantCulture);

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>
/// A single thin proportional-width bar summarizing a Kpi breakdown card's own rows —
/// the SAME (label, value, color) data CanvasResultShaper.ShapeKpiBreakdown already
/// produces for the existing dot/label/count/value row list, drawn a second way rather
/// than a second query. Meant to sit ABOVE those rows (see CanvasPage.RenderKpiBreakdown),
/// not replace them: the bar gives an at-a-glance proportional read, the rows keep the
/// exact figures. Same guardrail shape as TreemapChart (area/width has no honest
/// reading for a negative share, and too many segments stops being readable) — reuses
/// TreemapChart's own MaxCategories constant rather than inventing a second "how many is
/// too many" number for what is visually the same size-encodes-share idea.
/// </summary>
public static class ProportionalBar
{
    public static bool CanRender(IReadOnlyList<(string Label, double Value, string Color)> rows) =>
        rows.Count is > 0 and <= TreemapChart.MaxCategories && rows.All(r => r.Value >= 0);

    public static string Render(IReadOnlyList<(string Label, double Value, string Color)> rows)
    {
        if (!CanRender(rows)) return "";
        var total = rows.Sum(r => r.Value);
        if (total <= 0) return "";

        var sb = new StringBuilder();
        sb.Append("""<div class="rpt-kpi-bucketbar">""");
        foreach (var (label, value, color) in rows)
        {
            var pct = value / total * 100;
            sb.Append($"""<span style="width:{F(pct)}%;background:{CanvasCss.SafeCssColor(color)}" title="{H(label)}: {H(FormatValue(value))} ({F(pct)}%)"></span>""");
        }
        sb.Append("</div>");
        return sb.ToString();
    }

    private static string FormatValue(double v) =>
        Math.Abs(v) >= 1000 ? FormattableString.Invariant($"{v / 1000:0.#}K") : v.ToString("0.#", CultureInfo.InvariantCulture);

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>
/// A compact inline trend line for a flat Kpi card — the SAME (dimension, value) series
/// a plain Bar/Line leaf already queries and shapes (BuildSeries/ShapeSeries), drawn a
/// third way alongside BarChart and TreemapChart: no axes, no gridlines, no value
/// labels — just shape, small enough to sit directly under a headline number. A real
/// LineChart is deliberately NOT reused here with everything hidden via flags; a
/// sparkline's whole point is "as little chrome as possible," which is a different
/// enough rendering job to earn its own small renderer rather than a "compact:true" mode
/// bolted onto a chart built for the opposite job (readable axes/labels).
/// </summary>
public static class SparklineChart
{
    /// <summary>A trend needs at least two points to show direction at all — one point
    /// is just a number, not a line.</summary>
    public static bool CanRender(IReadOnlyList<(string Label, double Value)> points) => points.Count >= 2;

    public static string Render(IReadOnlyList<(string Label, double Value)> points)
    {
        if (!CanRender(points)) return "";

        const double w = 72, h = 26, pad = 2;
        var min = points.Min(p => p.Value);
        var max = points.Max(p => p.Value);
        var range = max - min;
        if (range <= 0) range = max == 0 ? 1 : Math.Abs(max);
        var step = (w - pad * 2) / (points.Count - 1);

        double X(int i) => pad + i * step;
        double Y(double v) => pad + (h - pad * 2) * (1 - (v - min) / range);

        var pts = points.Select((p, i) => $"{F(X(i))},{F(Y(p.Value))}").ToList();
        var areaPts = $"{F(pad)},{F(h - pad)} " + string.Join(' ', pts) + $" {F(X(points.Count - 1))},{F(h - pad)}";
        var (lastX, lastY) = (X(points.Count - 1), Y(points[^1].Value));

        var titleAttr = H($"{points[0].Label} → {points[^1].Label}: {FormatValue(points[0].Value)} → {FormatValue(points[^1].Value)}");
        return $"""
            <svg class="rpt-kpi-spark" viewBox="0 0 {F(w)} {F(h)}" width="{F(w)}" height="{F(h)}">
             <title>{titleAttr}</title>
             <polygon class="rpt-kpi-spark-area" points="{areaPts}"></polygon>
             <polyline class="rpt-kpi-spark-line" points="{string.Join(' ', pts)}"></polyline>
             <circle class="rpt-kpi-spark-dot" cx="{F(lastX)}" cy="{F(lastY)}" r="1.6"></circle>
            </svg>
            """;
    }

    private static string FormatValue(double v) =>
        Math.Abs(v) >= 1000 ? FormattableString.Invariant($"{v / 1000:0.#}K") : v.ToString("0.#", CultureInfo.InvariantCulture);

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>
/// A 2D crosstab (category &times; series &#8594; value) drawn as a heat-shaded table
/// instead of stacked bar segments — the SAME (category, series, value) pivot
/// <see cref="StackedComboChart"/> already builds from BuildStackedSeries/ShapeStackedBar,
/// so this deliberately does NOT run its own query or its own shaping. One row per series,
/// one column per category, one Total column and one Total row, cell shading interpolated
/// linearly across the WHOLE grid's own min/max (not per-row/per-column) so darker always
/// means "bigger, anywhere on this table," never a locally-relative color that could mislead
/// a reader comparing two cells in different rows.
/// </summary>
public static class HeatMatrixChart
{
    /// <summary>Rows &times; columns beyond this many cells stops being a readable table on
    /// a report page, same "this many is honest, this many is noise" reasoning
    /// <see cref="TreemapChart.MaxCategories"/> already applies to tile count.</summary>
    private const int MaxCells = 300;

    /// <summary>A cell's shade encodes magnitude, which (like TreemapChart's tile area) has
    /// no honest reading for a negative value on a single-hue light-to-dark scale — a
    /// diverging color scale could show negatives, but that's real added complexity this v1
    /// deliberately doesn't take on. Falls back to ordinary stacked bars instead, same
    /// "silently draw something honest rather than something misleading" posture as the
    /// Treemap guardrail.</summary>
    public static bool CanRender(IReadOnlyList<string> categories, IReadOnlyList<(string SeriesName, IReadOnlyList<double> Values)>? series)
    {
        if (categories.Count == 0 || series is not { Count: > 0 }) return false;
        if (categories.Count * series.Count > MaxCells) return false;
        return series.All(s => s.Values.All(v => v >= 0));
    }

    public static string Render(IReadOnlyList<string> categories, IReadOnlyList<(string SeriesName, IReadOnlyList<double> Values)>? series)
    {
        if (!CanRender(categories, series)) return "";
        var seriesList = series!;

        var allValues = seriesList.SelectMany(s => s.Values).ToList();
        var min = allValues.Min();
        var max = allValues.Max();
        var range = max - min;

        // Same light-surface -> accent-blue interpolation a hand-built BPS-branded Canvas
        // mockup already uses for this exact idea, rather than inventing a second palette
        // convention for what is visually the same "heat" concept.
        string CellStyle(double v)
        {
            var t = range > 0 ? (v - min) / range : 0;
            var r = (int)Math.Round(255 + (31 - 255) * t);
            var g = (int)Math.Round(255 + (78 - 255) * t);
            var b = (int)Math.Round(255 + (121 - 255) * t);
            var fg = t > 0.55 ? "#fff" : "var(--fg)";
            return $"background:rgb({r},{g},{b});color:{fg}";
        }

        var sb = new StringBuilder();
        sb.Append("""<table class="rpt-heatmatrix">""");

        sb.Append("<thead><tr><th></th>");
        foreach (var cat in categories) sb.Append($"<th>{H(cat)}</th>");
        sb.Append("<th>Total</th></tr></thead>");

        sb.Append("<tbody>");
        var colTotals = new double[categories.Count];
        foreach (var (seriesName, values) in seriesList)
        {
            sb.Append($"<tr><th>{H(seriesName)}</th>");
            double rowTotal = 0;
            for (var i = 0; i < categories.Count; i++)
            {
                var v = i < values.Count ? values[i] : 0;
                rowTotal += v;
                colTotals[i] += v;
                sb.Append($"""<td style="{CellStyle(v)}">{H(FormatValue(v))}</td>""");
            }
            sb.Append($"<td class=\"rpt-heatmatrix-total\">{H(FormatValue(rowTotal))}</td></tr>");
        }
        sb.Append("</tbody>");

        sb.Append("<tfoot><tr><th>Total</th>");
        foreach (var t in colTotals) sb.Append($"<td>{H(FormatValue(t))}</td>");
        sb.Append($"<td class=\"rpt-heatmatrix-total\">{H(FormatValue(colTotals.Sum()))}</td></tr></tfoot>");

        sb.Append("</table>");
        return sb.ToString();
    }

    private static string FormatValue(double v) =>
        Math.Abs(v) >= 1000 ? FormattableString.Invariant($"{v / 1000:0.#}K") : v.ToString("0.#", CultureInfo.InvariantCulture);
}
