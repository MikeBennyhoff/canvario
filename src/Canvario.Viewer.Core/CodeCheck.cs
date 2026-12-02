using System.Text.RegularExpressions;

namespace Canvario.Viewer;

/// <summary>The result of checking text that has not been saved yet.</summary>
public sealed record CodeCheckResult(bool Ok, IReadOnlyList<string> Problems, IReadOnlyList<string> Warnings, int? Line)
{
    /// <summary>One short line for under the code box.</summary>
    public string Summary =>
        !Ok ? "Not valid yet: " + string.Join(" ", Problems.Select(p => p.TrimEnd())) :
        Warnings.Count > 0 ? "Valid, but not used (check the spelling): " + string.Join("; ", Warnings) :
        "Looks valid.";
}

/// <summary>Checks the text in the code box as the person types, before anything is saved: the same shape, structure and spelling checks the viewer applies to a file, with no data needed and no drawing.
/// INVARIANT: pure and fast (no file, no data folder, no drawing); the verdict is the viewer's own (RecipeLoader), so "looks valid" here means the file would be accepted.
/// NEVER: says the report will draw; a missing data file or a draw problem only shows after a save.
/// SEE: docs/decisions/canvario.md.</summary>
public static class CodeCheck
{
    // The JSON parser reports "Path: $.x | LineNumber: 4 | BytePositionInLine: 10." with counts from zero; the person needs "Line 5, column 11".
    private static readonly Regex JsonLine = new(@"(Path: \S+ \| )?LineNumber: (\d+) \| BytePositionInLine: (\d+)\.?", RegexOptions.Compiled);

    public static async Task<CodeCheckResult> RunAsync(string text, CancellationToken ct = default)
    {
        if (text.Length > RecipeLoader.MaxFileBytes) return new CodeCheckResult(false, ["The text is over the 2 MB limit for a report file."], [], null);
        var r = await RecipeLoader.CheckTextAsync("", text, render: false, timeout: null, ct, dataFolder: null).ConfigureAwait(false);
        int? line = null;
        var problems = r.Problems.Select(p =>
        {
            var m = JsonLine.Match(p);
            if (!m.Success) return p;
            line = int.Parse(m.Groups[2].Value) + 1;
            return $"Line {line}, column {int.Parse(m.Groups[3].Value) + 1}: " + JsonLine.Replace(p, "").Trim();
        }).ToList();
        return new CodeCheckResult(r.Ok, problems, r.Warnings, line);
    }
}
