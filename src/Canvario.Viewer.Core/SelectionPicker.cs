using System.Text;
using System.Text.Json;

namespace Canvario.Viewer;

/// <summary>What the person clicked, in the recipe's own words: the block (its id and type) and, when the click landed on one, the bar, point, tile or row with its label and value.
/// <see cref="HighlightBackendNodeId"/> is the page element to outline (the part when there is one, else the block).</summary>
public sealed record Selection(string BlockId, string BlockType, string? PartKind, string? PartLabel, long HighlightBackendNodeId);

/// <summary>Turns the page tree the browser reports (DOM.getDocument as JSON) and the element that was clicked into a <see cref="Selection"/>. Pure: no window, no browser.
/// INVARIANT: reads only the block labels the renderer writes (data-canvario-block / data-canvario-type) and the text the page already shows (a mark's title, a tile's title, a table row);
/// it never reads the recipe file and never returns SQL or anything that is not on the page.
/// SEE: docs/decisions/canvario.md.</summary>
public static class SelectionPicker
{
    private sealed class Node
    {
        public JsonElement Json;
        public Node? Parent;
        public string Name = "";
        public long BackendId;
        public List<Node> Children = [];
        public Dictionary<string, string> Attrs = new(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Null when the click landed outside any block (the page background) or the element is not in the tree.</summary>
    public static Selection? Pick(string documentJson, long hitBackendNodeId)
    {
        using var doc = JsonDocument.Parse(documentJson);
        var root = doc.RootElement.TryGetProperty("root", out var r) ? r : doc.RootElement;
        var byId = new Dictionary<long, Node>();
        var top = Build(root, null, byId);
        if (!byId.TryGetValue(hitBackendNodeId, out var hit)) return null;

        Node? block = null;
        for (var n = hit; n is not null; n = n.Parent)
            if (n.Attrs.ContainsKey("data-canvario-block")) { block = n; break; }
        if (block is null) return null;

        var (part, kind, label) = PartOf(hit, block);

        return new Selection(block.Attrs["data-canvario-block"], block.Attrs.GetValueOrDefault("data-canvario-type", ""), kind, label, (part ?? block).BackendId);
    }

    /// <summary>The text that goes to the clipboard for an AI: which file, which block, which part.</summary>
    public static string ForAi(Selection s, string filePath)
    {
        var sb = new StringBuilder();
        sb.Append("Report file: ").AppendLine(filePath);
        sb.Append("Selected block: id \"").Append(s.BlockId).Append("\" (type ").Append(s.BlockType).Append(") in the report's blocks.");
        if (s.PartLabel is not null) sb.AppendLine().Append("Selected part: ").Append(s.PartKind).Append(" \"").Append(s.PartLabel).Append("\".");
        return sb.ToString();
    }

    private static (Node? Part, string? Kind, string? Label) PartOf(Node hit, Node block)
    {
        for (var n = hit; n is not null && n != block; n = n.Parent)
        {
            var title = n.Children.FirstOrDefault(c => c.Name.Equals("title", StringComparison.OrdinalIgnoreCase));
            if (title is not null && Clean(TextOf(title)) is { Length: > 0 } svgTitle)
                return (n, n.Name.Equals("circle", StringComparison.OrdinalIgnoreCase) ? "point" : n.Name.Equals("rect", StringComparison.OrdinalIgnoreCase) ? "bar" : n.Name.Equals("path", StringComparison.OrdinalIgnoreCase) ? "slice" : "mark", svgTitle);
            if (n.Attrs.TryGetValue("title", out var attrTitle) && Clean(attrTitle) is { Length: > 0 } tile) return (n, "tile", tile);
            if (n.Name.Equals("tr", StringComparison.OrdinalIgnoreCase))
            {
                var cells = n.Children.Where(c => c.Name.Equals("td", StringComparison.OrdinalIgnoreCase) || c.Name.Equals("th", StringComparison.OrdinalIgnoreCase))
                    .Select(c => Clean(TextOf(c))).Where(t => t.Length > 0).ToList();
                if (cells.Count > 0) return (n, "table row", string.Join(" | ", cells));
            }
        }
        return (null, null, null);
    }

    /// <summary>After the page was loaded again: where is the same block (and the same bar, point, tile or row, by its label) now? Null when it is gone.
    /// INVARIANT: matches only on the block id and the text the page shows; never reads the recipe.</summary>
    public static Selection? Find(string documentJson, Selection old)
    {
        using var doc = JsonDocument.Parse(documentJson);
        var root = doc.RootElement.TryGetProperty("root", out var r) ? r : doc.RootElement;
        var byId = new Dictionary<long, Node>();
        Build(root, null, byId);
        var block = byId.Values.FirstOrDefault(n => n.Attrs.TryGetValue("data-canvario-block", out var id) && id == old.BlockId);
        if (block is null) return null;
        var type = block.Attrs.GetValueOrDefault("data-canvario-type", "");
        if (old.PartLabel is null) return new Selection(old.BlockId, type, null, null, block.BackendId);

        var stack = new Stack<Node>([block]);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            var (part, kind, label) = PartOf(n, block);
            if (part == n && kind == old.PartKind && label == old.PartLabel) return new Selection(old.BlockId, type, kind, label, n.BackendId);
            for (var i = n.Children.Count - 1; i >= 0; i--) stack.Push(n.Children[i]);
        }
        return null;
    }

