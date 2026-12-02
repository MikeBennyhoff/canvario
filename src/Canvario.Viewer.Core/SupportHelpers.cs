using System.Text;

namespace Canvario.Viewer;

/// <summary>The text for Help > Copy problem report: what a person can paste into an email or an issue so someone can help.
/// INVARIANT: the viewer version, the system, the report's FILE NAME (never its folder path, contents, data rows or SQL), and the problems the red bar shows. It is copied, never sent; the person reads it before pasting.</summary>
public static class ProblemReport
{
    public static string Build(string viewerVersion, string system, string webViewVersion, string? reportPath, string? stateWord, IReadOnlyList<string> problems)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Canvario problem report");
        sb.AppendLine("Viewer version: " + viewerVersion);
        sb.AppendLine("System: " + system);
        sb.AppendLine("Page viewer (WebView2): " + webViewVersion);
        sb.AppendLine("Report file name: " + (string.IsNullOrWhiteSpace(reportPath) ? "(none open)" : Path.GetFileName(reportPath)));
        if (!string.IsNullOrWhiteSpace(stateWord)) sb.AppendLine("State: " + stateWord);
        if (problems.Count > 0)
        {
            sb.AppendLine("Problems shown:");
            foreach (var p in problems) sb.Append("- ").AppendLine(p.TrimStart('•', ' ').Trim());
        }
        sb.AppendLine();
        sb.Append("What I was trying to do: ");
        return sb.ToString();
    }
}

/// <summary>Undo and redo of changes to the report FILE (by an AI, an editor or this viewer), as whole versions of its text. The History panel still keeps every version on disk; this is the quick back-and-forward.
/// INVARIANT: holds text the viewer already read; a text this class asked to be written is recognised when it comes back, so undoing does not erase the redo.</summary>
public sealed class UndoRedoStack
{
    public const int MaxDepth = 30;

    private readonly List<string> _undo = [];
    private readonly List<string> _redo = [];
    private string? _current;
    private string? _pending;

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    /// <summary>The viewer read this text (a load, a save, a change by someone else). The first text only becomes the starting point.</summary>
    public void Seen(string text)
    {
        if (_current is null) { _current = text; return; }
        if (text == _current) return;
        if (_pending is not null && text == _pending) { _pending = null; _current = text; return; }   // our own undo or redo, coming back
        _undo.Add(_current);
        if (_undo.Count > MaxDepth) _undo.RemoveAt(0);
        _redo.Clear();
        _current = text;
    }

    /// <summary>The older text to write, or null when there is nothing to undo.</summary>
    public string? Undo()
    {
        if (_undo.Count == 0 || _current is null) return null;
        var back = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add(_current);
        _pending = back;
        return back;
    }

    /// <summary>The text that was undone, to write again, or null.</summary>
    public string? Redo()
    {
        if (_redo.Count == 0 || _current is null) return null;
        var forward = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add(_current);
        _pending = forward;
        return forward;
    }

    /// <summary>Another report was opened: the old file's versions are not this file's.</summary>
    public void Reset()
    {
        _undo.Clear();
        _redo.Clear();
        _current = null;
        _pending = null;
    }
}

/// <summary>One line in the Reports list.</summary>
public sealed record ReportEntry(string Name, string Path, string Kind);

/// <summary>The reports to offer in the side list: the other reports in the open file's folder, then the recent files, each once, never sources.json or a history file.
/// INVARIANT: reads only file names; never opens a report to list it.</summary>
public static class ReportList
{
    public static IReadOnlyList<ReportEntry> For(string? openPath, IEnumerable<string> recent, int maxSiblings = 30)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<ReportEntry>();
        if (openPath is not null) seen.Add(Path.GetFullPath(openPath));

        if (openPath is not null && Path.GetDirectoryName(Path.GetFullPath(openPath)) is { } folder && Directory.Exists(folder))
        {
            IEnumerable<string> siblings;
            try { siblings = Directory.GetFiles(folder, "*.json"); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { siblings = []; }
            foreach (var f in siblings.Where(IsReportName).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).Take(maxSiblings))
                if (seen.Add(Path.GetFullPath(f))) list.Add(new ReportEntry(Path.GetFileNameWithoutExtension(f), f, "In this folder"));
        }
        foreach (var r in recent)
        {
            if (!File.Exists(r) || !seen.Add(Path.GetFullPath(r))) continue;
            list.Add(new ReportEntry(Path.GetFileNameWithoutExtension(r), r, "Recent"));
        }
        return list;
    }

    private static bool IsReportName(string file) =>
        !Path.GetFileName(file).Equals("sources.json", StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(file).StartsWith('.');
}
