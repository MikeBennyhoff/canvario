using System.Text.Json;
using System.Text.Json.Serialization;
using Canvario.Sources.Csv;
using BPS.Canvario;

namespace Canvario.Tests;

/// <summary>Bug repros for drawing faults found while the graph reference was written (2026-12-03): each draws on the shipped sample CSVs, as canvasctl does.</summary>
public sealed class DrawingFixTests
{
    private static readonly JsonSerializerOptions Opts = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private static string Examples => Path.Combine(AppContext.BaseDirectory, "examples");

    /// <summary>One block over salesforce.Opportunity (or <paramref name="table"/>); returns the page, the render notes and every query that ran.</summary>
    private static async Task<(string Html, IReadOnlyList<CanvasBlockNote> Notes, List<string> Sql)> Draw(string block, string table = "Opportunity")
    {
        var json = $$"""{"id":"r","title":"T","warehouseId":"sample-data","schema":"salesforce","table":"{{table}}","blocks":[{{block}}]}""";
        using var conn = CsvSource.Open(Path.Combine(Examples, "data"));
        var run = CsvSource.RunnerFor(conn);
        var sql = new List<string>();
        var (html, notes) = await CanvasRecipeRenderer.RenderWithNotesAsync(
            JsonSerializer.Deserialize<CanvasRecipe>(json, Opts)!, (q, ct) => { sql.Add(q); return run(q, ct); });
        return (html, notes, sql);
    }

    [Fact]
    public async Task Period_movers_draw_on_the_csv_runner()
    {
        var (html, _, _) = await Draw("""
            {"id":"m","type":"Table","query":{"measure":"Amount","dimension":"AccountId","priorPeriodColumn":"CloseDate",
             "currentPeriodStart":"2026-07-01","currentPeriodEndExclusive":"2027-01-01","priorPeriodStart":"2026-01-01","priorPeriodEndExclusive":"2026-07-01"}}
            """);
        Assert.Contains("Contoso Ltd", html);
    }

    [Fact]
    public void Only_the_period_movers_isnull_is_rewritten() =>
        Assert.Equal("SELECT COALESCE(c.CurVal,0) WHERE \"A\" = 'ISNULL(x,0)'", CsvSource.Translate("SELECT ISNULL(c.CurVal,0) WHERE [A] = 'ISNULL(x,0)'"));

    [Fact]
    public async Task A_limited_bar_keeps_its_real_overlay_values()
    {
        // The top 5 accounts by amount are not the top 5 by deal count: Wingtip Aviation has deals and read 0.
        var (html, _, _) = await Draw("""
            {"id":"c","type":"Bar","query":{"measure":"Amount","dimension":"AccountId","sort":"Value","sortDir":"Descending","limit":5,
             "overlayMeasure":"Id","overlayAggregate":"count"}}
            """);
        Assert.Contains("Id — Wingtip Aviation: ", html);
        Assert.DoesNotContain("Id — Wingtip Aviation: 0<", html);
    }

    [Fact]
    public async Task Ranked_card_segment_and_margin_lookups_are_not_limited()
    {
        var (_, _, sql) = await Draw("""
            {"id":"c","type":"Table","query":{"measure":"Amount","dimension":"AccountId","sort":"Value","sortDir":"Descending","limit":5,"renderAs":"rankedCards",
             "marginMeasure":"Amount","segmentSources":[{"seriesLabel":"Deals","table":"Opportunity","measure":"Id","aggregate":"count"}]}}
            """);
        Assert.Equal(3, sql.Count);
        Assert.Contains("TOP 5", sql[0]);
        Assert.All(sql.Skip(1), q => Assert.DoesNotContain("TOP", q));
    }

    [Fact]
    public async Task Ranked_cards_example_shows_the_largest_account_first()
    {
        var path = Path.Combine(Examples, "15-ranked-cards.json");
        var query = JsonSerializer.Deserialize<CanvasRecipe>(await File.ReadAllTextAsync(path), Opts)!.Blocks[0].Query!;
        Assert.Equal(("Value", "Descending"), (query.Sort, query.SortDir));
    }

    [Fact]
    public async Task Two_series_sources_with_one_label_are_refused()
    {
        var ex = await Assert.ThrowsAsync<CanvasRecipeException>(() => Draw("""
            {"id":"s","type":"Bar","query":{"measure":"ignored","dimension":"StageName","seriesSources":[
             {"seriesLabel":"A","table":"Opportunity","measure":"Amount"},{"seriesLabel":"A","table":"Opportunity","measure":"Amount"}]}}
            """));
        Assert.Contains("seriesLabel 'A' twice", ex.Message);
    }

    [Fact]
    public async Task Series_sources_overlay_reads_the_blocks_own_table()
    {
        var (_, _, sql) = await Draw("""
            {"id":"s","type":"Bar","table":"Opportunity","query":{"measure":"ignored","dimension":"StageName","overlayMeasure":"Amount","seriesSources":[
             {"seriesLabel":"A","table":"Opportunity","measure":"Amount"},{"seriesLabel":"B","table":"Opportunity","measure":"Amount"}]}}
            """, table: "OpportunityLineItem");
        Assert.Equal(2, sql.Count);
        Assert.DoesNotContain("OpportunityLineItem", sql[1]);
    }

    [Fact]
    public async Task A_one_point_line_says_why_nothing_is_drawn()
    {
        var (_, notes, _) = await Draw("""{"id":"l","type":"Line","query":{"measure":"Amount","dimension":"CloseDate","limit":1}}""");
        Assert.Contains(notes, n => n.BlockId == "l" && n.Requested == "line");
    }

    [Fact]
    public async Task Caption_is_kept_with_series_measures()
    {
        var (html, _, _) = await Draw("""
            {"id":"l","type":"Line","caption":"Booked amounts only","query":{"measure":"ignored","dimension":"CloseDate","seriesMeasures":[{"measure":"Amount"}]}}
            """);
        Assert.Contains("Booked amounts only", html);
    }

    [Fact]
    public async Task Highlights_on_a_bar_with_an_overlay_are_reported()
    {
        var (_, notes, _) = await Draw("""
            {"id":"c","type":"Bar","highlights":[{"label":"Contoso Ltd","color":"blue"}],"query":{"measure":"Amount","dimension":"AccountId","overlayMeasure":"Id","overlayAggregate":"count"}}
            """);
        Assert.Contains(notes, n => n.BlockId == "c" && n.Requested == "highlights");
    }
}
