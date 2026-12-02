using Canvario.Viewer;

namespace Canvario.Tests;

/// <summary>The pure parts behind the toolbar work: the live check of unsaved text, the text copied for an AI, the shipped examples, and the auto-load setting.</summary>
public sealed class ToolbarFeatureTests : IDisposable
{
    private readonly List<string> _temp = [];

    public void Dispose()
    {
        foreach (var d in _temp) try { Directory.Delete(d, true); } catch { /* best effort */ }
    }

    private string NewDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "canvario-tb-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        _temp.Add(d);
        return d;
    }

    private const string Good = """{ "id": "r", "title": "T", "warehouseId": "sample-data", "table": "Opportunity", "blocks": [ { "id": "k", "type": "Kpi", "query": { "measure": "Amount" } } ] }""";

    [Fact]
    public async Task A_valid_recipe_looks_valid_without_any_data_or_file()
    {
        var r = await CodeCheck.RunAsync(Good);

        Assert.True(r.Ok);
        Assert.Equal("Looks valid.", r.Summary);
    }

    [Fact]
    public async Task Broken_JSON_names_the_line_and_column_people_count_from_one()
    {
        var r = await CodeCheck.RunAsync("{\n  \"id\": \"r\",\n  \"title\" \"T\"\n}");

        Assert.False(r.Ok);
        Assert.Equal(3, r.Line);
        Assert.Matches(@"Line 3, column \d+:", r.Problems[0]);
        Assert.DoesNotContain("LineNumber", r.Problems[0]);
    }

    [Fact]
    public async Task A_structure_problem_and_a_misspelled_field_are_told_apart()
    {
        var bad = await CodeCheck.RunAsync(Good.Replace("\"measure\": \"Amount\"", "\"measure\": \"\""));
        Assert.False(bad.Ok);
        Assert.StartsWith("Not valid yet:", bad.Summary);

        var typo = await CodeCheck.RunAsync(Good.Replace("\"title\"", "\"titel\""));
        Assert.True(typo.Ok);
        Assert.StartsWith("Valid, but not used", typo.Summary);
    }

    [Fact]
    public async Task Text_over_the_size_limit_is_refused_without_parsing_it()
    {
        var r = await CodeCheck.RunAsync(new string('x', (int)RecipeLoader.MaxFileBytes + 1));

        Assert.False(r.Ok);
        Assert.Contains("2 MB", r.Problems[0]);
    }

    [Fact]
    public void The_AI_instructions_are_inside_the_viewer_and_name_the_file_first()
    {
        var text = AiText.InstructionsFor(@"C:\reports\stage.json");

        Assert.StartsWith(@"Report file: C:\reports\stage.json", text);
        Assert.Contains("highlights", text);
        Assert.Contains("Selected part", text);
        Assert.DoesNotContain("canvasctl", text);   // a chat AI has no such tool; the instructions must not depend on it
    }

    [Fact]
    public void The_problems_for_an_AI_name_the_file_and_drop_the_bullet_marks()
    {
        var text = AiText.ErrorsFor(@"C:\r.json", ["• The recipe needs a \"blocks\" list.", "• 'k': Kpi leaf needs query.measure."]);

        Assert.Contains(@"Report file: C:\r.json", text);
        Assert.Contains("- The recipe needs a \"blocks\" list.", text);
        Assert.DoesNotContain("•", text);
    }

    [Fact]
    public void The_example_list_leaves_out_sources_json_and_the_copy_keeps_a_persons_edits()
    {
        var shipped = Path.Combine(AppContext.BaseDirectory, "examples");
        Assert.DoesNotContain(ExampleLibrary.List(shipped), f => f.EndsWith("sources.json", StringComparison.OrdinalIgnoreCase));
        Assert.True(ExampleLibrary.List(shipped).Count >= 17);

        var copy = NewDir();
        var one = ExampleLibrary.List(shipped)[0];
        var path = ExampleLibrary.EnsureCopy(shipped, copy, one);
        Assert.True(File.Exists(path));
        Assert.True(File.Exists(Path.Combine(copy, "sources.json")));
        Assert.True(Directory.Exists(Path.Combine(copy, "data")));

        File.WriteAllText(path, "MY EDIT");
        ExampleLibrary.EnsureCopy(shipped, copy, one);   // opening again must not overwrite what the person changed
        Assert.Equal("MY EDIT", File.ReadAllText(path));
    }

    [Fact]
    public void Auto_load_is_off_by_default_and_remembered_when_turned_on()
    {
        Assert.False(new ViewerSettings().AutoLoad);

        var file = Path.Combine(NewDir(), "settings.json");
        (new ViewerSettings() with { AutoLoad = true }).Save(file);
        Assert.True(ViewerSettings.Load(file).AutoLoad);
    }
}

public sealed class ChipTests
{
    [Fact]
    public void The_chip_says_one_true_thing_for_each_state_and_problems_win_over_a_waiting_version()
    {
        Assert.Equal("No report open", ChipState.For(false, false, 0, false).Text);
        Assert.Equal("Up to date", ChipState.For(true, false, 0, false).Text);
        Assert.Equal("New version waiting", ChipState.For(true, false, 0, true).Text);
        Assert.Equal("Problems (3)", ChipState.For(true, true, 3, true).Text);
        Assert.Equal(ChipKind.Problems, ChipState.For(true, true, 0, false).Kind);
        Assert.Equal("Problems (1)", ChipState.For(true, true, 0, false).Text);   // never "Problems (0)"
    }
}
