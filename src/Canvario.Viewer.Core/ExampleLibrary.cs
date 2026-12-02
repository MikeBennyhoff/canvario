namespace Canvario.Viewer;

/// <summary>The example reports that ship with the viewer, opened from a writable copy so a person can edit them.
/// INVARIANT: the copy is made once; a file the person already changed is never overwritten, only files that are missing are added.
/// NEVER: writes into the install folder (it may be read-only); everything goes to the copy folder.
/// SEE: docs/decisions/canvario.md.</summary>
public static class ExampleLibrary
{
    /// <summary>The recipe files in the shipped examples folder, in order (sources.json is not a report).</summary>
    public static IReadOnlyList<string> List(string shippedDir) =>
        !Directory.Exists(shippedDir) ? [] :
        Directory.GetFiles(shippedDir, "*.json").Where(f => !Path.GetFileName(f).Equals("sources.json", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Makes sure <paramref name="copyDir"/> holds every shipped file (reports, sources.json, data); returns the path of <paramref name="exampleFile"/> inside it.</summary>
    public static string EnsureCopy(string shippedDir, string copyDir, string exampleFile)
    {
        CopyMissing(shippedDir, copyDir);
        return Path.Combine(copyDir, Path.GetFileName(exampleFile));
    }

    /// <summary>A new report for the person to own: the example saved under the name and folder they chose, with the example's sources.json and data folder beside it when the folder has none.
    /// INVARIANT: never overwrites sources.json or a data file that is already there (the folder may hold another report's data); the recipe itself is written to <paramref name="destRecipePath"/>
    /// (the file dialog has already asked about replacing it). Returns the path of the new report.</summary>
    public static string StartFrom(string shippedDir, string exampleFile, string destRecipePath)
    {
        var dest = Path.GetFullPath(destRecipePath);
        var folder = Path.GetDirectoryName(dest)!;
        Directory.CreateDirectory(folder);
        var sources = Path.Combine(shippedDir, "sources.json");
        if (File.Exists(sources) && !File.Exists(Path.Combine(folder, "sources.json"))) File.Copy(sources, Path.Combine(folder, "sources.json"));
        var data = Path.Combine(shippedDir, "data");
        if (Directory.Exists(data) && !Directory.Exists(Path.Combine(folder, "data"))) CopyMissing(data, Path.Combine(folder, "data"));
        File.Copy(exampleFile, dest, overwrite: true);
        return dest;
    }

    private static void CopyMissing(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from))
        {
            var target = Path.Combine(to, Path.GetFileName(f));
            if (!File.Exists(target)) File.Copy(f, target);
        }
        foreach (var d in Directory.GetDirectories(from))
        {
            if (Path.GetFileName(d).StartsWith('.')) continue;   // history folders are not examples
            CopyMissing(d, Path.Combine(to, Path.GetFileName(d)));
        }
    }

    public static string DefaultCopyDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Canvario", "Examples");
}
