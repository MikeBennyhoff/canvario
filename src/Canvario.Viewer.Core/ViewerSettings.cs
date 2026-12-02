using System.Text.Json;

namespace Canvario.Viewer;

/// <summary>What the window remembers between runs: its size, place, last file and the recent files, in %LOCALAPPDATA%\Canvario\settings.json.
/// INVARIANT: never throws; a missing or damaged file means defaults. Holds no data rows and no credentials.</summary>
public sealed record ViewerSettings(double? Width = null, double? Height = null, double? Left = null, double? Top = null, string? LastFile = null, IReadOnlyList<string>? Recent = null, bool AutoLoad = false, bool Landscape = false, int PrintScale = 100)
{
    public const int MaxRecent = 8;

    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Canvario", "settings.json");

    public IReadOnlyList<string> RecentFiles => Recent ?? Array.Empty<string>();

    /// <summary>This file first, the rest after it, no duplicates (a path is the same whatever its case), at most <see cref="MaxRecent"/>.</summary>
    public ViewerSettings WithRecent(string path)
    {
        var list = new List<string> { path };
        list.AddRange(RecentFiles.Where(p => !string.Equals(p, path, StringComparison.OrdinalIgnoreCase)));
        return this with { LastFile = path, Recent = list.Take(MaxRecent).ToList() };
    }

    public static ViewerSettings Load(string? path = null)
    {
        try
        {
            path ??= DefaultPath;
            return File.Exists(path) ? JsonSerializer.Deserialize<ViewerSettings>(File.ReadAllText(path)) ?? new ViewerSettings() : new ViewerSettings();
        }
        catch { return new ViewerSettings(); }
    }

    public void Save(string? path = null)
    {
        try
        {
            path ??= DefaultPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* remembering is a convenience; never fail the window over it */ }
    }
}
