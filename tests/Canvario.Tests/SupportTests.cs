using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Canvario.Viewer;

namespace Canvario.Tests;

/// <summary>Go J: undo and redo of the file, the Reports list, the problem report, and a guard that every control in the window has a name a screen reader can say.</summary>
public sealed class SupportTests : IDisposable
{
    private readonly List<string> _temp = [];

    public void Dispose()
    {
        foreach (var d in _temp) try { Directory.Delete(d, true); } catch { /* best effort */ }
    }

    private string NewDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "canvario-support-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        _temp.Add(d);
        return d;
    }

    [Fact]
    public void Undo_goes_back_one_version_at_a_time_and_redo_forward_and_our_own_write_does_not_erase_the_redo()
    {
        var u = new UndoRedoStack();
        u.Seen("v1");
        Assert.False(u.CanUndo);
        u.Seen("v2");
        u.Seen("v3");
        u.Seen("v3");                          // the same text again changes nothing
        Assert.True(u.CanUndo);

        Assert.Equal("v2", u.Undo());
        u.Seen("v2");                          // the file we wrote comes back through the watcher
        Assert.True(u.CanRedo);
        Assert.Equal("v1", u.Undo());
        u.Seen("v1");
        Assert.False(u.CanUndo);
        Assert.Null(u.Undo());

        Assert.Equal("v2", u.Redo());
        u.Seen("v2");
        Assert.Equal("v3", u.Redo());
        u.Seen("v3");
        Assert.False(u.CanRedo);
        Assert.Null(u.Redo());
    }

    [Fact]
    public void A_new_change_by_someone_else_clears_the_redo_and_a_reset_forgets_everything()
    {
        var u = new UndoRedoStack();
        u.Seen("a");
        u.Seen("b");
        u.Undo();
        u.Seen("a");
        Assert.True(u.CanRedo);

        u.Seen("c");                           // an AI saved something new: the undone version is no longer ahead of us
        Assert.False(u.CanRedo);
        Assert.Equal("a", u.Undo());

        u.Reset();
        Assert.False(u.CanUndo);
        Assert.False(u.CanRedo);
    }

    [Fact]
    public void Undo_keeps_at_most_thirty_versions()
    {
        var u = new UndoRedoStack();
        for (var i = 0; i < 100; i++) u.Seen("v" + i);
        var steps = 0;
        while (u.Undo() is { } t) { u.Seen(t); steps++; }
        Assert.Equal(UndoRedoStack.MaxDepth, steps);
    }

    [Fact]
    public void The_reports_list_shows_the_other_reports_in_the_folder_then_recent_ones_once_each_and_never_sources_json()
    {
        var a = NewDir();
        var b = NewDir();
        foreach (var f in new[] { "open.json", "other.json", "zeta.json", "sources.json" }) File.WriteAllText(Path.Combine(a, f), "{}");
        File.WriteAllText(Path.Combine(b, "elsewhere.json"), "{}");
        var open = Path.Combine(a, "open.json");

        var list = ReportList.For(open, [Path.Combine(a, "other.json"), Path.Combine(b, "elsewhere.json"), Path.Combine(b, "gone.json"), open]);

        Assert.Equal(["other", "zeta", "elsewhere"], list.Select(e => e.Name).ToArray());
        Assert.Equal("In this folder", list[0].Kind);
        Assert.Equal("Recent", list[2].Kind);
        Assert.DoesNotContain(list, e => e.Name is "sources" or "open");
        Assert.Empty(ReportList.For(null, []));
    }

    [Fact]
    public void The_problem_report_names_the_file_but_never_its_folder_contents_or_data()
    {
        var text = ProblemReport.Build("0.1.0", "Windows 11, X64", "130.0", @"C:\work\private-folder\stage.json", "Problems (2)", ["• 'k': Kpi leaf needs query.measure.", "• Line 3: bad."]);

        Assert.Contains("Viewer version: 0.1.0", text);
        Assert.Contains("Report file name: stage.json", text);
        Assert.DoesNotContain("private-folder", text);
        Assert.DoesNotContain(@"C:\", text);
        Assert.Contains("- 'k': Kpi leaf needs query.measure.", text);
        Assert.DoesNotContain("•", text);
        Assert.EndsWith("What I was trying to do: ", text);
        Assert.Contains("(none open)", ProblemReport.Build("1", "s", "w", null, null, []));
    }

    /// <summary>The window's own XAML, found from this file's place in the source tree.</summary>
    private static string WindowXaml([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "src", "Canvario.Viewer", "MainWindow.xaml"));

    [Fact]
    public void Every_button_text_box_and_list_in_the_window_has_a_name_a_screen_reader_can_say()
    {
        XNamespace p = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var doc = XDocument.Load(WindowXaml());
        string[] kinds = ["Button", "ToggleButton", "TextBox", "ListBox", "CheckBox"];
        var missing = new List<string>();
        foreach (var e in doc.Descendants().Where(e => e.Name.Namespace == p && kinds.Contains(e.Name.LocalName)))
        {
            var named = e.Attributes().Any(a => a.Name.LocalName is "AutomationProperties.Name" && a.Value.Length > 0)
                || (e.Attribute("Content")?.Value.Length > 0)
                || e.Descendants().Any(d => d.Name.LocalName == "TextBlock" && d.Attribute("Text")?.Value.Length > 0);
            if (!named) missing.Add($"{e.Name.LocalName} {e.Attribute(XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Name")?.Value ?? "(no name)"}");
        }
        Assert.True(missing.Count == 0, "no accessible name on: " + string.Join(", ", missing));
    }

    [Fact]
    public void Keyboard_focus_is_visible_on_every_toolbar_button_style()
    {
        var xaml = File.ReadAllText(WindowXaml());
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(xaml, "Property=\"IsKeyboardFocused\"").Count);   // the plain and the accent template
    }
}
