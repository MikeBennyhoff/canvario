using System.Text.Json;
using BPS.Canvario;

namespace Canvario.Cli;

/// <summary>The task-specific checks of a scoring task, run on a recipe that already draws. Returns the failures (empty = the task is met).
/// Keys (all optional): blocks, table, columns, aggregates, renderAs, valueType, filterColumns, hasPeriod, hasJoin, limit, seriesDimension, minBlocks, maxBlocks,
/// textContains, keepIds, unchanged, mustDiffer. A recipe is read, never run: nothing here depends on the model that wrote it.
/// SEE: docs/scoring.md.</summary>
public static class TaskChecks
{
    private static readonly JsonSerializerOptions Compact = new();

    public static List<string> Run(CanvasRecipe recipe, CanvasRecipe? start, JsonElement checks)
    {
        var fail = new List<string>();
        var all = Walk(recipe.Blocks).ToList();
        var leaves = all.Where(b => b.Query is not null).ToList();

        var types = all.Select(b => b.Type.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var columns = leaves.SelectMany(b => Columns(b.Query!)).Concat(FilterColumns(recipe, leaves)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var aggregates = leaves.Select(b => b.Query!.Aggregate).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var renderAs = leaves.Select(b => b.Query!.RenderAs).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var texts = Texts(recipe, all);

        foreach (var p in checks.EnumerateObject())
        {
            switch (p.Name)
            {
                case "blocks":
                    foreach (var t in Strings(p.Value)) if (!types.Contains(t)) fail.Add($"needs a {t} block");
                    break;
                case "table":
                    if (!string.Equals(recipe.Table, p.Value.GetString(), StringComparison.OrdinalIgnoreCase)) fail.Add($"table should be {p.Value.GetString()}");
                    break;
                case "columns":
                    foreach (var c in Strings(p.Value)) if (!columns.Contains(c)) fail.Add($"does not use column {c}");
                    break;
                case "aggregates":
                    foreach (var a in Strings(p.Value)) if (!aggregates.Contains(a)) fail.Add($"needs aggregate {a}");
                    break;
                case "renderAs":
                    foreach (var r in Strings(p.Value)) if (!renderAs.Contains(r)) fail.Add($"needs renderAs {r}");
                    break;
                case "valueType":
                    foreach (var v in Strings(p.Value)) if (!leaves.Any(b => string.Equals(b.Query!.ValueType, v, StringComparison.OrdinalIgnoreCase))) fail.Add($"needs valueType {v}");
                    break;
                case "filterColumns":
                    foreach (var c in Strings(p.Value)) if (!FilterColumns(recipe, leaves).Contains(c, StringComparer.OrdinalIgnoreCase)) fail.Add($"needs a filter on {c}");
                    break;
                case "hasPeriod":
                    if (p.Value.GetBoolean() != (recipe.Period is not null)) fail.Add(p.Value.GetBoolean() ? "needs a period" : "should not have a period");
                    break;
                case "hasJoin":
                    if (p.Value.GetBoolean() != (recipe.Join is not null)) fail.Add(p.Value.GetBoolean() ? "needs a join" : "should not have a join");
                    break;
                case "limit":
                    if (!leaves.Any(b => b.Query!.Limit == p.Value.GetInt32())) fail.Add($"needs a limit of {p.Value.GetInt32()}");
                    break;
                case "seriesDimension":
                    if (!leaves.Any(b => string.Equals(b.Query!.SeriesDimension, p.Value.GetString(), StringComparison.OrdinalIgnoreCase))) fail.Add($"needs seriesDimension {p.Value.GetString()}");
                    break;
                case "minBlocks":
                    if (all.Count < p.Value.GetInt32()) fail.Add($"has {all.Count} blocks, needs at least {p.Value.GetInt32()}");
                    break;
                case "maxBlocks":
                    if (all.Count > p.Value.GetInt32()) fail.Add($"has {all.Count} blocks, should have at most {p.Value.GetInt32()}");
                    break;
                case "textContains":
                    foreach (var s in Strings(p.Value)) if (!texts.Any(x => x.Contains(s, StringComparison.OrdinalIgnoreCase))) fail.Add($"no title, label or text mentions \"{s}\"");
                    break;
                case "keepIds":
                    foreach (var id in Strings(p.Value)) if (!all.Any(b => b.Id == id)) fail.Add($"block '{id}' was removed");
                    break;
                case "unchanged":
                    if (start is null) { fail.Add("the task has no start recipe to compare with"); break; }
                    var before = Walk(start.Blocks).ToDictionary(b => b.Id);
                    foreach (var id in Strings(p.Value))
                        if (!before.TryGetValue(id, out var was) || !all.Any(b => b.Id == id) ||
                            JsonSerializer.Serialize(was, Compact) != JsonSerializer.Serialize(all.First(b => b.Id == id), Compact))
                            fail.Add($"block '{id}' should not have changed");
                    break;
                case "mustDiffer":
                    if (p.Value.GetBoolean() && start is not null && JsonSerializer.Serialize(recipe, Compact) == JsonSerializer.Serialize(start, Compact)) fail.Add("the recipe is the same as the one it started from");
                    break;
                default:
                    fail.Add($"unknown check '{p.Name}' in the task file");
                    break;
            }
        }
        return fail;
    }

    private static IEnumerable<string> Strings(JsonElement e) => e.ValueKind == JsonValueKind.Array ? e.EnumerateArray().Select(x => x.GetString()!) : [e.GetString()!];

    private static IEnumerable<CanvasRecipeBlock> Walk(IEnumerable<CanvasRecipeBlock> blocks)
    {
        foreach (var b in blocks)
        {
            yield return b;
            if (b.Children is not null) foreach (var c in Walk(b.Children)) yield return c;
        }
    }

    private static IEnumerable<string> Columns(CanvasLeafQuery q)
    {
        var all = new List<string?> { q.Measure, q.Dimension, q.SeriesDimension, q.BreakdownDimension, q.BreakdownCountColumn, q.BreakdownValueMeasure, q.OverlayMeasure,
            q.Overlay2Measure, q.PlanMeasure, q.TotalCountColumn, q.TotalValueMeasure, q.PriorPeriodColumn, q.SparklineDimension, q.MarginMeasure, q.ColumnDimension };
        if (q.Measures is not null) all.AddRange(q.Measures);
        if (!string.IsNullOrEmpty(q.Sort) && !q.Sort.Equals("Value", StringComparison.OrdinalIgnoreCase)) all.Add(q.Sort);
        return all.Where(s => !string.IsNullOrWhiteSpace(s) && s != "ignored")!;
    }

    private static IEnumerable<string> FilterColumns(CanvasRecipe recipe, List<CanvasRecipeBlock> leaves)
    {
        var cols = new List<string>();
        if (recipe.Filters is not null) cols.AddRange(recipe.Filters.Select(f => f.Column));
        if (recipe.Period is not null) cols.Add(recipe.Period.Column);
        foreach (var b in leaves) if (b.Query!.Filters is not null) cols.AddRange(b.Query.Filters.Select(f => f.Column));
        return cols;
    }

    private static List<string> Texts(CanvasRecipe recipe, List<CanvasRecipeBlock> all)
    {
        var t = new List<string?> { recipe.Title, recipe.Subtitle, recipe.Eyebrow, recipe.SourceLine };
        foreach (var b in all) { t.Add(b.Title); t.Add(b.Subtitle); t.Add(b.Label); t.Add(b.Text); t.Add(b.Caption); }
        return t.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!).ToList();
    }
}
