using Canvario.Viewer;

namespace Canvario.Tests;

/// <summary>"Make this bar yellow": a recipe's highlights colour named bars and points, win over the largest-bar default, and anything that cannot be drawn is reported, never dropped silently.</summary>
public sealed class HighlightTests : IDisposable
{
    private readonly List<string> _temp = [];

    public void Dispose()
    {
        foreach (var d in _temp) try { Directory.Delete(d, true); } catch { /* best effort */ }
    }

    private static string Examples => Path.Combine(AppContext.BaseDirectory, "examples");

    private static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
        foreach (var d in Directory.GetDirectories(from)) CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
    }

    private string Prepare(string recipeJson)
    {
        var dir = Path.Combine(Path.GetTempPath(), "canvario-hl-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        _temp.Add(dir);
        CopyDir(Path.Combine(Examples, "data"), Path.Combine(dir, "data"));
        File.WriteAllText(Path.Combine(dir, "sources.json"), """{"sources":{"sample-data":{"type":"csv","folder":"data"}}}""");
        var path = Path.Combine(dir, "recipe.json");
        File.WriteAllText(path, recipeJson);
        return path;
    }

    private static string Recipe(string type, string extra, string chartExtra = "") => $$"""
    { "id": "r", "title": "T", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
      "blocks": [ { "id": "b", "type": "{{type}}", "query": { "measure": "Amount", "dimension": "{{(type == "Line" ? "CloseDate" : "StageName")}}", "aggregate": "sum", "sort": "Value", "sortDir": "Descending"{{chartExtra}} }, {{extra}} } ] }
    """;

    [Fact]
    public async Task The_shipped_example_colours_the_named_bars_and_nothing_else()
    {
        var r = await RecipeLoader.LoadAsync(Prepare(File.ReadAllText(Path.Combine(Examples, "17-bar-highlight.json"))));

        Assert.True(r.Ok, string.Join("; ", r.Problems));
        Assert.Contains("rpt-chart-bar rpt-hl-yellow\"><title>Negotiation:", r.Html);
        Assert.Contains("rpt-chart-bar rpt-hl-gray\"><title>Closed Lost:", r.Html);
        Assert.Contains("<title>Closed Won:", r.Html);
        Assert.DoesNotContain("rpt-hl-yellow\"><title>Closed Won", r.Html);
        Assert.Empty(r.Notes ?? []);
    }

    [Fact]
    public async Task A_highlight_wins_over_the_largest_bar_being_red_and_matches_ignoring_case()
    {
        // Closed Won is the largest bar, so by default it carries the "max" class; the highlight must replace it.
        var r = await RecipeLoader.LoadAsync(Prepare(Recipe("Bar", """ "highlights": [ { "label": "closed won", "color": "green" } ] """)));

        Assert.True(r.Ok, string.Join("; ", r.Problems));
        Assert.Contains("rpt-chart-bar rpt-hl-green\"><title>Closed Won:", r.Html);
        Assert.DoesNotContain("class=\"rpt-chart-bar rpt-chart-bar-max\"", r.Html);
    }

    [Fact]
    public async Task A_highlighted_line_point_is_coloured_and_drawn_larger()
    {
        var r = await RecipeLoader.LoadAsync(Prepare(Recipe("Line", """ "highlights": [ { "label": "2026-03-31", "color": "orange" } ] """)));

        Assert.True(r.Ok, string.Join("; ", r.Problems));
        Assert.Matches("r=\"5\" class=\"rpt-chart-pt rpt-hl-orange\"><title>2026-03-31", r.Html);
    }

    [Fact]
    public async Task A_label_that_matches_no_bar_is_reported_not_dropped()
    {
        var r = await RecipeLoader.LoadAsync(Prepare(Recipe("Bar", """ "highlights": [ { "label": "Negotiaton", "color": "yellow" } ] """)));

        Assert.True(r.Ok, string.Join("; ", r.Problems));
        Assert.Contains(r.Notes ?? [], n => n.Contains("Negotiaton") && n.Contains("no bar or point has that label"));
        Assert.DoesNotContain("rpt-hl-yellow\"", r.Html);
    }

    [Fact]
    public async Task A_treemap_and_a_stacked_bar_say_they_do_not_draw_highlights()
    {
        var treemap = await RecipeLoader.LoadAsync(Prepare(Recipe("Bar", """ "highlights": [ { "label": "Closed Won", "color": "red" } ] """, """, "renderAs": "treemap" """)));
        Assert.True(treemap.Ok, string.Join("; ", treemap.Problems));
        Assert.Contains(treemap.Notes ?? [], n => n.Contains("highlights") && n.Contains("treemap"));

        var stacked = await RecipeLoader.LoadAsync(Prepare(Recipe("Bar", """ "highlights": [ { "label": "Closed Won", "color": "red" } ] """, """, "seriesDimension": "OwnerId" """)));
        Assert.True(stacked.Ok, string.Join("; ", stacked.Problems));
        Assert.Contains(stacked.Notes ?? [], n => n.Contains("highlights") && n.Contains("plain one-series"));
    }

    [Fact]
    public async Task A_colour_that_is_not_a_name_is_refused_and_no_class_is_ever_built_from_it()
    {
        var r = await RecipeLoader.LoadAsync(Prepare(Recipe("Bar", """ "highlights": [ { "label": "Closed Won", "color": "red\" onload=\"x" } ] """)));

        Assert.False(r.Ok);
        Assert.Contains(r.Problems, p => p.Contains("is not one of yellow, orange, red, green, blue, gray"));
    }
}
