using System.Globalization;
using System.Text.Json;

namespace Canvario.Viewer;

/// <summary>"Open requests": a file Data-Studio-MCP wrote (<c>requests.json</c>) listing what readers asked to have changed in a report: who, the ask in their words, the part they pointed at, the status, and the report file to open.
/// INVARIANT: read only; the viewer reads the list and the report files beside it and nothing else. A request file name is taken from the list only if it is a plain file name in the same folder.
/// NEVER: sends, closes or changes a request: that is Data-Studio-MCP's close_canvas_request.</summary>
public static class RequestList
{
    public const string Kind = "canvario-requests";
    public const long MaxBytes = 2L * 1024 * 1024;

    public sealed record Entry(string RequestId, string Title, string? Note, string? ClientKey, string? RequestedBy, DateTime? RequestedUtc, string Status, string File);

    /// <summary>The entries of a requests file, or null with the plain-words problem.</summary>
    public static IReadOnlyList<Entry>? Parse(string json, out string? problem)
    {
        problem = null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || Str(doc.RootElement, "kind") != Kind || !doc.RootElement.TryGetProperty("requests", out var list) || list.ValueKind != JsonValueKind.Array)
            { problem = "That file is not a list of report requests written by Data-Studio-MCP (list_canvas_requests with outFolder)."; return null; }
            var entries = new List<Entry>();
            foreach (var e in list.EnumerateArray())
            {
                var file = Str(e, "file");
                if (file is null || file != Path.GetFileName(file) || !file.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;   // never a path: only a file beside the list
                entries.Add(new Entry(Str(e, "requestId") ?? "", Str(e, "title") ?? "(no title)", Str(e, "note"), Str(e, "clientKey"), Str(e, "requestedBy"),
                    DateTime.TryParse(Str(e, "requestedUtc"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) ? t : null,
                    Str(e, "status") ?? "open", file));
            }
            return entries;
        }
        catch (JsonException) { problem = "That file could not be read as a list of report requests."; return null; }
    }

    /// <summary>The "Selected part" lines of the ask (what the person pointed at), or null when the ask names none.</summary>
    public static string? SelectedPart(string? note)
    {
        if (string.IsNullOrWhiteSpace(note)) return null;
        var lines = note.Replace("\r\n", "\n").Split('\n');
        var i = Array.FindIndex(lines, l => l.TrimStart().StartsWith("Selected part", StringComparison.OrdinalIgnoreCase));
        return i < 0 ? null : string.Join(Environment.NewLine, lines[i..]).Trim();
    }

    /// <summary>One list row: status, title, who and when.</summary>
    public static string Row(Entry e) =>
        $"[{e.Status}] {e.Title}" + (e.RequestedBy is { Length: > 0 } by ? $"  ({by}" + (e.RequestedUtc is { } t ? $", {t.ToLocalTime():yyyy-MM-dd}" : "") + ")" : "");

    /// <summary>The detail pane: the ask in the person's words, then what they pointed at.</summary>
    public static string Detail(Entry e)
    {
        var note = string.IsNullOrWhiteSpace(e.Note) ? "(no note)" : e.Note.Trim();
        return $"{e.Title}{Environment.NewLine}Status: {e.Status}" + (e.ClientKey is { Length: > 0 } c ? $"{Environment.NewLine}Client: {c}" : "") + $"{Environment.NewLine}{Environment.NewLine}{note}"
            + (SelectedPart(e.Note) is null ? $"{Environment.NewLine}{Environment.NewLine}(No part of the report was pointed at.)" : "");
    }

    private static string? Str(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
