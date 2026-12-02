using Canvario.Viewer;

namespace Canvario.Tests;

/// <summary>Go H: what changed between two versions, the line comparison for History, where a number comes from, the empty-chart warning and the draw time.</summary>
public sealed class TrustTests : IDisposable
{
    private readonly List<string> _temp = [];

    public void Dispose()
    {
        foreach (var d in _temp) try { Directory.Delete(d, true); } catch { /* best effort */ }
    }

    private const string Base = """
    { "id": "r", "title": "Stage report", "warehouseId": "sample-data", "schema": "salesforce", "table": "Opportunity",
      "filters": [ { "column": "Amount", "min": "1000", "maxExclusive": "9000000" } ],
      "blocks": [
        { "id": "k", "type": "Kpi", "title": "Total", "query": { "measure": "Amount", "aggregate": "sum" } },
        { "id": "row", "type": "Row", "children": [
          { "id": "bar", "type": "Bar", "title": "By stage", "query": { "measure": "Amount", "dimension": "StageName", "aggregate": "sum", "sort": "Value", "sortDir": "Descending", "limit": 5 } } ] } ] }
    """;

    [Fact]
    public void The_summary_counts_changed_added_and_removed_blocks_by_id_and_ignores_layout_whitespace()
    {
        var spaced = Base.Replace("{ \"", "{\r\n      \"").Replace(", \"", ",\r\n      \"");   // same report, different whitespace outside the strings
        Assert.Null(RecipeDiff.Summarize(Base, spaced));

        var changed = Base.Replace("\"By stage\"", "\"Pipeline by stage\"");
        Assert.Equal("1 block changed (bar)", RecipeDiff.Summarize(Base, changed));

        var added = Base.Replace("\"blocks\": [", "\"blocks\": [ { \"id\": \"note\", \"type\": \"Text\", \"text\": \"hi\" },");
        Assert.Equal("1 added (note)", RecipeDiff.Summarize(Base, added));

        var removed = Base.Replace("{ \"id\": \"k\", \"type\": \"Kpi\", \"title\": \"Total\", \"query\": { \"measure\": \"Amount\", \"aggregate\": \"sum\" } },", "");
        Assert.Equal("1 removed (k)", RecipeDiff.Summarize(Base, removed));
    }

    [Fact]
    public void A_title_only_change_and_a_settings_change_are_told_apart_and_unreadable_text_says_nothing()
    {
        Assert.Equal("the title changed", RecipeDiff.Summarize(Base, Base.Replace("\"Stage report\"", "\"Pipeline\"")));
        Assert.StartsWith("report settings changed", RecipeDiff.Summarize(Base, Base.Replace("\"min\": \"1000\"", "\"min\": \"2000\""))!);
        Assert.Null(RecipeDiff.Summarize(Base, "{ not json"));
        Assert.Null(RecipeDiff.Summarize(null, Base));
    }

    [Fact]
    public void The_line_comparison_shows_what_was_there_and_what_is_there_now_with_one_line_of_context()
    {
        var older = "a\nb\nc\nd\ne\nf\ng";
        var newer = "a\nb\nC\nd\ne\nf\ng";
        var diff = RecipeDiff.Lines(older, newer).Replace("\r\n", "\n");

        Assert.Contains("- c", diff);
        Assert.Contains("+ C", diff);
        Assert.Contains("  b", diff);   // context before
        Assert.DoesNotContain("  a\n", diff);   // far lines are left out
        Assert.Equal("No differences.", RecipeDiff.Lines("x", "x"));
        Assert.Contains("too long", RecipeDiff.Lines(string.Join("\n", Enumerable.Range(0, 50)), "x", maxLines: 10));
    }

    [Fact]
    public void Where_a_number_comes_from_is_said_in_plain_words_from_the_file_alone_and_never_as_SQL()
    {
        var bar = NumberSource.Describe(Base, "bar")!;

        Assert.StartsWith("The total of Amount, from table salesforce.Opportunity", bar);
        Assert.Contains("grouped by StageName", bar);
        Assert.Contains("top 5", bar);
        Assert.Contains("filter: Amount from 1000 to 9000000 (not including the end)", bar);
        Assert.DoesNotContain("SELECT", bar, StringComparison.OrdinalIgnoreCase);

        Assert.Contains("The total of Amount", NumberSource.Describe(Base, "k")!);
        Assert.Null(NumberSource.Describe(Base, "row"));        // a container has no number
        Assert.Null(NumberSource.Describe(Base, "missing"));
        Assert.Null(NumberSource.Describe("{ not json", "k"));
    }

    [Fact]
    public async Task A_chart_with_no_rows_is_reported_as_empty_and_every_draw_reports_how_long_and_how_big()
    {
        var examples = Path.Combine(AppContext.BaseDirectory, "examples");
        var dir = Path.Combine(Path.GetTempPath(), "canvario-trust-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        _temp.Add(dir);
        File.Copy(Path.Combine(examples, "sources.json"), Path.Combine(dir, "sources.json"));
        foreach (var src in Directory.GetFiles(Path.Combine(examples, "data"), "*", SearchOption.AllDirectories))
        {
            var to = Path.Combine(dir, "data", Path.GetRelativePath(Path.Combine(examples, "data"), src));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(src, to);
        }
        var path = Path.Combine(dir, "r.json");
        File.WriteAllText(path, Base.Replace("\"min\": \"1000\"", "\"min\": \"99999999999\"").Replace("\"maxExclusive\": \"9000000\"", "\"maxExclusive\": \"99999999999999\""));

        var r = await RecipeLoader.LoadAsync(path);

        Assert.True(r.Ok, string.Join("; ", r.Problems));
        Assert.Contains(r.Notes!, n => n.Contains("'bar'") && n.Contains("no values"));
        Assert.True(r.HtmlChars > 1000);
        Assert.True(r.DrawMs >= 0);
    }
}
