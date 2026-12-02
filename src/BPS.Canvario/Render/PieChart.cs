using System.Globalization;
using System.Linq;
using System.Text;
using static BPS.Canvario.CanvasHtml;

namespace BPS.Canvario;

/// <summary>A pie or donut for a plain Bar block (<c>renderAs</c> "pie" or "donut"): the same one-series result as a bar chart, drawn as shares of a whole.
/// INVARIANT: pure SVG and HTML strings, no script, no outside file; every slice carries its label and value in an SVG &lt;title&gt; (so the viewer's Select an area names it) and in the legend.
/// INVARIANT: a pie makes one claim, share of a whole. It is drawn only when that claim is honest (<see cref="CanRender"/>); otherwise the caller falls back to the ordinary bar chart and says why in the render notes.
/// SEE: TreemapChart (the other part-to-whole mode, up to 8 categories), docs/decisions/canvario.md.</summary>
public static class PieChart
{
    /// <summary>Past this many slices the labels and the small slices stop being readable; use a bar chart or a treemap.</summary>
    public const int MaxSlices = 6;

    private const double Size = 220, Centre = 110, Outer = 100, Inner = 58;

    /// <summary>One to <see cref="MaxSlices"/> categories, none negative (a negative has no share), and a total above zero.</summary>
    public static bool CanRender(IReadOnlyList<(string Label, double Value)> points) =>
        points.Count is > 0 and <= MaxSlices && points.All(p => p.Value >= 0) && points.Sum(p => p.Value) > 0;

    /// <summary>Why a pie cannot be drawn from these points, for the render notes.</summary>
    public static string WhyNot(IReadOnlyList<(string Label, double Value)> points) =>
        points.Count == 0 ? "there are no values"
        : points.Count > MaxSlices ? $"more than {MaxSlices} categories (slices that small cannot be read)"
        : points.Any(p => p.Value < 0) ? "a value is negative (a share cannot be negative)"
        : "the values add up to zero";

    public static string Render(IReadOnlyList<(string Label, double Value)> points, bool donut)
    {
        if (!CanRender(points)) return "";
        var total = points.Sum(p => p.Value);
        var ordered = points.OrderByDescending(p => p.Value).ToList();   // largest first, from the top, clockwise; the caller's order is not trusted
        var palette = TreemapChart.PaletteColours;

        var svg = new StringBuilder();
        svg.Append($"""<svg viewBox="0 0 {F(Size)} {F(Size)}" class="rpt-pie-svg" role="img" aria-label="{H(donut ? "Donut" : "Pie")} chart of {ordered.Count} categories">""");
        var angle = -Math.PI / 2;
        var fullDisc = false;
        for (var i = 0; i < ordered.Count; i++)
        {
            var (label, value) = ordered[i];
            var share = value / total;
            var tip = $"{H(label)}: {H(FormatValue(value))} ({Pct(share)}%)";
            var colour = palette[i % palette.Count];
            if (share <= 0) continue;   // nothing to draw; it stays in the legend
            if (share >= 0.9999)
            {
                fullDisc = true;
                svg.Append($"""<circle cx="{F(Centre)}" cy="{F(Centre)}" r="{F(Outer)}" fill="{colour}" class="rpt-pie-slice"><title>{tip}</title></circle>""");
            }
            else
            {
                var end = angle + share * 2 * Math.PI;
                var large = share > 0.5 ? 1 : 0;
                var (x1, y1) = At(Outer, angle);
                var (x2, y2) = At(Outer, end);
                string d;
                if (donut)
                {
                    var (xi2, yi2) = At(Inner, end);
                    var (xi1, yi1) = At(Inner, angle);
                    d = $"M {F(x1)} {F(y1)} A {F(Outer)} {F(Outer)} 0 {large} 1 {F(x2)} {F(y2)} L {F(xi2)} {F(yi2)} A {F(Inner)} {F(Inner)} 0 {large} 0 {F(xi1)} {F(yi1)} Z";
                }
                else d = $"M {F(Centre)} {F(Centre)} L {F(x1)} {F(y1)} A {F(Outer)} {F(Outer)} 0 {large} 1 {F(x2)} {F(y2)} Z";
                svg.Append($"""<path d="{d}" fill="{colour}" class="rpt-pie-slice"><title>{tip}</title></path>""");
                angle = end;
            }
        }
        if (donut)
        {
            if (fullDisc) svg.Append($"""<circle cx="{F(Centre)}" cy="{F(Centre)}" r="{F(Inner)}" class="rpt-pie-hole"/>""");
            svg.Append($"""<text x="{F(Centre)}" y="{F(Centre - 2)}" text-anchor="middle" class="rpt-pie-total">{H(FormatValue(total))}</text>""");
            svg.Append($"""<text x="{F(Centre)}" y="{F(Centre + 16)}" text-anchor="middle" class="rpt-pie-total-label">total</text>""");
        }
        svg.Append("</svg>");

        var legend = new StringBuilder("""<ul class="rpt-pie-legend">""");
        for (var i = 0; i < ordered.Count; i++)
        {
            var (label, value) = ordered[i];
            legend.Append($"""<li><span class="rpt-pie-dot" style="background:{palette[i % palette.Count]}"></span><span class="rpt-pie-label">{H(label)}</span><span class="rpt-pie-val">{Pct(value / total)}% · {H(FormatValue(value))}</span></li>""");
        }
        legend.Append("</ul>");
        return $"""<div class="rpt-pie">{svg}{legend}</div>""";
    }

    private static (double X, double Y) At(double radius, double angle) => (Centre + radius * Math.Cos(angle), Centre + radius * Math.Sin(angle));

    private static string FormatValue(double v) => ChartAxis.Compact(v);

    private static string Pct(double share) => (share * 100).ToString("0.#", CultureInfo.InvariantCulture);

    private static string F(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
