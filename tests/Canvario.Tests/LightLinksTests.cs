using System.Text.Json;
using Canvario.Viewer;

namespace Canvario.Tests;

/// <summary>Go K: the selection file an AI can read, the publish line, and the proof that the viewer's live check gives the same verdict as the saved-file check on every portable case.</summary>
public sealed class LightLinksTests : IDisposable
{
    private readonly List<string> _temp = [];

    public void Dispose()
    {
        foreach (var d in _temp) try { Directory.Delete(d, true); } catch { /* best effort */ }
    }

    private string NewDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "canvario-k-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        _temp.Add(d);
        return d;
    }

    [Fact]
    public void The_selection_file_sits_in_the_canvario_folder_beside_the_report_and_names_only_what_the_bar_shows()
    {
        var dir = NewDir();
        var report = Path.Combine(dir, "stage.json");
        var picks = new[] { new Selection("by-stage", "Bar", "bar", "Closed Won: 1.2M", 12), new Selection("top-ten", "Table", null, null, 20) };

        Assert.True(SelectionFile.Write(report, picks, "  too small  "));

        var file = Path.Combine(dir, ".canvario", "stage.json.selection.json");
        Assert.Equal(file, SelectionFile.PathFor(report));
        using var doc = JsonDocument.Parse(File.ReadAllText(file));
        var root = doc.RootElement;
        Assert.Equal(Path.GetFullPath(report), root.GetProperty("reportFile").GetString());
        Assert.Equal("too small", root.GetProperty("note").GetString());
        var first = root.GetProperty("selected")[0];
        Assert.Equal("by-stage", first.GetProperty("blockId").GetString());
        Assert.Equal("Closed Won: 1.2M", first.GetProperty("partLabel").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("selected")[1].GetProperty("partLabel").ValueKind);
        Assert.DoesNotContain("12", string.Join(",", root.GetProperty("selected").EnumerateArray().Select(e => string.Join(",", e.EnumerateObject().Select(p => p.Name)))));   // no node ids leave the viewer
    }

    [Fact]
    public void An_empty_selection_deletes_the_file_and_a_second_write_replaces_the_first()
    {
        var dir = NewDir();
        var report = Path.Combine(dir, "r.json");
        SelectionFile.Write(report, [new Selection("a", "Kpi", null, null, 1)], null);
        SelectionFile.Write(report, [new Selection("b", "Kpi", null, null, 2)], null);
        Assert.Contains("\"b\"", File.ReadAllText(SelectionFile.PathFor(report)));
        Assert.DoesNotContain("\"a\"", File.ReadAllText(SelectionFile.PathFor(report)));

        Assert.True(SelectionFile.Write(report, [], null));
        Assert.False(File.Exists(SelectionFile.PathFor(report)));
        Assert.True(SelectionFile.Write(report, [], null));   // deleting what is not there is fine
    }

    [Fact]
    public void The_publish_line_names_the_file_asks_for_a_preview_and_waits_for_a_yes()
    {
        var line = AiText.PublishLine(@"C:\r\stage.json");

        Assert.StartsWith(@"Report file: C:\r\stage.json", line);
        Assert.Contains("import_canvas_recipe", line);
        Assert.Contains("only after I say yes", line);
        Assert.Contains("Do not change the report file", line);
    }

    [Fact]
    public void The_schedule_line_names_the_file_the_cadence_and_waits_for_a_yes()
    {
        var weekly = AiText.ScheduleLine(@"C:\stage.json", "Weekly");

        Assert.StartsWith(@"Report file: C:\stage.json", weekly);
        Assert.Contains("run weekly with create_canvas_schedule", weekly);
        Assert.Contains("only after I say yes", weekly);
        Assert.Contains("run daily", AiText.ScheduleLine(@"C:.json", "nonsense"));   // an unknown word falls back to daily
    }

    [Fact]
    public void The_shipped_AI_rules_tell_an_AI_to_read_the_selection_file_and_keep_publishing_out_of_the_report()
    {
        var rules = AiText.Instructions();

        Assert.Contains(".canvario/<report file name>.selection.json", rules);
        Assert.Contains("Never add fields for them", rules);
    }

    [Fact]
    public async Task The_live_check_and_the_saved_file_check_agree_on_every_portable_case_that_needs_no_data()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "conformance", "cases.json")));
        var checkedCases = 0;
        foreach (var c in doc.RootElement.GetProperty("cases").EnumerateArray())
        {
            if (c.TryGetProperty("render", out var r) && r.GetBoolean()) continue;
            var text = c.GetProperty("recipe").GetRawText();
            var live = await CodeCheck.RunAsync(text);
            var wantOk = c.GetProperty("expect").GetString() == "ok";
            Assert.True(live.Ok == wantOk, $"{c.GetProperty("id").GetString()}: live check said {(live.Ok ? "ok" : "problem")} but the case expects {(wantOk ? "ok" : "problem")}");
            if (!wantOk) Assert.Contains(live.Problems, p => p.Contains(c.GetProperty("contains").GetString()!, StringComparison.Ordinal));
            checkedCases++;
        }
        Assert.True(checkedCases >= 10, $"only {checkedCases} cases were compared");
    }
}
