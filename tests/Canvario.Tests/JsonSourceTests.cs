using System.Text.Json;
using System.Text.Json.Serialization;
using Canvario.Sources.Csv;
using BPS.Canvario;

namespace Canvario.Tests;

/// <summary>A data folder may hold JSON files (an array of row objects) beside or instead of CSV files.</summary>
public sealed class JsonSourceTests : IDisposable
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
        Directory.CreateDirectory(Path.Combine(d, "s"));
        _temp.Add(d);
        return d;
    }

    [Fact]
    public void The_json_example_renders_with_real_numbers()
    {
        var recipe = JsonSerializer.Deserialize<CanvasRecipe>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "examples", "19-json-tickets.json")), Opts)!;
        Assert.Null(CanvasRecipeValidator.ValidateStructure(recipe.Blocks));
        using var conn = CsvSource.Open(Path.Combine(AppContext.BaseDirectory, "examples", "data"));
        var html = CanvasRecipeRenderer.RenderAsync(recipe, CsvSource.RunnerFor(conn)).GetAwaiter().GetResult();
        Assert.Contains("High", html);
        Assert.Contains("45", html); // 6.5+3+1.5+8+2.5+1+5.5+4+0.5+3.5+7+2 = 45
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_json_table_and_a_csv_table_can_sit_side_by_side()
    {
        var dir = Temp();
        File.WriteAllText(Path.Combine(dir, "s", "a.csv"), "x\n1\n2\n");
        File.WriteAllText(Path.Combine(dir, "s", "b.json"), """[{"x":10},{"x":20}]""");
        using var conn = CsvSource.Open(dir);
        var run = CsvSource.RunnerFor(conn);
        Assert.Equal("3", run("SELECT SUM([x]) AS Value FROM [s].[a];", default).Result[0]["Value"]);
        Assert.Equal("30", run("SELECT SUM([x]) AS Value FROM [s].[b];", default).Result[0]["Value"]);
    }

    [Fact]
    public void A_table_given_as_both_csv_and_json_is_refused()
    {
        var dir = Temp();
        File.WriteAllText(Path.Combine(dir, "s", "t.csv"), "x\n1\n");
        File.WriteAllText(Path.Combine(dir, "s", "t.json"), """[{"x":1}]""");
        var ex = Assert.Throws<InvalidOperationException>(() => CsvSource.Open(dir));
        Assert.Contains("both", ex.Message);
    }

    [Fact]
    public void A_json_file_that_is_not_an_array_of_rows_does_not_load()
    {
        var dir = Temp();
        File.WriteAllText(Path.Combine(dir, "s", "t.json"), """{"not":"an array"}""");
        Assert.ThrowsAny<Exception>(() => CsvSource.Open(dir));
    }

    [Fact]
    public void A_bad_json_file_name_is_refused()
    {
        var dir = Temp();
        File.WriteAllText(Path.Combine(dir, "s", "bad-name.json"), """[{"x":1}]""");
        Assert.Throws<InvalidOperationException>(() => CsvSource.Open(dir));
    }
}
