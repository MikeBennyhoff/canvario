using System.Net;

namespace BPS.Canvario;

/// <summary>The one HTML-escape helper every renderer in this project uses.
/// WHY: its own tiny static, so no host that references this project has to pull in
/// another host's web code just to escape a string.
/// SEE: docs/decisions/canvas-library.md</summary>
internal static class CanvasHtml
{
    public static string H(string? s) => WebUtility.HtmlEncode(s ?? "");
}

/// <summary>Recipe-supplied CSS fragments that land INSIDE an attribute (`style="background:…"`, `class="…"`).
/// NEVER: rely on HTML-encoding there; <c>x"&gt;&lt;img onerror=…&gt;</c> closes the attribute first, so colors and classes are validated here.
/// WHY: unvalidated <c>format.categoryColors</c> and <c>thresholds[].cssClass</c> let a User-tier recipe run script in an Admin's dashboard (snapshots are served as raw HTML).
/// Public because the Canvas Scheduler renders the same recipes.</summary>
public static class CanvasCss
{
    private static readonly System.Text.RegularExpressions.Regex Color = new(
        @"^(#[0-9a-fA-F]{3,8}|(rgb|rgba|hsl|hsla)\([0-9.%\s,/]+\)|var\(--[A-Za-z0-9_-]+\)|[A-Za-z]{3,20})$",
        System.Text.RegularExpressions.RegexOptions.Compiled);
    private static readonly System.Text.RegularExpressions.Regex ClassList = new(
        @"^[A-Za-z_-][A-Za-z0-9_-]*( [A-Za-z_-][A-Za-z0-9_-]*)*$", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>A hex, rgb()/hsl(), var(--token) or named colour, or the neutral token when the value is anything else.</summary>
    public static string SafeCssColor(string? value)
    {
        var v = (value ?? "").Trim();
        return v.Length > 0 && Color.IsMatch(v) ? v : "var(--faint)";
    }

    /// <summary>True for http(s)://, mailto: and relative targets (`/path`, `#anchor`, `page.html`); false for any other scheme
    /// (`javascript:`, `data:`, `vbscript:`...). NEVER let a recipe link carry script.</summary>
    public static bool IsSafeHref(string? href)
    {
        var h = (href ?? "").Trim();
        if (h.Length == 0 || h.Any(char.IsControl)) return false;
        var colon = h.IndexOf(':');
        var slash = h.IndexOf('/');
        var hasScheme = colon > 0 && (slash < 0 || colon < slash) && h[..colon].All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.');
        if (!hasScheme) return true;   // relative
        var scheme = h[..colon].ToLowerInvariant();
        return scheme is "http" or "https" or "mailto";
    }

    /// <summary>One or more plain class names, or "" when the value is anything else.</summary>
    public static string SafeCssClass(string? value)
    {
        var v = (value ?? "").Trim();
        return v.Length > 0 && ClassList.IsMatch(v) ? v : "";
    }
}

/// <summary><c>ToDictionary</c> that survives duplicate keys. Dimension keys are FORMATTED values, so NULL and '' both become "", "1" and
/// "1.0" collapse, and a sort column added to GROUP BY can yield two rows per category.
/// INVARIANT: numeric values for one key are summed (same bucket); anything else keeps the first row.
/// WHY: plain <c>ToDictionary</c> threw <c>ArgumentException</c> and failed the whole render.</summary>
internal static class CanvasLookup
{
    public static Dictionary<TKey, TValue> ToDictionaryTolerant<T, TKey, TValue>(this IEnumerable<T> rows, Func<T, TKey> key, Func<T, TValue> value)
        where TKey : notnull
    {
        var d = new Dictionary<TKey, TValue>();
        foreach (var r in rows)
        {
            var k = key(r); var v = value(r);
            if (!d.TryGetValue(k, out var existing)) { d[k] = v; continue; }
            if (existing is double a && v is double b) d[k] = (TValue)(object)(a + b);
            // otherwise the first row wins
        }
        return d;
    }
}
