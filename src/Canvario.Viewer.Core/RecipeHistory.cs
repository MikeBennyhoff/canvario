using System.Text;

namespace Canvario.Viewer;

/// <summary>One saved version of a recipe file, newest first in <see cref="RecipeHistory.List"/>.</summary>
public sealed record HistoryEntry(string FilePath, DateTime SavedUtc, string Hash12, bool Ok, long Bytes);

public sealed record RevertResult(bool Done, string Message);

/// <summary>Keeps every version of a recipe the viewer has read (bad ones too) in .canvario\history\&lt;file&gt;\ beside the recipe, and puts one back on request.
/// INVARIANT: a revert is itself undoable (the file it replaces is kept first) and refuses if the file changed since the person looked.
/// INVARIANT: never throws for a missing or locked folder; history is a convenience, the recipe file is the truth. Newest 50 are kept.
/// SEE: docs/decisions/canvario.md.</summary>
public sealed class RecipeHistory
{
    public const int MaxEntries = 50;

    private readonly string _recipePath;
    private readonly string _folder;
    private readonly int _max;
    private static readonly UTF8Encoding Utf8 = new(false);

    public RecipeHistory(string recipePath, int maxEntries = MaxEntries)
    {
        _recipePath = Path.GetFullPath(recipePath);
        _max = Math.Max(1, maxEntries);
        _folder = Path.Combine(Path.GetDirectoryName(_recipePath)!, ".canvario", "history", Path.GetFileName(_recipePath));
    }

    public string Folder => _folder;

    /// <summary>Keeps this version unless it is the same as the newest one already kept. Returns the new entry, or null when nothing was added.</summary>
    public HistoryEntry? Record(string content, string hash, bool ok, DateTime? nowUtc = null)
    {
        try
        {
            if (hash.Length < 12) return null;
            var newest = List().FirstOrDefault();
            if (newest is not null && newest.Hash12 == hash[..12] && newest.Ok == ok) return null;

            Directory.CreateDirectory(_folder);
            var when = nowUtc ?? DateTime.UtcNow;
            var name = $"{when:yyyyMMdd-HHmmssfff}_{hash[..12]}_{(ok ? "ok" : "bad")}.json";
            var path = Path.Combine(_folder, name);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, content, Utf8);
            File.Move(tmp, path, overwrite: true);
            Prune();
            return new HistoryEntry(path, when, hash[..12], ok, Utf8.GetByteCount(content));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Saved versions, newest first.</summary>
    public IReadOnlyList<HistoryEntry> List()
    {
        try
        {
            if (!Directory.Exists(_folder)) return Array.Empty<HistoryEntry>();
            var list = new List<HistoryEntry>();
            foreach (var f in Directory.GetFiles(_folder, "*.json"))
            {
                var parts = Path.GetFileNameWithoutExtension(f).Split('_');
                if (parts.Length != 3 || !DateTime.TryParseExact(parts[0], "yyyyMMdd-HHmmssfff", null, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out var when)) continue;
                list.Add(new HistoryEntry(f, when, parts[1], parts[2] == "ok", new FileInfo(f).Length));
            }
            return list.OrderByDescending(e => e.FilePath, StringComparer.Ordinal).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<HistoryEntry>();
        }
    }

    public string ReadContent(HistoryEntry entry) => File.ReadAllText(entry.FilePath, Encoding.UTF8);

    /// <summary>Puts an old version back as the recipe file. <paramref name="expectedCurrentHash"/> is the fingerprint of the file as the person last saw it;
    /// if the file has changed since (an AI saved again), nothing is done. The version being replaced is kept first, so a revert can be undone.</summary>
    public RevertResult Revert(HistoryEntry entry, string expectedCurrentHash, string? currentText, bool currentOk)
    {
        try
        {
            var folderFull = Path.GetFullPath(_folder) + Path.DirectorySeparatorChar;
            if (!Path.GetFullPath(entry.FilePath).StartsWith(folderFull, StringComparison.OrdinalIgnoreCase) || !File.Exists(entry.FilePath))
                return new RevertResult(false, "That version is not in this file's history.");

            var refused = KeepCurrentOrRefuse(expectedCurrentHash, currentText, currentOk, "nothing was reverted. Reload it first, then choose the version again.");
            if (refused is not null) return new RevertResult(false, refused);

            WriteRecipe(ReadContent(entry), ".canvario-revert.tmp");
            return new RevertResult(true, "Reverted. The version it replaced is still in the history.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new RevertResult(false, "The file could not be written: " + ex.Message);
        }
    }

    /// <summary>Saves text the person typed in the viewer as the recipe file. Same rules as a revert: refuses if the file changed since the editor loaded it
    /// (<paramref name="expectedCurrentHash"/>), keeps the version it replaces, refuses text over the file size limit. Whether the text is a valid report is not decided here:
    /// the normal load shows the problems and keeps the last good page.</summary>
    public RevertResult SaveEdit(string newText, string expectedCurrentHash, string? currentText, bool currentOk)
    {
        try
        {
            if (Utf8.GetByteCount(newText) > RecipeLoader.MaxFileBytes)
                return new RevertResult(false, "That is over the 2 MB limit for a report file, so it was not saved.");

            var refused = KeepCurrentOrRefuse(expectedCurrentHash, currentText, currentOk, "nothing was saved. Use Reload from file, make your change again, then save.");
            if (refused is not null) return new RevertResult(false, refused);

            WriteRecipe(newText, ".canvario-edit.tmp");
            return new RevertResult(true, "Saved. The version it replaced is in the history.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new RevertResult(false, "The file could not be written: " + ex.Message);
        }
    }

    /// <summary>Null when the file on disk still has the fingerprint the person saw (and the current text has been kept in the history); otherwise the refusal text.</summary>
    private string? KeepCurrentOrRefuse(string expectedCurrentHash, string? currentText, bool currentOk, string whatHappens)
    {
        if (!File.Exists(_recipePath)) return null;
        var now = RecipeLoader.HashOf(File.ReadAllText(_recipePath, Encoding.UTF8));
        if (!string.Equals(now, expectedCurrentHash, StringComparison.Ordinal))
            return "The file changed since you looked at it, so " + whatHappens;
        if (currentText is not null) Record(currentText, now, currentOk);
        return null;
    }

    private void WriteRecipe(string text, string tmpSuffix)
    {
        var tmp = _recipePath + tmpSuffix;
        File.WriteAllText(tmp, text, Utf8);
        File.Move(tmp, _recipePath, overwrite: true);
    }

    private void Prune()
    {
        var all = List();
        foreach (var old in all.Skip(_max))
            try { File.Delete(old.FilePath); } catch (IOException) { /* a locked old copy is not worth failing for */ }
    }
}
