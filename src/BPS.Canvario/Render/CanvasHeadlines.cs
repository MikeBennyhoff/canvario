using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace BPS.Canvario;

/// <summary>The headline numbers of a drawn report page (the KPI tiles) as plain text and as a small table, for the places a picture or the page itself cannot go: the viewer's "Copy for email" and a scheduled email that carries the numbers above the link.
/// INVARIANT: reads only the text the page already shows (title, subtitle, KPI labels and values); no data rows, no SQL, no recipe. Every value is HTML-encoded on the way out.
/// WHY here: the viewer and any scheduler draw the same page with the same library, so they must read the numbers off it the same way.
/// SEE: docs/decisions/canvario.md.</summary>
public static class CanvasHeadlines
{
    public sealed record Summary(string Title, string? Subtitle, IReadOnlyList<(string Label, string Value)> Numbers);

    private static readonly Regex Token = new("<!--.*?-->|<(script|style)\\b[^>]*>.*?</\\1\\s*>|<(/?)([a-zA-Z][a-zA-Z0-9]*)((?:[^>\"']|\"[^\"]*\"|'[^']*')*)>|[^<]+|<", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex Attr = new("([a-zA-Z_:][-a-zA-Z0-9_:.]*)\\s*(?:=\\s*(?:\"([^\"]*)\"|'([^']*)'|([^\\s\"'>]+)))?", RegexOptions.Compiled);
    private static readonly HashSet<string> Void = new(StringComparer.OrdinalIgnoreCase) { "br", "img", "hr", "input", "meta", "link", "area", "base", "col", "embed", "source", "track", "wbr" };

    private sealed class Open
    {
        public string Name = "";
        public bool Kpi;
        public string? Role;          // val | label | sub | subtitle: an element whose text is read whole
        public StringBuilder? Text;
    }

    /// <summary>Reads the numbers off a page the renderer drew: for every block marked as a Kpi, each label (or the tile's title) is paired with its value, and the "to plan" line is added to the value when there is one.</summary>
    public static Summary FromHtml(string pageHtml, string title)
    {
        var numbers = new List<(string Label, string Value)>();
        string? subtitle = null;
        var stack = new List<Open>();

        foreach (Match m in Token.Matches(pageHtml ?? ""))
        {
            if (!m.Groups[3].Success)
            {
                // text: add to every open element that reads its whole text (comments, scripts and styles carry none)
                if (m.Value.Length > 0 && m.Value[0] != '<')
                    foreach (var o in stack) o.Text?.Append(' ').Append(WebUtility.HtmlDecode(m.Value));
                continue;
            }
            var name = m.Groups[3].Value;
            if (m.Groups[2].Value == "/")
            {
                var i = stack.FindLastIndex(o => string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase));
                if (i < 0) continue;
                for (var j = stack.Count - 1; j >= i; j--) Close(stack[j], numbers, ref subtitle);
                stack.RemoveRange(i, stack.Count - i);
                continue;
            }
            var attrs = ReadAttrs(m.Groups[4].Value);
            var cls = attrs.GetValueOrDefault("class", "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var el = new Open { Name = name, Kpi = attrs.GetValueOrDefault("data-canvario-type", "") == "Kpi" };
            var inKpi = el.Kpi || stack.Any(o => o.Kpi);
            if (cls.Contains("rpt-canvas-subtitle") && subtitle is null) el.Role = "subtitle";
            if (inKpi)
            {
                if (cls.Contains("rpt-kpi-val")) el.Role = "val";
                else if (cls.Contains("rpt-kpi-title") || cls.Contains("rpt-kpi-label")) el.Role = "label";
                else if (cls.Contains("rpt-kpi-subtitle")) el.Role = "sub";
            }
            if (el.Role is not null) el.Text = new StringBuilder();
            var selfClosed = m.Value.EndsWith("/>") || Void.Contains(name);
            if (selfClosed) Close(el, numbers, ref subtitle); else stack.Add(el);
        }
        for (var k = stack.Count - 1; k >= 0; k--) Close(stack[k], numbers, ref subtitle);
        return new Summary(title, subtitle, numbers);
    }

    private static void Close(Open o, List<(string Label, string Value)> numbers, ref string? subtitle)
    {
        var text = o.Text is null ? "" : Clean(o.Text.ToString());
        switch (o.Role)
        {
            case "subtitle":
                subtitle ??= text;
                break;
            case "val":
                var label = numbers.Count > 0 && numbers[^1].Value == "" ? numbers[^1].Label : "";
                if (numbers.Count > 0 && numbers[^1].Value == "") numbers.RemoveAt(numbers.Count - 1);
                numbers.Add((label, text));
                break;
            case "label":
                if (text.Length > 0)
                {
                    if (numbers.Count > 0 && numbers[^1].Value == "") numbers.RemoveAt(numbers.Count - 1);   // a label replaces an earlier title that never got a value
                    numbers.Add((text, ""));
                }
                break;
            case "sub":
                if (numbers.Count > 0 && numbers[^1].Value.Length > 0 && text.Length > 0)
                    numbers[^1] = (numbers[^1].Label, numbers[^1].Value + " (" + text + ")");
                break;
        }
        if (o.Kpi)
            while (numbers.Count > 0 && numbers[^1].Value == "") numbers.RemoveAt(numbers.Count - 1);   // a title with no value is not a number
    }

    private static Dictionary<string, string> ReadAttrs(string s)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Attr.Matches(s))
            d[m.Groups[1].Value] = WebUtility.HtmlDecode(m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Success ? m.Groups[3].Value : m.Groups[4].Value);
        return d;
    }

    private static string Clean(string s) => string.Join(" ", s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The fragment for an email: the title, the subtitle, the picture (when given), then the numbers as a small table. Every value is HTML-encoded.</summary>
    public static string Html(Summary s, string? pictureUri)
    {
        var sb = new StringBuilder();
        sb.Append("<p style=\"font-family:Segoe UI,Arial,sans-serif;margin:0 0 8px 0\"><b style=\"font-size:16px\">").Append(WebUtility.HtmlEncode(s.Title)).Append("</b>");
        if (!string.IsNullOrWhiteSpace(s.Subtitle)) sb.Append("<br>").Append(WebUtility.HtmlEncode(s.Subtitle));
        sb.Append("</p>");
        if (pictureUri is not null) sb.Append("<p style=\"margin:0 0 8px 0\"><img src=\"").Append(WebUtility.HtmlEncode(pictureUri)).Append("\" alt=\"").Append(WebUtility.HtmlEncode(s.Title)).Append("\"></p>");
        if (s.Numbers.Count > 0)
        {
            sb.Append("<table style=\"border-collapse:collapse;font-family:Segoe UI,Arial,sans-serif;font-size:13px\">");
            foreach (var (label, value) in s.Numbers)
                sb.Append("<tr><td style=\"padding:2px 14px 2px 0;color:#555555\">").Append(WebUtility.HtmlEncode(label)).Append("</td><td style=\"padding:2px 0\"><b>").Append(WebUtility.HtmlEncode(value)).Append("</b></td></tr>");
            sb.Append("</table>");
        }
        return sb.ToString();
    }

    /// <summary>The same content as plain text.</summary>
    public static string PlainText(Summary s)
    {
        var sb = new StringBuilder();
        sb.AppendLine(s.Title);
        if (!string.IsNullOrWhiteSpace(s.Subtitle)) sb.AppendLine(s.Subtitle);
        if (s.Numbers.Count > 0) sb.AppendLine();
        foreach (var (label, value) in s.Numbers) sb.AppendLine(label.Length > 0 ? $"{label}: {value}" : value);
        return sb.ToString().TrimEnd();
    }
}
