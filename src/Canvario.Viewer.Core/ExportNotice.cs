using System.Globalization;
using System.Text.Json;

namespace Canvario.Viewer;

/// <summary>When a report's folder holds data exported from a warehouse (Data-Studio-MCP writes <c>.canvario-export.json</c> beside the report), say so: when it was exported and when it expires, and shout once it has expired.
/// INVARIANT: reads only that small marker (dates and the client name), never a data file; a missing or unreadable marker says nothing.</summary>
public static class ExportNotice
{
    public const string MarkerFile = ".canvario-export.json";

    public sealed record Notice(string Text, bool Expired, IReadOnlyList<string>? Changed = null);

    public static Notice? For(string recipePath, DateTime nowUtc)
    {
        try
        {
            var marker = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(recipePath)) ?? ".", MarkerFile);
            if (!File.Exists(marker) || new FileInfo(marker).Length > 64 * 1024) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(marker));
            DateTime? Date(string name) =>
                doc.RootElement.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String
                && DateTime.TryParse(p.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) ? d : null;
            var client = doc.RootElement.TryGetProperty("client", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
            var exported = Date("exportedUtc");
            var expires = Date("expiresUtc");
            if (exported is null && expires is null) return null;

            var changed = ChangedFiles(doc.RootElement, Path.GetDirectoryName(marker)!);
            var changedText = changed.Count == 0 ? "" : " DATA CHANGED since it was exported: " + string.Join(", ", changed) + ".";
            var who = string.IsNullOrWhiteSpace(client) ? "" : $" for {client}";
            if (expires is { } e && nowUtc >= e)
                return new($"This report's data was exported{who} on {Day(exported)} and EXPIRED on {Day(e)}. Delete the data folder, or ask for purge_canvas_exports.{changedText}", true, changed);
            return new($"This folder holds customer data exported{who} on {Day(exported)}" + (expires is { } x ? $", meant to be deleted by {Day(x)}." : " (no expiry was recorded).") + changedText, false, changed);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The CSV files the marker lists with a SHA-256 whose content now differs (or that are gone). A person may edit a CSV on purpose, so this only says so; it never refuses to open.</summary>
    private static IReadOnlyList<string> ChangedFiles(JsonElement marker, string folder)
    {
        var changed = new List<string>();
        if (!marker.TryGetProperty("tables", out var tables) || tables.ValueKind != JsonValueKind.Array) return changed;
        foreach (var t in tables.EnumerateArray())
        {
            if (!t.TryGetProperty("file", out var f) || f.ValueKind != JsonValueKind.String || !t.TryGetProperty("sha256", out var h) || h.ValueKind != JsonValueKind.String) continue;
            var relative = f.GetString() ?? "";
            var full = Path.GetFullPath(Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;   // a marker cannot point outside its folder
            if (!File.Exists(full)) { changed.Add(Path.GetFileName(relative) + " (missing)"); continue; }
            using var sha = System.Security.Cryptography.SHA256.Create();
            using var stream = File.OpenRead(full);
            var hex = Convert.ToHexString(sha.ComputeHash(stream));
            if (!hex.Equals(h.GetString(), StringComparison.OrdinalIgnoreCase)) changed.Add(Path.GetFileName(relative));
        }
        return changed;
    }

    private static string Day(DateTime? d) => d is { } v ? v.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "an unknown date";
}
