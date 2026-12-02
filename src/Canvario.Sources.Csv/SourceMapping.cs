using System.Text.Json;

namespace Canvario.Sources.Csv;

/// <summary>Maps a recipe's logical source name (its warehouseId) to a folder of CSV files, in a sources.json kept beside the recipe.
/// INVARIANT: connection details never live in a recipe file; the mapping is a separate local file.
/// NEVER: a folder outside the mapping file's own folder; "..\..\" is refused (recipe and mapping files are untrusted).
/// SEE: docs/decisions/canvario.md.</summary>
public sealed class SourceMapping
{
    public const string FileName = "sources.json";

    private readonly Dictionary<string, string> _folders;

    private SourceMapping(Dictionary<string, string> folders) => _folders = folders;

    /// <summary>Reads <paramref name="mappingPath"/>; every folder is resolved against the file's own folder and must stay inside it.</summary>
    public static SourceMapping Load(string mappingPath)
    {
        var baseDir = Path.GetFullPath(Path.GetDirectoryName(Path.GetFullPath(mappingPath))!) + Path.DirectorySeparatorChar;
        using var doc = JsonDocument.Parse(File.ReadAllText(mappingPath), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
        if (!doc.RootElement.TryGetProperty("sources", out var sources) || sources.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException($"{FileName} needs a \"sources\" object.");

        var folders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in sources.EnumerateObject())
        {
            var type = s.Value.TryGetProperty("type", out var t) ? t.GetString() : null;
            if (!string.Equals(type, "csv", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Source '{s.Name}': only type \"csv\" is supported in this version (got '{type}').");
            var folder = s.Value.TryGetProperty("folder", out var f) ? f.GetString() : null;
            if (string.IsNullOrWhiteSpace(folder))
                throw new InvalidOperationException($"Source '{s.Name}' needs a \"folder\".");
            var full = Path.GetFullPath(Path.Combine(baseDir, folder));
            if (!(full + Path.DirectorySeparatorChar).StartsWith(baseDir, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Source '{s.Name}': folder '{folder}' is outside the folder that holds {FileName}; refused.");
            folders[s.Name] = full;
        }
        return new SourceMapping(folders);
    }

    /// <summary>The folder for a logical source, or null when the mapping does not name it.</summary>
    public string? FolderFor(string logicalSource) => _folders.TryGetValue(logicalSource, out var f) ? f : null;

    /// <summary>Finds the CSV folder for a recipe file: the mapping beside it (if any) names the source; with no mapping file, a folder called "data" beside the recipe is used.
    /// Returns a plain-words problem when neither exists, never a stack trace.</summary>
    public static (string? Folder, string? Problem) Resolve(string recipePath, string logicalSource)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(recipePath))!;
        var mapping = Path.Combine(dir, FileName);
        if (File.Exists(mapping))
        {
            try
            {
                var folder = Load(mapping).FolderFor(logicalSource);
                return folder is null
                    ? (null, $"{FileName} does not name the source '{logicalSource}' that this report uses.")
                    : (folder, null);
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or IOException)
            {
                return (null, $"{FileName} problem: {ex.Message}");
            }
        }
        var data = Path.Combine(dir, "data");
        return Directory.Exists(data)
            ? (data, null)
            : (null, $"No data found for source '{logicalSource}': put a {FileName} beside the recipe, or a folder called \"data\".");
    }
}
