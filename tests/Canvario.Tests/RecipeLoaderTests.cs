using System.Text.Json;
using Canvario.Viewer;

namespace Canvario.Tests;

/// <summary>The viewer's loader on real files: a shipped gallery recipe beside a copy of the shipped sample CSVs, then broken in each way a person or an AI might break it.
/// Every failure must come back as a plain message, never a crash.</summary>
public sealed class RecipeLoaderTests : IDisposable
{
    private readonly List<string> _temp = [];

    public void Dispose()
    {
        foreach (var d in _temp) try { Directory.Delete(d, true); } catch { /* best effort */ }
    }

    private static string Gallery => Path.Combine(AppContext.BaseDirectory, "examples", "gallery", "pipeline-by-stage.json");
    private static string SampleData => Path.Combine(AppContext.BaseDirectory, "examples", "data");

    private static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
        foreach (var d in Directory.GetDirectories(from)) CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
    }

    /// <summary>A folder holding recipe.json (the gallery file), data\ (the sample CSVs) and sources.json mapping "sample-data" to data.</summary>
    private string Prepare(bool withMapping = true, bool withData = true)
    {
        var dir = Path.Combine(Path.GetTempPath(), "canvario-loader-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        _temp.Add(dir);
        File.Copy(Gallery, Path.Combine(dir, "recipe.json"));
        if (withData) CopyDir(SampleData, Path.Combine(dir, "data"));
        if (withMapping) File.WriteAllText(Path.Combine(dir, "sources.json"), """{"sources":{"sample-data":{"type":"csv","folder":"data"}}}""");
        return Path.Combine(dir, "recipe.json");
    }

    [Fact]
    public async Task A_gallery_file_loads_and_draws()
    {
        var r = await RecipeLoader.LoadAsync(Prepare());
        Assert.True(r.Ok, string.Join("; ", r.Problems));
        Assert.Equal("Pipeline by Stage", r.Title);
        Assert.Contains("Pipeline by Stage", r.Html);
        Assert.DoesNotContain("<script", r.Html!, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(r.Hash);
    }

    [Fact]
    public async Task A_bare_recipe_object_loads_too()
    {
        var path = Prepare();
        var inner = JsonDocument.Parse(File.ReadAllText(path)).RootElement.GetProperty("recipe").GetRawText();
        File.WriteAllText(path, inner);
        var r = await RecipeLoader.LoadAsync(path);
        Assert.True(r.Ok, string.Join("; ", r.Problems));
    }

    [Fact]
    public async Task Comments_and_trailing_commas_are_tolerated_as_the_spec_says()
    {
        var path = Prepare();
        File.WriteAllText(path, """
            {
              // a recipe written by hand
              "id": "r", "title": "T", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
              "blocks": [
                { "id": "k", "type": "Kpi", "query": { "measure": "Amount", }, },
              ],
            }
            """);
        var r = await RecipeLoader.LoadAsync(path);
        Assert.True(r.Ok, string.Join("; ", r.Problems));
    }

    [Fact]
    public async Task The_same_content_gives_the_same_hash_and_a_change_gives_another()
    {
        var path = Prepare();
        var a = await RecipeLoader.LoadAsync(path);
        var b = await RecipeLoader.LoadAsync(path);
        Assert.Equal(a.Hash, b.Hash);
        File.WriteAllText(path, File.ReadAllText(path).Replace("Pipeline by Stage", "Pipeline by Stage v2"));
        var c = await RecipeLoader.LoadAsync(path);
        Assert.NotEqual(a.Hash, c.Hash);
    }

    [Fact]
    public async Task Broken_json_says_so_in_plain_words()
    {
        var path = Prepare();
        File.WriteAllText(path, "{ not json");
        var r = await RecipeLoader.LoadAsync(path);
        Assert.False(r.Ok);
        Assert.StartsWith("The file is not valid JSON", r.Problems[0]);
    }

    [Fact]
    public async Task A_json_array_is_refused()
    {
        var path = Prepare();
        File.WriteAllText(path, "[1,2]");
        var r = await RecipeLoader.LoadAsync(path);
        Assert.False(r.Ok);
        Assert.Contains("one JSON object", r.Problems[0]);
    }

    [Fact]
    public async Task A_structural_problem_names_the_block()
    {
        var path = Prepare();
        File.WriteAllText(path, """{"id":"r","title":"T","warehouseId":"sample-data","table":"Opportunity","blocks":[{"id":"k","type":"Kpi"}]}""");
        var r = await RecipeLoader.LoadAsync(path);
        Assert.False(r.Ok);
        Assert.Equal("Kpi leaf 'k' needs a Query.", r.Problems[0]);
    }

    [Fact]
    public async Task A_recipe_with_no_blocks_is_refused()
    {
        var path = Prepare();
        File.WriteAllText(path, """{"id":"r","title":"T","warehouseId":"sample-data","table":"t","blocks":[]}""");
        var r = await RecipeLoader.LoadAsync(path);
        Assert.False(r.Ok);
        Assert.Contains("blocks", r.Problems[0]);
    }

    [Fact]
    public async Task A_misspelled_field_is_a_warning_not_an_error()
    {
        var path = Prepare();
        var text = File.ReadAllText(path).Replace("\"blocks\"", "\"colour\": \"blue\", \"blocks\"");
        File.WriteAllText(path, text);
        var r = await RecipeLoader.LoadAsync(path);
        Assert.True(r.Ok, string.Join("; ", r.Problems));
        Assert.NotEmpty(r.Warnings);
    }

    [Fact]
    public async Task No_data_for_the_source_gives_a_plain_message()
    {
        var r = await RecipeLoader.LoadAsync(Prepare(withMapping: false, withData: false));
        Assert.False(r.Ok);
        Assert.Contains("No data found", r.Problems[0]);
    }

    [Fact]
    public async Task A_data_folder_beside_the_recipe_works_without_a_mapping_file()
    {
        var r = await RecipeLoader.LoadAsync(Prepare(withMapping: false));
        Assert.True(r.Ok, string.Join("; ", r.Problems));
    }

    [Fact]
    public async Task A_mapping_that_points_outside_its_folder_is_refused()
    {
        var path = Prepare();
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(path)!, "sources.json"),
            """{"sources":{"sample-data":{"type":"csv","folder":"..\\.."}}}""");
        var r = await RecipeLoader.LoadAsync(path);
        Assert.False(r.Ok);
        Assert.Contains("outside", r.Problems[0]);
    }

    [Fact]
    public async Task A_missing_table_in_the_data_is_reported_not_thrown()
    {
        var path = Prepare();
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"Opportunity\"", "\"NoSuchTable\""));
        var r = await RecipeLoader.LoadAsync(path);
        Assert.False(r.Ok);
        Assert.StartsWith("The report could not be drawn", r.Problems[0]);
    }

    [Fact]
    public async Task A_file_over_the_size_cap_is_refused_before_reading_it_into_memory()
    {
        var path = Prepare();
        using (var fs = File.Create(path)) fs.SetLength(RecipeLoader.MaxFileBytes + 1);
        var r = await RecipeLoader.LoadAsync(path);
        Assert.False(r.Ok);
        Assert.Contains("too big", r.Problems[0]);
    }

    [Fact]
    public async Task A_missing_file_is_a_problem_not_a_crash()
    {
        var r = await RecipeLoader.LoadAsync(Path.Combine(Path.GetTempPath(), "canvario-none-" + Guid.NewGuid().ToString("N") + ".json"));
        Assert.False(r.Ok);
        Assert.StartsWith("The file cannot be read", r.Problems[0]);
    }
}
