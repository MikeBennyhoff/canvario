using System.Text.Json;
using Canvario.Cli;
using Canvario.Viewer;

namespace Canvario.Tests;

/// <summary>canvasctl through its own entry point (no process), and the schema against the committed spec file.
/// To refresh the committed schema after an intended change to the recipe types: set CANVARIO_UPDATE_GOLDEN=1, run once, review the diff.</summary>
public sealed class CliAndSchemaTests : IDisposable
{
    private readonly List<string> _temp = [];

    public void Dispose()
    {
        foreach (var d in _temp) try { Directory.Delete(d, true); } catch { /* best effort */ }
    }

    private string Temp()
    {
        var d = Path.Combine(Path.GetTempPath(), "canvario-cli-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        _temp.Add(d);
        return d;
    }

    private static string Examples => Path.Combine(AppContext.BaseDirectory, "examples");

    private static async Task<(int Code, string Out, string Err)> Run(params string[] args)
    {
        var o = new StringWriter();
        var e = new StringWriter();
        var code = await Cli.Cli.Run(args, o, e);
        return (code, o.ToString(), e.ToString());
    }

    private string RecipeFile(string json)
    {
        var path = Path.Combine(Temp(), "r.json");
        File.WriteAllText(path, json);
        return path;
    }

    private string GalleryWithData()
    {
        var dir = Temp();
        File.Copy(Path.Combine(Examples, "gallery", "pipeline-by-stage.json"), Path.Combine(dir, "r.json"));
        File.Copy(Path.Combine(Examples, "sources.json"), Path.Combine(dir, "sources.json"));
        var data = Path.Combine(dir, "data", "salesforce");
        Directory.CreateDirectory(data);
        foreach (var f in Directory.GetFiles(Path.Combine(Examples, "data", "salesforce"))) File.Copy(f, Path.Combine(data, Path.GetFileName(f)));
        return Path.Combine(dir, "r.json");
    }

    [Fact]
    public void The_generated_schema_matches_the_committed_spec_file()
    {
        var generated = RecipeSchema.Generate();
        var committed = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "spec", "canvario-recipe.schema.json"));
        if (Environment.GetEnvironmentVariable("CANVARIO_UPDATE_GOLDEN") == "1")
        {
            File.WriteAllText(committed, generated);
            return;
        }
        var copy = Path.Combine(AppContext.BaseDirectory, "spec", "canvario-recipe.schema.json");
        Assert.True(File.Exists(copy), "The committed schema is missing; run once with CANVARIO_UPDATE_GOLDEN=1.");
        Assert.Equal(File.ReadAllText(copy).Replace("\r\n", "\n"), generated.Replace("\r\n", "\n"));
    }

    [Fact]
    public void The_schema_is_valid_json_and_names_every_block_type()
    {
        using var doc = JsonDocument.Parse(RecipeSchema.Generate());
        var text = doc.RootElement.GetRawText();
        foreach (var t in new[] { "Row", "Grid", "Section", "Kpi", "Line", "Bar", "Table", "Matrix", "Text" })
            Assert.Contains($"\"{t}\"", text);
        Assert.Contains("warehouseId", text);
    }

    [Fact]
    public async Task Validate_says_ok_for_a_sound_recipe_without_needing_data()
    {
        var r = await Run("validate", GalleryWithData());
        Assert.Equal(0, r.Code);
        Assert.StartsWith("OK:", r.Out);
    }

    [Fact]
    public async Task Validate_names_the_block_and_exits_1_for_a_problem()
    {
        var r = await Run("validate", RecipeFile("""{"id":"r","title":"T","warehouseId":"x","table":"t","blocks":[{"id":"k","type":"Kpi"}]}"""));
        Assert.Equal(1, r.Code);
        Assert.Contains("PROBLEM: Kpi leaf 'k' needs a Query.", r.Out);
    }

    [Fact]
    public async Task Validate_reports_a_misspelled_field_as_a_warning_and_still_exits_0()
    {
        var path = GalleryWithData();
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"blocks\"", "\"colour\":\"red\",\"blocks\""));
        var r = await Run("validate", path);
        Assert.Equal(0, r.Code);
        Assert.Contains("WARNING", r.Out);
    }

    [Fact]
    public async Task Validate_json_gives_a_machine_readable_answer()
    {
        var r = await Run("validate", "--json", RecipeFile("{ bad"));
        Assert.Equal(1, r.Code);
        using var doc = JsonDocument.Parse(r.Out);
        Assert.False(doc.RootElement.GetProperty("ok").GetBoolean());
        Assert.StartsWith("The file is not valid JSON", doc.RootElement.GetProperty("problems")[0].GetString());
    }

    [Fact]
    public async Task Validate_with_render_also_needs_and_uses_the_data()
    {
        var ok = await Run("validate", "--render", GalleryWithData());
        Assert.Equal(0, ok.Code);
        Assert.Contains("draws", ok.Out);

        var noData = Path.Combine(Temp(), "r.json");
        File.Copy(Path.Combine(Examples, "gallery", "pipeline-by-stage.json"), noData);
        var bad = await Run("validate", "--render", noData);
        Assert.Equal(1, bad.Code);
        Assert.Contains("No data found", bad.Out);
    }

    [Fact]
    public async Task A_presentation_that_falls_back_is_reported_as_a_note_and_still_exits_0()
    {
        var path = GalleryWithData();
        File.WriteAllText(path, """{"id":"r","title":"T","warehouseId":"sample-data","schema":"salesforce","table":"Opportunity","blocks":[{"id":"b","type":"Bar","query":{"measure":"Amount","dimension":"AccountId","renderAs":"treemap"}}]}""");
        var r = await Run("validate", "--render", path);
        Assert.Equal(0, r.Code);
        Assert.Contains("NOTE (drawn plainer than asked): block 'b': asked for treemap", r.Out);
    }

    [Fact]
    public async Task Render_writes_the_page_and_exits_0()
    {
        var path = GalleryWithData();
        var page = Path.Combine(Path.GetDirectoryName(path)!, "out.html");
        var r = await Run("render", path, "--out", page);
        Assert.Equal(0, r.Code);
        Assert.Contains("Pipeline by Stage", File.ReadAllText(page));
    }

    [Fact]
    public async Task Usage_mistakes_exit_2_with_the_usage_text()
    {
        Assert.Equal(2, (await Run()).Code);
        Assert.Equal(2, (await Run("nonsense")).Code);
        Assert.Equal(2, (await Run("validate")).Code);
        var r = await Run("render", "x.json");
        Assert.Equal(2, r.Code);
        Assert.Contains("--out", r.Err);
        Assert.Equal(0, (await Run("--help")).Code);
    }

    [Fact]
    public async Task Schema_command_prints_the_same_schema()
    {
        var r = await Run("schema");
        Assert.Equal(0, r.Code);
        Assert.Equal(RecipeSchema.Generate().Replace("\r\n", "\n"), r.Out.Replace("\r\n", "\n"));
    }
}
