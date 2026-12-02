using System.Globalization;

namespace Canvario.Viewer;

/// <summary>"Open page": a page a report run left behind (a scheduled run's page, a "Save as web page" file) opened read only. It is not a report: no code, no history, no save, no selection.
/// INVARIANT: the viewer draws it exactly like any other page (scripts off, no network); this class only decides whether a file is a page worth showing and what the bar says.
/// NEVER: read the page for data or send it anywhere.</summary>
public static class SavedPage
{
    /// <summary>The longest page the viewer will show: the page cap the viewer draws, in bytes with room for UTF-8.</summary>
    public const long MaxBytes = 8L * 1024 * 1024;

    public static bool LooksLikePageFile(string path) =>
        path.EndsWith(".html", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".htm", StringComparison.OrdinalIgnoreCase);

    /// <summary>null when the text can be shown as a page; otherwise the plain-words problem.</summary>
    public static string? Problem(long bytes, string text)
    {
        if (bytes > MaxBytes) return "That file is larger than 8 MB, too big to be a saved report page.";
        var head = text.AsSpan(0, Math.Min(text.Length, 2048));
        if (head.IndexOf("<html", StringComparison.OrdinalIgnoreCase) < 0 && head.IndexOf("<!doctype", StringComparison.OrdinalIgnoreCase) < 0)
            return "That file is not a saved report page (it does not start like a web page).";
        return null;
    }

    /// <summary>What the bar says: the page is a record of a past moment, not live data.</summary>
    public static string Notice(DateTime savedLocal) =>
        "Saved page from " + savedLocal.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + ", not live. This is a read-only copy of a past run: it cannot be edited or refreshed here.";
}
