using System.Text.Json;
using System.Text.Json.Serialization;
using Canvario.Sources.Csv;
using BPS.Canvario;

namespace Canvario.Tests;

/// <summary>The CSV runner and the source-mapping file. The golden test renders a shipped gallery recipe from the shipped sample CSVs and compares the HTML to a saved copy.
/// To refresh the saved copy after an intended change: set CANVARIO_UPDATE_GOLDEN=1 and run once, then review the diff.</summary>
public sealed class CsvSourceTests : IDisposable
{
    private static readonly JsonSerializerOptions Opts = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly List<string> _temp = [];

    public void Dispose()
    {
        foreach (var d in _temp) try { Directory.Delete(d, true); } catch { /* best effort */ }
    }

    private string Temp()
    {
        var d = Path.Combine(Path.GetTempPath(), "canvario-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        _temp.Add(d);
        return d;
    }

    private static string SampleFolder => Path.Combine(AppContext.BaseDirectory, "examples", "data");

    [Fact]
    public void Brackets_become_quotes_and_top_becomes_limit()
    {
        Assert.Equal("SELECT \"A\" FROM \"s\".\"t\"", CsvSource.Translate("SELECT [A] FROM [s].[t];"));
        Assert.Equal("SELECT \"A\" FROM \"s\".\"t\" LIMIT 5", CsvSource.Translate("SELECT TOP 5 [A] FROM [s].[t]"));
    }

    [Fact]
    public void Sum_over_a_csv_comes_back_as_a_display_string_not_zero()
    {
        using var conn = CsvSource.Open(SampleFolder);
        var rows = CsvSource.RunnerFor(conn)("SELECT SUM([Amount]) AS Value FROM [salesforce].[Opportunity];", default).Result;
        Assert.NotEqual("0", rows[0]["Value"]);
        Assert.IsType<string>(rows[0]["Value"]);
    }

    [Fact]
    public void A_bad_folder_or_file_name_is_refused()
    {
        var dir = Temp();
        Directory.CreateDirectory(Path.Combine(dir, "bad-schema"));
        File.WriteAllText(Path.Combine(dir, "bad-schema", "t.csv"), "a\n1\n");
        Assert.Throws<InvalidOperationException>(() => CsvSource.Open(dir));
    }

    [Fact]
    public void Golden_pipeline_by_stage_renders_the_same_html()
    {
        var recipeJson = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "examples", "gallery", "pipeline-by-stage.json")))
            .RootElement.GetProperty("recipe").GetRawText();
        var recipe = JsonSerializer.Deserialize<CanvasRecipe>(recipeJson, Opts)!;
        Assert.Null(CanvasRecipeValidator.ValidateStructure(recipe.Blocks));

        using var conn = CsvSource.Open(SampleFolder);
        var html = CanvasRecipeRenderer.RenderAsync(recipe, CsvSource.RunnerFor(conn)).GetAwaiter().GetResult();

        var golden = Path.Combine(AppContext.BaseDirectory, "Golden", "pipeline-by-stage.html");
        if (Environment.GetEnvironmentVariable("CANVARIO_UPDATE_GOLDEN") == "1")
        {
            var source = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Golden", "pipeline-by-stage.html"));
            Directory.CreateDirectory(Path.GetDirectoryName(source)!);
            File.WriteAllText(source, html);
            return;
        }
        Assert.True(File.Exists(golden), "Golden file missing; run once with CANVARIO_UPDATE_GOLDEN=1.");
        Assert.Equal(File.ReadAllText(golden), html);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Mapping_resolves_a_folder_inside_its_own_folder()
    {
        var dir = Temp();
        Directory.CreateDirectory(Path.Combine(dir, "data"));
        File.WriteAllText(Path.Combine(dir, "sources.json"), """{"sources":{"sample-data":{"type":"csv","folder":"data"}}}""");
        File.WriteAllText(Path.Combine(dir, "r.json"), "{}");
        var (folder, problem) = SourceMapping.Resolve(Path.Combine(dir, "r.json"), "sample-data");
        Assert.Null(problem);
        Assert.Equal(Path.Combine(dir, "data"), folder);
    }

    [Fact]
    public void Mapping_refuses_a_folder_outside_its_own_folder()
    {
        var dir = Temp();
        File.WriteAllText(Path.Combine(dir, "sources.json"), """{"sources":{"x":{"type":"csv","folder":"..\\..\\Windows"}}}""");
        File.WriteAllText(Path.Combine(dir, "r.json"), "{}");
        var (folder, problem) = SourceMapping.Resolve(Path.Combine(dir, "r.json"), "x");
        Assert.Null(folder);
        Assert.Contains("outside", problem);
    }

    [Fact]
    public void Mapping_that_does_not_name_the_source_says_so()
    {
        var dir = Temp();
        File.WriteAllText(Path.Combine(dir, "sources.json"), """{"sources":{"a":{"type":"csv","folder":"data"}}}""");
        File.WriteAllText(Path.Combine(dir, "r.json"), "{}");
        var (folder, problem) = SourceMapping.Resolve(Path.Combine(dir, "r.json"), "b");
        Assert.Null(folder);
        Assert.Contains("does not name the source 'b'", problem);
    }

    [Fact]
    public void With_no_mapping_a_data_folder_beside_the_recipe_is_used_else_a_plain_message()
    {
        var dir = Temp();
        File.WriteAllText(Path.Combine(dir, "r.json"), "{}");
        var (none, problem) = SourceMapping.Resolve(Path.Combine(dir, "r.json"), "x");
        Assert.Null(none);
        Assert.Contains("No data found", problem);

        Directory.CreateDirectory(Path.Combine(dir, "data"));
        var (folder, p2) = SourceMapping.Resolve(Path.Combine(dir, "r.json"), "x");
        Assert.Null(p2);
        Assert.Equal(Path.Combine(dir, "data"), folder);
    }

    [Fact]
    public void An_unsupported_source_type_is_refused_in_plain_words()
    {
        var dir = Temp();
        File.WriteAllText(Path.Combine(dir, "sources.json"), """{"sources":{"x":{"type":"sql","folder":"data"}}}""");
        File.WriteAllText(Path.Combine(dir, "r.json"), "{}");
        var (folder, problem) = SourceMapping.Resolve(Path.Combine(dir, "r.json"), "x");
        Assert.Null(folder);
        Assert.Contains("only type \"csv\"", problem);
    }
}
