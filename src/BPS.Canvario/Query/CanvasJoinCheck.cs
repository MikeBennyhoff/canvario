namespace BPS.Canvario;

/// <summary>Finds the joins a recipe uses and checks each one for uniqueness before the render.
/// WHY: a LEFT JOIN to a table where the join column repeats multiplies the base rows, so every total through it is too high with no error.
/// INVARIANT: one small query per distinct join; it adds nothing to the page.
/// SEE: docs/decisions/canvas-library.md</summary>
public static class CanvasJoinCheck
{
    /// <summary>One distinct join, the schema its table resolves to, and the blocks that use it.</summary>
    public sealed record JoinUse(CanvasRecipeJoin Join, string? Schema, IReadOnlyList<string> BlockIds);

    public static IReadOnlyList<JoinUse> JoinsUsed(CanvasRecipe recipe)
    {
        var uses = new Dictionary<string, (CanvasRecipeJoin Join, string? Schema, List<string> Blocks)>(StringComparer.OrdinalIgnoreCase);
        void Walk(IEnumerable<CanvasRecipeBlock> blocks)
        {
            foreach (var b in blocks)
            {
                if (b.IsContainer) { Walk(b.Children ?? Array.Empty<CanvasRecipeBlock>()); continue; }
                if (!b.IsDataLeaf) continue;
                // A block that names its own Table uses its own BlockJoin; otherwise the recipe-wide Join.
                var join = b.Table is not null ? b.BlockJoin : recipe.Join;
                if (join is null) continue;
                var baseSchema = b.Table is not null ? b.Schema ?? recipe.Schema : recipe.Schema;
                var schema = join.Schema ?? baseSchema;
                var key = $"{schema}|{join.Table}|{join.RightColumn}";
                if (!uses.TryGetValue(key, out var entry)) uses[key] = entry = (join, schema, new List<string>());
                entry.Blocks.Add(b.Id);
            }
        }
        Walk(recipe.Blocks);
        return uses.Values.Select(u => new JoinUse(u.Join, u.Schema, u.Blocks)).ToList();
    }

    /// <summary>A warning when <paramref name="repeatedValues"/> (values of the join column that
    /// appear more than once in the joined table) is above zero; otherwise null.</summary>
    public static CanvasLintFinding? Evaluate(JoinUse use, long repeatedValues)
    {
        if (repeatedValues <= 0) return null;
        var table = string.IsNullOrEmpty(use.Schema) ? use.Join.Table : $"{use.Schema}.{use.Join.Table}";
        return new CanvasLintFinding("join_not_unique", string.Join(", ", use.BlockIds), $"join {table}.{use.Join.RightColumn}",
            $"The join to {table} on {use.Join.RightColumn} is not unique: {repeatedValues:N0} value(s) appear more than once there, "
            + "so matching rows are repeated and totals through this join can come out too high. "
            + $"Join to a table that is unique on {use.Join.RightColumn}, or to a reporting view that is.");
    }
}
