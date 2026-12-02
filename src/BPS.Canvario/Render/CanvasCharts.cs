using System.Globalization;
using System.Linq;
using System.Text;
using static BPS.Canvario.CanvasHtml;

namespace BPS.Canvario;

// SVG chart renderers for Canvas reports: Line and thresholded Table/Matrix (Bar is in ReportChart). Pure SVG/HTML strings,
// no client-side chart library. No Combo/dual-axis chart (deliberately deferred).
/// <summary>Shared y-axis helpers for <see cref="BarChart"/>/<see cref="LineChart"/>: a "nice" 1/2/5 x 10^n tick scale and a compact K/M/B number format. Pure.</summary>
public static class ChartAxis
{
    public static (double Min, double Max, IReadOnlyList<double> Ticks) Nice(double min, double max, int target = 4)
    {
        min = Math.Min(0, min);
        max = Math.Max(0, max);
        if (max - min <= 0) max = min + 1;

        var rawStep = (max - min) / target;
        var mag = Math.Pow(10, Math.Floor(Math.Log10(rawStep)));
        var norm = rawStep / mag;
        var step = (norm <= 1 ? 1 : norm <= 2 ? 2 : norm <= 5 ? 5 : 10) * mag;

        var lo = Math.Floor(min / step) * step;
        var hi = Math.Ceiling(max / step) * step;
        var n = (int)Math.Round((hi - lo) / step);
        var ticks = new List<double>(n + 1);
        for (var i = 0; i <= n; i++) ticks.Add(lo + i * step);
        return (lo, hi, ticks);
    }

    public static string Compact(double v)
    {
        var a = Math.Abs(v);
        return a >= 999_950_000 ? FormattableString.Invariant($"{v / 1e9:0.#}B")
             : a >= 999_950 ? FormattableString.Invariant($"{v / 1e6:0.#}M")
             : a >= 1e3 ? FormattableString.Invariant($"{v / 1e3:0.#}K")
             : v.ToString("0.#", CultureInfo.InvariantCulture);
    }

    /// <summary>Gridlines (skipping zero, which gets the axis line) plus right-aligned tick labels.</summary>
    public static void AppendGrid(StringBuilder sb, IReadOnlyList<double> ticks, Func<double, double> y, double xLeft, double xRight, string? textStyle = null)
    {
        var styleAttr = textStyle is null ? "" : $" style=\"{textStyle}\"";
        foreach (var t in ticks)
        {
            var ty = y(t);
            if (t != 0)
                sb.Append($"""<line x1="{F(xLeft)}" y1="{F(ty)}" x2="{F(xRight)}" y2="{F(ty)}" class="rpt-chart-grid" />""");
            sb.Append($"""<text x="{F(xLeft - 4)}" y="{F(ty + 3)}" class="rpt-chart-tick" text-anchor="end"{styleAttr}>{H(Compact(t))}</text>""");
        }
    }

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}

public static class LineChart
{
    /// <summary>Minimum viewBox width, so a short series still spreads across a wide container.</summary>
    internal const double MinWidth = 560;

    /// <summary>A series longer than this is "dense": see the INVARIANT in <see cref="Render"/>.</summary>
    internal const int DenseAbove = 16;

    /// <summary>Fixed viewBox width of a dense series, so its text scales down far less than a 46-units-per-point canvas.</summary>
    internal const double DenseWidth = 520;

    /// <summary>Inline style (beats the shared 8px stylesheet rule) for a dense chart's axis text.</summary>
    internal const string DenseFontStyle = "font-size:10.5px";

