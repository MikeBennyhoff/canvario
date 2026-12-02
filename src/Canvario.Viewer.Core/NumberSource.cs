using System.Text.Json;
using System.Text.Json.Serialization;
using BPS.Canvario;

namespace Canvario.Viewer;

/// <summary>Where a block's number comes from, in plain words: the aggregate, the column, the table, the grouping, the filters and the period.
/// INVARIANT: reads only the report file the person already has open; never runs a query, never shows SQL, never shows a data value. A block with no query (text, a container) has no source.
/// SEE: docs/decisions/canvario.md.</summary>
public static class NumberSource
{
    private static readonly JsonSerializerOptions Opts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>One sentence, or null when the file cannot be read, the block is not there, or it has no query.</summary>
    public static string? Describe(string recipeText, string blockId)
    {
        CanvasRecipe? recipe;
        try
        {
            using var doc = JsonDocument.Parse(recipeText, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var el = doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("recipe", out var inner) && inner.ValueKind == JsonValueKind.Object ? inner : doc.RootElement;
            recipe = JsonSerializer.Deserialize<CanvasRecipe>(el.GetRawText(), Opts);
        }
        catch (JsonException) { return null; }
        if (recipe?.Blocks is null) return null;

        var block = Find(recipe.Blocks, blockId);
        if (block?.Query is not { } q) return null;

        var what = q.Measures is { Count: > 0 } many
            ? $"{Join(many)} (each {Aggregate(q.Aggregate)})"
            : $"{Aggregate(q.Aggregate)} of {q.Measure}";
        var table = block.Table ?? recipe.Table;
        var schema = block.Table is not null ? block.Schema ?? recipe.Schema : recipe.Schema;
        var parts = new List<string> { $"{Capital(what)}, from table {(string.IsNullOrWhiteSpace(schema) ? "" : schema + ".")}{table}" };
        if (!string.IsNullOrWhiteSpace(q.Dimension)) parts.Add($"grouped by {q.Dimension}" + (!string.IsNullOrWhiteSpace(q.SeriesDimension) ? $" and split by {q.SeriesDimension}" : ""));
        if (q.Limit is { } limit) parts.Add($"{(q.SortDir.Equals("Descending", StringComparison.OrdinalIgnoreCase) ? "top" : "first")} {limit}");
        if (recipe.Period is { } p) parts.Add($"period: {p.Column} from {p.Start} up to, not including, {p.EndExclusive}");
        foreach (var f in recipe.Filters ?? []) parts.Add("filter: " + Filter(f));
        return string.Join("; ", parts) + ".";
    }

    private static CanvasRecipeBlock? Find(IReadOnlyList<CanvasRecipeBlock> blocks, string id)
    {
        foreach (var b in blocks)
        {
            if (b.Id == id) return b;
            if (b.Children is { Count: > 0 } && Find(b.Children, id) is { } hit) return hit;
        }
        return null;
    }

    private static string Aggregate(string a) => a.ToLowerInvariant() switch
    {
        "count" => "the count",
        "avg" => "the average",
        "max" => "the highest",
        "min" => "the lowest",
        _ => "the total",
    };

    private static string Filter(CanvasRecipeFilter f)
    {
        var bits = new List<string>();
        var upper = f.Max ?? f.MaxExclusive;
        if (f.Min is not null && upper is not null) bits.Add($"{f.Column} from {f.Min} to {upper}{(f.MaxExclusive is not null ? " (not including the end)" : "")}");
        else if (f.Min is not null) bits.Add($"{f.Column} at least {f.Min}");
        else if (upper is not null) bits.Add($"{f.Column} up to {upper}");
        if (f.In is { Count: > 0 }) bits.Add($"{f.Column} is one of {Join(f.In)}");
        if (f.NotIn is { Count: > 0 }) bits.Add($"{f.Column} is none of {Join(f.NotIn)}");
        if (f.NotLike is { Count: > 0 }) bits.Add($"{f.Column} does not look like {Join(f.NotLike)}");
        if (f.Subquery is not null) bits.Add($"{f.Column} is in a list from table {f.Subquery.Table}");
        return bits.Count == 0 ? f.Column : string.Join(" and ", bits);
    }

    private static string Join(IReadOnlyList<string> items) => items.Count <= 1 ? string.Join("", items) : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1];
    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
