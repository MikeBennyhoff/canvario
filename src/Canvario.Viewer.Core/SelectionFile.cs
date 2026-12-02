using System.Text.Json;

namespace Canvario.Viewer;

/// <summary>What is selected right now, written beside the report so an AI that edits files can read it without a paste: <c>.canvario\&lt;report file name&gt;.selection.json</c>.
/// INVARIANT: holds only what the viewer already shows on the selection bar (block id and type, bar or row label, the person's note, the report's path); never data rows, SQL or the recipe's contents.
/// It is rewritten when the selection or note changes and deleted when the selection is cleared. SEE: docs/ai-instructions.md.</summary>
public static class SelectionFile
{
    public static string PathFor(string recipePath) =>
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(recipePath)) ?? ".", ".canvario", Path.GetFileName(recipePath) + ".selection.json");

    public static string Json(string recipePath, IReadOnlyList<Selection> picks, string? note) =>
        JsonSerializer.Serialize(new
        {
            reportFile = Path.GetFullPath(recipePath),
            savedUtc = DateTime.UtcNow.ToString("o"),
            note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
            selected = picks.Select(p => new { blockId = p.BlockId, blockType = p.BlockType, partKind = p.PartKind, partLabel = p.PartLabel }),
        }, new JsonSerializerOptions { WriteIndented = true });

    /// <summary>Writes the file; false when it could not (read-only folder). An empty selection deletes it.</summary>
    public static bool Write(string recipePath, IReadOnlyList<Selection> picks, string? note)
    {
        try
        {
            var file = PathFor(recipePath);
            if (picks.Count == 0) { if (File.Exists(file)) File.Delete(file); return true; }
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, Json(recipePath, picks, note));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
