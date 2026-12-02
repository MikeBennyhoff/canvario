namespace BPS.Canvario;

/// <summary>Structural check of a recipe's block tree: what the renderer would refuse later, found up front. Null when sound, else one plain message naming the block.
/// INVARIANT: pure; no I/O, no package or project references (this project has none on purpose).
/// WHY here: save_canvas_recipe, render and the Canvario viewer must give a recipe the SAME verdict.
/// SEE: docs/decisions/canvario.md (CanvasRecipeTools.ValidateRecipeStructure forwards here).</summary>
public static class CanvasRecipeValidator
{
    public static string? ValidateStructure(IReadOnlyList<CanvasRecipeBlock> blocks)
    {
        foreach (var block in blocks)
        {
            if (block.IsContainer)
            {
                var childError = ValidateStructure(block.Children ?? Array.Empty<CanvasRecipeBlock>());
                if (childError is not null) return childError;
                continue;
            }
            if (block.Highlights is { Count: > 0 } hl)
            {
                if (block.Type is not (CanvasRecipeBlockType.Bar or CanvasRecipeBlockType.Line))
                    return $"'{block.Id}': highlights belong on a Bar or Line block only, not {block.Type}.";
                if (hl.Count > CanvasHighlight.MaxPerBlock)
                    return $"'{block.Id}': at most {CanvasHighlight.MaxPerBlock} highlights per block.";
                foreach (var h in hl)
                {
                    if (string.IsNullOrWhiteSpace(h.Label))
                        return $"'{block.Id}': a highlight needs the label of the bar or point to colour.";
                    if (!CanvasHighlight.Colors.Contains(h.Color ?? "", StringComparer.OrdinalIgnoreCase))
                        return $"'{block.Id}': highlight colour '{h.Color}' is not one of {string.Join(", ", CanvasHighlight.Colors)}.";
                }
                var dup = hl.GroupBy(h => h.Label.Trim(), StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
                if (dup is not null) return $"'{block.Id}': the label '{dup.Key}' is highlighted twice.";
            }
            if (block.Type == CanvasRecipeBlockType.Text) continue;
            if (block.Query is null) return $"{block.Type} leaf '{block.Id}' needs a Query.";
            if (block.Type is CanvasRecipeBlockType.Table or CanvasRecipeBlockType.Matrix && block.Query.ColumnDimension is not null)
                return $"'{block.Id}': matrix ColumnDimension (a true two-dimension crosstab) is not yet built.";
            if (block.Type is CanvasRecipeBlockType.Line or CanvasRecipeBlockType.Bar or CanvasRecipeBlockType.Table
                && block.Query.Dimension is null && block.Query.SeriesDimension is null)
                return $"'{block.Id}': {block.Type} leaf needs a Dimension.";
            // A measure is required to build any query: the one thing the render-time identifier check
            // trips on ("measure '' is not a valid identifier", naming no block). Kpi may use a strip
            // (measures) or a breakdown instead; a Bar with seriesSources uses the literal "ignored".
            var hasMeasure = !string.IsNullOrWhiteSpace(block.Query.Measure);
            var kpiAlt = block.Type == CanvasRecipeBlockType.Kpi
                && (block.Query.Measures is { Count: > 0 } || !string.IsNullOrWhiteSpace(block.Query.BreakdownDimension));
            if (!hasMeasure && !kpiAlt)
                return $"'{block.Id}': {block.Type} leaf needs query.measure"
                    + (block.Type == CanvasRecipeBlockType.Kpi ? " (or query.measures for a strip, or query.breakdownDimension)." : "; query.measures is only for a Kpi strip.");
            // Same requirement CanvasSqlQueryBuilder.BuildTotal enforces at render time.
            if (block.Query.TotalLabel is not null && block.Query.TotalCountColumn is null && block.Query.TotalValueMeasure is null)
                return $"'{block.Id}': totalLabel is set but needs at least one of totalCountColumn/totalValueMeasure.";
        }
        return null;
    }
}
