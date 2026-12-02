using System.Text.Json;
using System.Text.Json.Serialization;
using BPS.Canvario;

namespace Canvario.Tests;

/// <summary>Pure tests of the structural check that moved into the Canvas library.
/// Same messages the Mcp tests pin; this proves the library gives the verdict on its own.</summary>
public sealed class CanvasRecipeValidatorTests
{
    private static readonly JsonSerializerOptions Opts = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private static string? Check(string blocksJson)
    {
        var recipe = JsonSerializer.Deserialize<CanvasRecipe>(
            $$"""{"id":"r","title":"T","warehouseId":"x","table":"t","blocks":{{blocksJson}}}""", Opts)!;
        return CanvasRecipeValidator.ValidateStructure(recipe.Blocks);
    }

    [Fact]
    public void A_sound_kpi_passes() =>
        Assert.Null(Check("""[{"id":"k","type":"Kpi","query":{"measure":"Amount","aggregate":"sum"}}]"""));

    [Fact]
    public void A_text_block_needs_no_query() =>
        Assert.Null(Check("""[{"id":"t","type":"Text","text":"Hello"}]"""));

    [Fact]
    public void A_leaf_without_a_query_names_the_block() =>
        Assert.Equal("Kpi leaf 'k' needs a Query.", Check("""[{"id":"k","type":"Kpi"}]"""));

    [Fact]
    public void A_line_without_a_dimension_is_refused() =>
        Assert.Equal("'l': Line leaf needs a Dimension.", Check("""[{"id":"l","type":"Line","query":{"measure":"Amount"}}]"""));

    [Fact]
    public void A_bar_without_a_measure_is_refused()
    {
        var error = Check("""[{"id":"b","type":"Bar","query":{"dimension":"Stage"}}]""");
        Assert.StartsWith("'b': Bar leaf needs query.measure", error);
    }

    [Fact]
    public void A_kpi_strip_or_breakdown_needs_no_single_measure()
    {
        Assert.Null(Check("""[{"id":"s","type":"Kpi","query":{"measures":["A","B"]}}]"""));
        Assert.Null(Check("""[{"id":"d","type":"Kpi","query":{"breakdownDimension":"Stage"}}]"""));
    }

    [Fact]
    public void A_total_label_without_a_total_is_refused() =>
        Assert.StartsWith("'k': totalLabel is set", Check("""[{"id":"k","type":"Kpi","query":{"measure":"Amount","totalLabel":"All"}}]"""));

    [Fact]
    public void A_matrix_column_dimension_is_refused() =>
        Assert.Contains("not yet built", Check("""[{"id":"m","type":"Matrix","query":{"measure":"Amount","dimension":"A","columnDimension":"B"}}]"""));

    [Fact]
    public void An_error_inside_a_container_is_found_and_names_the_child() =>
        Assert.Equal("Kpi leaf 'inner' needs a Query.",
            Check("""[{"id":"row","type":"Row","children":[{"id":"inner","type":"Kpi"}]}]"""));
}
