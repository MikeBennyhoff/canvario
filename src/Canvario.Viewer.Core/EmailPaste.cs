using System.Text;
using System.Text.Json;

namespace Canvario.Viewer;

/// <summary>What is pasted into an email next to the picture of the page: the report's title and subtitle and the headline numbers (the KPI tiles), read from the page tree the browser reports.
/// INVARIANT: reads only the text the page already shows; no data rows, no SQL, no recipe.</summary>
public sealed record EmailSummary(string Title, string? Subtitle, IReadOnlyList<(string Label, string Value)> Numbers);

/// <summary>Builds the clipboard pieces for "Copy for email": the summary from the page tree, the HTML (with the picture of the page, then the numbers as a small table), the plain text, and the CF_HTML wrapper Outlook and Word read.
/// WHY a picture plus text: Outlook draws mail with the Word engine, which cannot draw the page's SVG charts or most of its styling, so the picture carries the look and the table carries the numbers (they stay readable on a phone or with images blocked).
/// SEE: docs/decisions/canvario.md.</summary>
public static class EmailPaste
{
    /// <summary>Walks the DOM.getDocument tree; for every block labelled as a Kpi it pairs each label (or the tile's title) with its value, and adds the "to plan" line to the value when there is one.</summary>
    public static EmailSummary FromDocument(string documentJson, string title)
    {
        using var doc = JsonDocument.Parse(documentJson);
        var root = doc.RootElement.TryGetProperty("root", out var r) ? r : doc.RootElement;
        var numbers = new List<(string, string)>();
        string? subtitle = null;
        Walk(root, inKpi: false, numbers, ref subtitle);
        return new EmailSummary(title, subtitle, numbers);
    }

    private static void Walk(JsonElement e, bool inKpi, List<(string, string)> numbers, ref string? subtitle)
    {
        var attrs = Attrs(e);
        var cls = attrs.GetValueOrDefault("class", "");
        if (attrs.GetValueOrDefault("data-canvario-type", "") == "Kpi") inKpi = true;
        if (HasClass(cls, "rpt-canvas-subtitle") && subtitle is null) subtitle = Clean(TextOf(e));

        if (inKpi)
        {
            if (HasClass(cls, "rpt-kpi-val"))
            {
                var label = numbers.Count > 0 && numbers[^1].Item2 == "" ? numbers[^1].Item1 : "";
                if (numbers.Count > 0 && numbers[^1].Item2 == "") numbers.RemoveAt(numbers.Count - 1);
                numbers.Add((label, Clean(TextOf(e))));
                return;
            }
            if (HasClass(cls, "rpt-kpi-title") || HasClass(cls, "rpt-kpi-label"))
            {
                var text = Clean(TextOf(e));
                if (text.Length > 0)
                {
                    if (numbers.Count > 0 && numbers[^1].Item2 == "") numbers.RemoveAt(numbers.Count - 1);   // a label replaces an earlier title that never got a value
                    numbers.Add((text, ""));
                }
                return;
            }
            if (HasClass(cls, "rpt-kpi-subtitle") && numbers.Count > 0 && numbers[^1].Item2.Length > 0 && Clean(TextOf(e)) is { Length: > 0 } plan)
            {
                numbers[^1] = (numbers[^1].Item1, numbers[^1].Item2 + " (" + plan + ")");
                return;
            }
        }
        if (e.TryGetProperty("children", out var kids) && kids.ValueKind == JsonValueKind.Array)
            foreach (var k in kids.EnumerateArray()) Walk(k, inKpi, numbers, ref subtitle);
        if (inKpi && attrs.GetValueOrDefault("data-canvario-type", "") == "Kpi")
            while (numbers.Count > 0 && numbers[^1].Item2 == "") numbers.RemoveAt(numbers.Count - 1);   // a title with no value is not a number
    }

    private static Dictionary<string, string> Attrs(JsonElement e)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (e.TryGetProperty("attributes", out var a) && a.ValueKind == JsonValueKind.Array)
        {
            var items = a.EnumerateArray().Select(x => x.GetString() ?? "").ToList();
            for (var i = 0; i + 1 < items.Count; i += 2) d[items[i]] = items[i + 1];
        }
        return d;
    }

    private static bool HasClass(string cls, string name) => cls.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(name);

    private static string TextOf(JsonElement e)
    {
        if (e.TryGetProperty("nodeType", out var t) && t.GetInt32() == 3) return e.TryGetProperty("nodeValue", out var v) ? v.GetString() ?? "" : "";
        if (e.TryGetProperty("nodeName", out var n) && n.GetString() is "script" or "style" or "SCRIPT" or "STYLE") return "";
        if (!e.TryGetProperty("children", out var kids) || kids.ValueKind != JsonValueKind.Array) return "";
        return string.Join(" ", kids.EnumerateArray().Select(TextOf));
    }

    private static string Clean(string s) => string.Join(" ", s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static BPS.Canvario.CanvasHeadlines.Summary Shared(EmailSummary s) => new(s.Title, s.Subtitle, s.Numbers);

    /// <summary>The fragment pasted into the message: the title, the subtitle, the picture (when there is one), then the numbers as a small table. Every value is HTML-encoded. The wording lives in the shared Canvas library, so a scheduled email says it the same way.</summary>
    public static string Html(EmailSummary s, string? pictureUri) => BPS.Canvario.CanvasHeadlines.Html(Shared(s), pictureUri);

    /// <summary>The same content as plain text: for an app that takes no HTML or no picture.</summary>
    public static string PlainText(EmailSummary s) => BPS.Canvario.CanvasHeadlines.PlainText(Shared(s));

    /// <summary>The "HTML Format" clipboard text: a header with the byte offsets of the document and the fragment (UTF-8), then the document. Outlook and Word read it to paste only the fragment.</summary>
    public static string CfHtml(string fragment)
    {
        const string prefix = "<html><body>\r\n<!--StartFragment-->";
        const string suffix = "<!--EndFragment-->\r\n</body></html>";
        string Header(int startHtml, int endHtml, int startFragment, int endFragment) =>
            $"Version:0.9\r\nStartHTML:{startHtml:D10}\r\nEndHTML:{endHtml:D10}\r\nStartFragment:{startFragment:D10}\r\nEndFragment:{endFragment:D10}\r\n";
        var headerLength = Encoding.UTF8.GetByteCount(Header(0, 0, 0, 0));   // fixed width, so the offsets can be worked out before they are written
        var startHtml = headerLength;
        var startFragment = startHtml + Encoding.UTF8.GetByteCount(prefix);
        var endFragment = startFragment + Encoding.UTF8.GetByteCount(fragment);
        var endHtml = endFragment + Encoding.UTF8.GetByteCount(suffix);
        return Header(startHtml, endHtml, startFragment, endFragment) + prefix + fragment + suffix;
    }
}
