namespace BPS.Canvario;

/// <summary>A workbook built straight from query rows, not from the presentation layer.
/// Owns the export record (not a <see cref="CanvasRecipe"/>/<see cref="CanvasPage"/> input): one warehouse per export (as CanvasRecipe.WarehouseId), each sheet naming its own table.
/// NEVER: make it a CanvasRecipe variant; a recipe is a LAYOUT tree bound to one table, an export has no layout and pulls sheets from DIFFERENT tables.
/// SEE: docs/decisions/canvas-library.md</summary>
public sealed record CanvasDataExport(
    string Id,
    string Title,
    string WarehouseId,
    IReadOnlyList<CanvasExportSheet> Sheets);

/// <summary>One sheet of a <see cref="CanvasDataExport"/> workbook. <see cref="Query"/> reuses
/// <see cref="CanvasLeafQuery"/> verbatim for its QUERY-SHAPING fields only (Measure, Dimension,
/// Aggregate, Sort, SortDir, Limit) — the same grouped (Dimension, aggregate Measure) shape a
/// Table/Matrix leaf's query already produces, run through the exact same
/// <see cref="CanvasSqlQueryBuilder.BuildTable"/> SQL builder a presentation recipe's Table leaf
/// uses. Every OTHER field on <see cref="CanvasLeafQuery"/> — RenderAs, ValueScale, ValueType,
/// SeriesDimension/Overlay*/BreakdownDimension/sparkline fields — exists purely to shape how a
/// value is DRAWN on an HTML page and is genuinely ignored here, not "rendered differently": an
/// export sheet's cells are the query's real typed values, never routed through FormatMoney/
/// FormatValue or any other display-string formatting.</summary>
public sealed record CanvasExportSheet(
    /// <summary>Becomes the Excel tab name — sanitized/deduped the same way
    /// <c>XlsxBuilder.SheetName</c> already handles for the data dictionary export (max 31 chars,
    /// no <c>: \ / ? * [ ]</c>, unique within the workbook).</summary>
    string SheetTitle,
    /// <summary>Each sheet names its OWN table — the one real difference from
    /// <see cref="CanvasRecipe"/>'s one-table-per-recipe rule; see this type's own doc comment
    /// for why that constraint doesn't carry over to an export.</summary>
    string Table,
    CanvasLeafQuery Query,
    string? Schema = null,
    CanvasRecipeJoin? Join = null,
    IReadOnlyList<CanvasRecipeFilter>? Filters = null);
