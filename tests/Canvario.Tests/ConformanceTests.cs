using System.Text.Json;
using System.Text.Json.Serialization;
using Canvario.Sources.Csv;
using Canvario.Viewer;
using BPS.Canvario;

namespace Canvario.Tests;

/// <summary>Runs the portable cases in conformance\cases.json and every example recipe through the reference implementation.
/// WHY: the cases are what another implementation is checked against; this proves the reference passes its own spec.</summary>
public sealed class ConformanceTests : IDisposable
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

    private static string Examples => Path.Combine(AppContext.BaseDirectory, "examples");

    private static IEnumerable<string> ExampleFiles() =>
        Directory.GetFiles(Examples, "*.json").Where(f => !Path.GetFileName(f).Equals("sources.json", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f);

    /// <summary>A folder with the examples' sources.json and data beside a recipe file written from JSON text.</summary>
    private string Place(string recipeJson)
    {
        var dir = Path.Combine(Path.GetTempPath(), "canvario-conf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        _temp.Add(dir);
        File.Copy(Path.Combine(Examples, "sources.json"), Path.Combine(dir, "sources.json"));
        foreach (var src in Directory.GetFiles(Path.Combine(Examples, "data"), "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(Path.Combine(Examples, "data"), src);
            var to = Path.Combine(dir, "data", rel);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(src, to);
        }
        var path = Path.Combine(dir, "recipe.json");
        File.WriteAllText(path, recipeJson);
        return path;
    }

    [Fact]
    public void There_is_one_example_per_idea_and_they_are_all_present()
    {
        var names = ExampleFiles().Select(Path.GetFileName).ToList();
        Assert.True(names.Count >= 16, $"expected at least 16 examples, found {names.Count}");
    }

    [Fact]
    public async Task Every_example_is_valid_draws_and_does_not_fall_back_to_a_plainer_view()
    {
        foreach (var file in ExampleFiles())
        {
            var path = Place(File.ReadAllText(file));
            var r = await RecipeLoader.LoadAsync(path);
            Assert.True(r.Ok, $"{Path.GetFileName(file)}: {string.Join("; ", r.Problems)}");
            Assert.Empty(r.Warnings);

            // Spec section 10: a page is self-contained: no script, and nothing fetched when it opens (the only web address is the SVG namespace name).
            var html = r.Html!;
            foreach (var forbidden in new[] { "<script", "<link", "<iframe", "@import", "url(", " src=" })
                Assert.False(html.Contains(forbidden, StringComparison.OrdinalIgnoreCase), $"{Path.GetFileName(file)} contains {forbidden}");
            var addresses = System.Text.RegularExpressions.Regex.Matches(html, @"https?://[^""'\s<)]+").Select(m => m.Value).Where(a => a != "http://www.w3.org/2000/svg").ToList();
            Assert.True(addresses.Count == 0, $"{Path.GetFileName(file)} refers to: {string.Join(", ", addresses)}");

            // A requested presentation that cannot be drawn honestly silently becomes the plain one; an example must show the real thing.
            Assert.True((r.Notes ?? []).Count == 0, $"{Path.GetFileName(file)} fell back: {string.Join("; ", r.Notes ?? [])}");
        }
    }

    [Fact]
    public async Task The_fallback_check_can_fail_a_treemap_over_eight_categories_falls_back_and_says_so()
    {
        // Control for the test above: 12 accounts is too many for a treemap, so the draw must report a fallback.
        var json = """{"id":"r","title":"T","warehouseId":"sample-data","schema":"salesforce","table":"Opportunity","blocks":[{"id":"b","type":"Bar","query":{"measure":"Amount","dimension":"AccountId","renderAs":"treemap"}}]}""";
        var path = Place(json);
        var recipe = JsonSerializer.Deserialize<CanvasRecipe>(json, Opts)!;
        using var conn = CsvSource.Open(Path.Combine(Path.GetDirectoryName(path)!, "data"));
        var (_, notes) = await CanvasRecipeRenderer.RenderWithNotesAsync(recipe, CsvSource.RunnerFor(conn));
        Assert.NotEmpty(notes);
    }

    [Fact]
    public async Task Every_conformance_case_gets_the_verdict_the_file_says()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "conformance", "cases.json")));
        var cases = doc.RootElement.GetProperty("cases").EnumerateArray().ToList();
        Assert.True(cases.Count >= 18, $"only {cases.Count} cases");

        foreach (var c in cases)
        {
            var id = c.GetProperty("id").GetString()!;
            var render = c.TryGetProperty("render", out var rp) && rp.GetBoolean();
            var path = Place(c.GetProperty("recipe").GetRawText());
            var r = await RecipeLoader.CheckAsync(path, render);

            if (c.GetProperty("expect").GetString() == "ok")
            {
                Assert.True(r.Ok, $"{id}: expected ok but got: {string.Join("; ", r.Problems)}");
                if (c.TryGetProperty("expectWarning", out var w))
                    Assert.True(r.Warnings.Any(x => x.Contains(w.GetString()!, StringComparison.OrdinalIgnoreCase)), $"{id}: expected a warning mentioning '{w.GetString()}', got: {string.Join("; ", r.Warnings)}");
            }
            else
            {
                Assert.False(r.Ok, $"{id}: expected a problem but the recipe was accepted");
                var want = c.GetProperty("contains").GetString()!;
                Assert.True(r.Problems.Any(p => p.Contains(want, StringComparison.Ordinal)), $"{id}: expected a problem containing '{want}', got: {string.Join("; ", r.Problems)}");
            }
        }
    }

    [Fact]
    public void The_example_data_is_the_same_as_the_sample_data_shipped_with_the_product_when_that_is_present()
    {
        // In the private repository the product's own SampleData sits beside this folder; the public export does not have it, so this only checks where both exist.
        var product = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", "src", "DataBridge.Mcp", "SampleData", "salesforce"));
        if (!Directory.Exists(product)) return;
        foreach (var f in Directory.GetFiles(Path.Combine(Examples, "data", "salesforce")))
            Assert.Equal(File.ReadAllText(Path.Combine(product, Path.GetFileName(f))), File.ReadAllText(f));
    }
}
