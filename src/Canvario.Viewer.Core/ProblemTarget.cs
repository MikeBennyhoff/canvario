using System.Text.RegularExpressions;

namespace Canvario.Viewer;

/// <summary>Where in the file a problem on the red bar points: a line the message names ("Line 3, column 5"), or the block it names ('k': ...) found by its id in the text.
/// INVARIANT: reads only the problem message and the text of the report file the person already has open; changes nothing.</summary>
public static partial class ProblemTarget
{
    [GeneratedRegex(@"Line (\d+)")]
    private static partial Regex LineWords();

    [GeneratedRegex(@"^\W*'([^']+)'")]
    private static partial Regex QuotedId();

    /// <summary>1-based line number, or null when the message does not say and no block id in it is found in the file.</summary>
    public static int? LineFor(string problem, string fileText)
    {
        var m = LineWords().Match(problem);
        if (m.Success && int.TryParse(m.Groups[1].Value, out var n) && n >= 1) return n;

        var q = QuotedId().Match(problem);
        if (!q.Success) return null;
        var find = Regex.Match(fileText, @"""id""\s*:\s*""" + Regex.Escape(q.Groups[1].Value) + @"""");
        if (!find.Success) return null;
        var line = 1;
        for (var i = 0; i < find.Index; i++) if (fileText[i] == '\n') line++;
        return line;
    }
}