    /// <summary>
    /// A single-series line chart: one measure over a dimension (e.g. a month axis).
    /// Mirrors <see cref="ReportChart"/>'s geometry (same viewBox/padding conventions)
    /// so a Line block and a Bar block in the same recipe look like one visual family,
    /// not two unrelated widgets bolted together.
    /// </summary>
    public static string Render(IReadOnlyList<(string Label, double Value)> points, IReadOnlyDictionary<string, string>? highlights = null)
    {
        if (points.Count < 2) return "";

        // INVARIANT: leftPad/rightPad must clear HALF a typical axis label's width (label is text-anchor=middle at the first/last point's x); the label budget is ~14 chars.
        // WHY: 8px clipped "2026-05" to "026-05" against the viewBox edge; 28px clears it. leftPad also holds the y-axis tick labels.
        // INVARIANT: more than DenseAbove points draws on a FIXED DenseWidth canvas with readable text (inline font size) and thinned x labels; up to DenseAbove points is unchanged.
        // WHY: 46 units per point made a 31-day series 1,448 units wide; shrunk into a half-width card, its 8-unit labels were about 2px tall (axis numbers present but unreadable).
        var dense = points.Count > DenseAbove;
        var minGap = 46.0;
        var chartH = dense ? 230.0 : 170.0;
        var leftPad = dense ? 44.0 : 40.0;
        var topPad = dense ? 16.0 : 24.0;
        var labelH = dense ? 30.0 : 46.0;
        var rightPad = dense ? 36.0 : 28.0;   // dense: clears half of the last x label (a 10-char date is ~60 units wide)
        var (min, max, ticks) = ChartAxis.Nice(points.Min(p => p.Value), points.Max(p => p.Value));
        var range = max - min;

        var pointGap = dense
            ? (DenseWidth - leftPad - rightPad) / (points.Count - 1)
            : Math.Max(minGap, (MinWidth - leftPad - rightPad) / (points.Count - 1));
        var width = leftPad + rightPad + (points.Count - 1) * pointGap;
        var height = topPad + chartH + labelH;
        var labelStep = dense ? (int)Math.Ceiling(points.Count / 6.0) : 1;
        var fontStyle = dense ? DenseFontStyle : null;

        double X(int i) => leftPad + i * pointGap;
        double Y(double v) => topPad + chartH - (v - min) / range * chartH;
        var zeroY = Y(0);

        var sb = new StringBuilder();
        sb.Append($"""<svg viewBox="0 0 {F(width)} {F(height)}" xmlns="http://www.w3.org/2000/svg" class="rpt-chart">""");
        ChartAxis.AppendGrid(sb, ticks, Y, leftPad, width - rightPad, fontStyle);
        sb.Append($"""<line x1="{F(leftPad)}" y1="{F(zeroY)}" x2="{F(width - rightPad)}" y2="{F(zeroY)}" class="rpt-chart-axis" />""");

        // The path is built first (drawn under the points/labels), same layering as a
        // real chart library — markers and value labels need to sit visually on top.
        var path = new StringBuilder("M ");
        for (var i = 0; i < points.Count; i++)
        {
            if (i > 0) path.Append(" L ");
            path.Append(F(X(i))).Append(' ').Append(F(Y(points[i].Value)));
        }
        sb.Append($"""<path d="{path}" class="rpt-chart-line" fill="none" />""");

        for (var i = 0; i < points.Count; i++)
        {
            var (label, value) = points[i];
            var x = X(i);
            var y = Y(value);

            string? hl = null;
            var marked = highlights is not null && highlights.TryGetValue(label, out hl);
            var ptClass = marked ? $"rpt-chart-pt rpt-hl-{hl}" : "rpt-chart-pt";
            var ptR = marked ? "5" : dense ? "2.5" : "3";   // a highlighted point is drawn larger so it reads as marked, not just recoloured
            sb.Append($"""<circle cx="{F(x)}" cy="{F(y)}" r="{ptR}" class="{ptClass}"><title>{H(label)}: {H(FormatValue(value))}</title></circle>""");
            if (points.Count <= 8)
                sb.Append($"""<text x="{F(x)}" y="{F(y - 8)}" class="rpt-chart-val" text-anchor="middle">{H(FormatValue(value))}</text>""");

            // A dense series labels every labelStep-th point only; every point keeps its hover tooltip above.
            if (i % labelStep != 0) continue;
            var ly = topPad + chartH + 14;
            // INVARIANT: labels cut at 14 chars + an ellipsis mark, and the FULL label stays reachable via the native SVG hover tooltip (no JS), as bar/point values do.
            // WHY: the old 8-char blind cut hid that anything was missing ("Northeast Region"/"Northwest Region" looked identical).
            var text = label.Length > 14 ? label[..14] + "…" : label;
            var styleAttr = fontStyle is null ? "" : $" style=\"{fontStyle}\"";
            sb.Append($"""<text x="{F(x)}" y="{F(ly)}" class="rpt-chart-lbl" text-anchor="middle"{styleAttr}>{H(text)}<title>{H(label)}</title></text>""");
        }

        sb.Append("</svg>");
        return sb.ToString();
    }

    private static string FormatValue(double v) =>
        ChartAxis.Compact(v);

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
