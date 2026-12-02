using System.Text.Json;
using System.Text.Json.Nodes;

namespace Canvario.Viewer;

/// <summary>What changed between two versions of a report file, in a few words for the blue bar ("2 blocks changed, 1 added"), and a line-by-line comparison for the History panel.
/// INVARIANT: pure text comparison of the two files the person already has; no data, no rendering, never changes a file.</summary>
public static class RecipeDiff
{
    /// <summary>Null when either text is not a readable report or nothing that matters changed. Blocks are matched by id; a container is compared without its children.</summary>
    public static string? Summarize(string? oldText, string? newText)
    {
        if (oldText is null || newText is null) return null;
        if (Parse(oldText) is not { } a || Parse(newText) is not { } b) return null;

        var blocksA = Flatten(a["blocks"] as JsonArray);
        var blocksB = Flatten(b["blocks"] as JsonArray);
        var added = blocksB.Keys.Except(blocksA.Keys).ToList();
        var removed = blocksA.Keys.Except(blocksB.Keys).ToList();
        var changed = blocksA.Keys.Intersect(blocksB.Keys).Where(k => blocksA[k] != blocksB[k]).ToList();

        var restA = Without(a, "blocks");
        var restB = Without(b, "blocks");
        var settingsChanged = Compact(restA) != Compact(restB);
        var onlyTitle = settingsChanged && Compact(Without(restA, "title")) == Compact(Without(restB, "title"));

        var parts = new List<string>();
        if (changed.Count > 0) parts.Add($"{changed.Count} {(changed.Count == 1 ? "block" : "blocks")} changed ({Names(changed)})");
        if (added.Count > 0) parts.Add($"{added.Count} added ({Names(added)})");
        if (removed.Count > 0) parts.Add($"{removed.Count} removed ({Names(removed)})");
        if (settingsChanged) parts.Add(onlyTitle ? "the title changed" : "report settings changed (title, source, filters or period)");
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    /// <summary>Changed lines only, each with one line of context; "- " was in the older text, "+ " is in the newer. Very large texts are not compared.</summary>
    public static string Lines(string older, string newer, int maxLines = 2000)
    {
        var a = older.Replace("\r\n", "\n").Split('\n');
        var b = newer.Replace("\r\n", "\n").Split('\n');
        if (a.Length > maxLines || b.Length > maxLines) return "The files are too long to compare line by line.";

        var lcs = new int[a.Length + 1, b.Length + 1];
        for (var i = a.Length - 1; i >= 0; i--)
            for (var j = b.Length - 1; j >= 0; j--)
                lcs[i, j] = a[i] == b[j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);

        var ops = new List<(char Mark, string Text)>();
        int x = 0, y = 0;
        while (x < a.Length && y < b.Length)
        {
            if (a[x] == b[y]) { ops.Add((' ', a[x])); x++; y++; }
            else if (lcs[x + 1, y] >= lcs[x, y + 1]) ops.Add(('-', a[x++]));
            else ops.Add(('+', b[y++]));
        }
        while (x < a.Length) ops.Add(('-', a[x++]));
        while (y < b.Length) ops.Add(('+', b[y++]));

        if (ops.All(o => o.Mark == ' ')) return "No differences.";
        var keep = new bool[ops.Count];
        for (var i = 0; i < ops.Count; i++)
            if (ops[i].Mark != ' ') for (var k = Math.Max(0, i - 1); k <= Math.Min(ops.Count - 1, i + 1); k++) keep[k] = true;

        var lines = new List<string>();
        for (var i = 0; i < ops.Count; i++)
        {
            if (!keep[i]) { if (lines.Count > 0 && lines[^1] != "…") lines.Add("…"); continue; }
            lines.Add($"{ops[i].Mark} {ops[i].Text}");
        }
        return string.Join(Environment.NewLine, lines);
    }

    private static JsonObject? Parse(string text)
    {
        try
        {
            var node = JsonNode.Parse(text, null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (node is not JsonObject obj) return null;
            return obj["recipe"] is JsonObject inner ? inner : obj;
        }
        catch (JsonException) { return null; }
    }

    private static Dictionary<string, string> Flatten(JsonArray? blocks)
    {
        var map = new Dictionary<string, string>();
        void Walk(JsonArray? arr)
        {
            if (arr is null) return;
            foreach (var n in arr.OfType<JsonObject>())
            {
                var id = n["id"]?.ToString();
                if (id is not null) map[id] = Compact(Without(n, "children"));
                Walk(n["children"] as JsonArray);
            }
        }
        Walk(blocks);
        return map;
    }

    private static JsonObject Without(JsonObject o, string name)
    {
        var copy = (JsonObject)o.DeepClone();
        copy.Remove(name);
        return copy;
    }

    private static string Compact(JsonObject o) => o.ToJsonString();

    private static string Names(List<string> ids) => string.Join(", ", ids.Take(3)) + (ids.Count > 3 ? ", …" : "");
}