    /// <summary>The "selected" part of the text for an AI, without the file line: one pick as before, several as a numbered list, and the person's note.</summary>
    public static string Section(IReadOnlyList<Selection> picks, string? note)
    {
        var sb = new StringBuilder();
        if (picks.Count == 1)
        {
            var s = picks[0];
            sb.Append("Selected block: id \"").Append(s.BlockId).Append("\" (type ").Append(s.BlockType).Append(") in the report's blocks.");
            if (s.PartLabel is not null) sb.AppendLine().Append("Selected part: ").Append(s.PartKind).Append(" \"").Append(s.PartLabel).Append("\".");
        }
        else if (picks.Count > 1)
        {
            sb.Append("Selected parts (").Append(picks.Count).AppendLine("):");
            for (var i = 0; i < picks.Count; i++)
            {
                var s = picks[i];
                sb.Append(i + 1).Append(". block \"").Append(s.BlockId).Append("\" (type ").Append(s.BlockType).Append(')');
                if (s.PartLabel is not null) sb.Append(", ").Append(s.PartKind).Append(" \"").Append(s.PartLabel).Append('"');
                if (i < picks.Count - 1) sb.AppendLine();
            }
        }
        if (!string.IsNullOrWhiteSpace(note))
        {
            if (sb.Length > 0) sb.AppendLine();
            sb.Append("Note from the person about the selection: ").Append(note.Trim());
        }
        return sb.ToString();
    }

    /// <summary>One or several picks, with the file and an optional note, for the clipboard.</summary>
    public static string ForAi(IReadOnlyList<Selection> picks, string filePath, string? note) =>
        "Report file: " + filePath + Environment.NewLine + Section(picks, note);

    /// <summary>One short line for the bar under the page.</summary>
    public static string Describe(Selection s) =>
        s.PartLabel is null ? $"Selected: block \"{s.BlockId}\" ({s.BlockType})" : $"Selected: {s.PartKind} \"{s.PartLabel}\" in block \"{s.BlockId}\" ({s.BlockType})";

    private static Node Build(JsonElement e, Node? parent, Dictionary<long, Node> byId)
    {
        var n = new Node
        {
            Json = e,
            Parent = parent,
            Name = e.TryGetProperty("nodeName", out var nm) ? nm.GetString() ?? "" : "",
            BackendId = e.TryGetProperty("backendNodeId", out var b) && b.TryGetInt64(out var bi) ? bi : -1,
        };
        if (e.TryGetProperty("attributes", out var a) && a.ValueKind == JsonValueKind.Array)
        {
            var items = a.EnumerateArray().Select(x => x.GetString() ?? "").ToList();
            for (var i = 0; i + 1 < items.Count; i += 2) n.Attrs[items[i]] = items[i + 1];
        }
        if (n.BackendId >= 0) byId[n.BackendId] = n;
        if (e.TryGetProperty("children", out var c) && c.ValueKind == JsonValueKind.Array)
            foreach (var child in c.EnumerateArray()) n.Children.Add(Build(child, n, byId));
        return n;
    }

    private static string TextOf(Node n)
    {
        if (n.Json.TryGetProperty("nodeType", out var t) && t.GetInt32() == 3)
            return n.Json.TryGetProperty("nodeValue", out var v) ? v.GetString() ?? "" : "";
        if (n.Name.Equals("script", StringComparison.OrdinalIgnoreCase) || n.Name.Equals("style", StringComparison.OrdinalIgnoreCase)) return "";
        return string.Join(" ", n.Children.Select(TextOf));
    }

    private static string Clean(string s) => string.Join(" ", s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
