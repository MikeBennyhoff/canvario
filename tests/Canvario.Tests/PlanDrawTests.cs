using System.Text.Json;
using Canvario.Cli;
using Canvario.Sources.Csv;
using Canvario.Viewer;
using BPS.Canvario;

namespace Canvario.Tests;

/// <summary>plan / draw (any-language embedding): the page built from plan-then-draw equals the in-process page for every shipped example and gallery recipe.
/// The "app" here is the test: it runs each planned query on the example's CSV data, writes the rows as JSON exactly as a Node or Python app would, and calls draw.</summary>
public sealed class PlanDrawTests
{
    private static string Examples => Path.Combine(AppContext.BaseDirectory, "examples");

    public static IEnumerable<object[]> Recipes() =>
        Directory.GetFiles(Examples, "*.json").Concat(Directory.GetFiles(Path.Combine(Examples, "gallery"), "*.json"))
            .Where(f => Path.GetFileName(f) != "sources.json")
            .OrderBy(f => f, StringComparer.Ordinal).Select(f => new object[] { Path.GetRelativePath(Examples, f) });

    /// <summary>Null for a recipe that finds its own data (sources.json beside it); the shared example data folder for a gallery recipe.</summary>
    private static string? DataFolderFor(string recipePath) =>
        Path.GetFileName(Path.GetDirectoryName(recipePath)) == "gallery" ? Path.Combine(Examples, "data") : null;

    private static string OpenFolder(string recipePath)
    {
        if (DataFolderFor(recipePath) is { } shared) return shared;
        var parsed = RecipeLoader.ParseFileAsync(recipePath).GetAwaiter().GetResult();
        var (folder, problem) = SourceMapping.Resolve(recipePath, parsed.Recipe!.WarehouseId);
        Assert.True(folder is not null, problem);
        return folder!;
    }

    /// <summary>The app's side: runs one planned query against the example's data and returns its rows as the app would put them in the rows file.</summary>
    private static List<Dictionary<string, object?>> RunOnData(string recipePath, string sql, ref DuckDB.NET.Data.DuckDBConnection? db)
    {
        // Gallery recipes carry no data of their own (a reader supplies it); they run on the example data folder.
        if (db is null) db = CsvSource.Open(OpenFolder(recipePath));
        return CsvSource.RunnerFor(db)(sql, default).GetAwaiter().GetResult();
    }

    /// <summary>Plan, run, draw, repeat until the page is complete. Returns the page and how many draw rounds it took.</summary>
    private static async Task<(string Html, int Rounds)> PlanThenDraw(string recipePath)
    {
        var plan = await RecipePlanner.RunAsync(recipePath, CanvasSqlDialect.SqlServer, null);
        Assert.True(plan.Ok, string.Join("; ", plan.Problems));
        Assert.NotEmpty(plan.Missing);

        var rows = new Dictionary<string, List<Dictionary<string, object?>>>();
        DuckDB.NET.Data.DuckDBConnection? db = null;
        try
        {
            for (var round = 1; round <= 5; round++)
            {
                foreach (var q in plan.Missing)
                {
                    // round trip through JSON text: what leaves the app is text, what draw reads is parsed text
                    var json = JsonSerializer.Serialize(RunOnData(recipePath, q.Sql, ref db));
                    using var doc = JsonDocument.Parse(json);
                    var (parsedRows, problem) = RecipePlanner.ParseRows(JsonDocument.Parse($"{{\"x\":{json}}}").RootElement);
                    Assert.Null(problem);
                    rows[q.Id] = parsedRows!["x"];
                }
                var drawn = await RecipePlanner.RunAsync(recipePath, CanvasSqlDialect.SqlServer, rows);
                Assert.True(drawn.Ok, string.Join("; ", drawn.Problems));
                if (drawn.Complete) return (drawn.Html!, round);
                plan = drawn;
            }
            Assert.Fail("The page was still not complete after 5 rounds.");
            return ("", 0);
        }
        finally { db?.Dispose(); }
    }

    [Theory]
    [MemberData(nameof(Recipes))]
    public async Task Plan_then_draw_page_equals_the_in_process_page(string relative)
    {
        var path = Path.Combine(Examples, relative);
        var inProcess = await RecipeLoader.CheckAsync(path, render: true, dataFolder: DataFolderFor(path));
        Assert.True(inProcess.Ok, string.Join("; ", inProcess.Problems));

        var (html, rounds) = await PlanThenDraw(path);

        Assert.Equal(inProcess.Html, html);
        // The spike's finding is recorded in docs/decisions/canvario.md; a recipe needing more than 2 rounds would change the design.
        Assert.InRange(rounds, 1, 2);
    }

    [Fact]
    public async Task Plan_ids_are_stable_and_the_same_text_has_the_same_id()
    {
        var path = Path.Combine(Examples, "01-kpi-total.json");
        var a = await RecipePlanner.RunAsync(path, CanvasSqlDialect.SqlServer, null);
        var b = await RecipePlanner.RunAsync(path, CanvasSqlDialect.SqlServer, null);
        Assert.Equal(a.Missing.Select(q => q.Id), b.Missing.Select(q => q.Id));
        Assert.All(a.Missing, q => Assert.Equal(RecipePlanner.IdOf(q.Sql), q.Id));
    }

    [Fact]
    public async Task Plan_uses_the_dialect_asked_for()
    {
        var path = Path.Combine(Examples, "05-bar-by-stage.json");
        var pg = await RecipePlanner.RunAsync(path, CanvasSqlDialect.Postgres, null);
        Assert.All(pg.Missing, q => Assert.DoesNotContain("[", q.Sql));
        var ss = await RecipePlanner.RunAsync(path, CanvasSqlDialect.SqlServer, null);
        Assert.Contains(ss.Missing, q => q.Sql.Contains('['));
    }

    [Fact]
    public async Task Draw_with_no_rows_reports_the_queries_it_needs_and_exit_code_3()
    {
        var path = Path.Combine(Examples, "01-kpi-total.json");
        var rowsFile = Path.Combine(Path.GetTempPath(), $"canvario-rows-{Guid.NewGuid():N}.json");
        File.WriteAllText(rowsFile, "{}");
        try
        {
            var o = new StringWriter(); var e = new StringWriter();
            var code = await Cli.Cli.Run(["draw", path, "--rows", rowsFile], o, e);
            Assert.Equal(3, code);
            using var doc = JsonDocument.Parse(o.ToString());
            Assert.False(doc.RootElement.GetProperty("complete").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("queries").GetArrayLength() > 0);
        }
        finally { File.Delete(rowsFile); }
    }

    [Fact]
    public async Task Plan_command_prints_json_and_unknown_dialect_is_a_usage_error()
    {
        var path = Path.Combine(Examples, "01-kpi-total.json");
        var o = new StringWriter(); var e = new StringWriter();
        Assert.Equal(0, await Cli.Cli.Run(["plan", path, "--dialect", "postgres"], o, e));
        using var doc = JsonDocument.Parse(o.ToString());
        Assert.True(doc.RootElement.GetProperty("queries").GetArrayLength() > 0);

        Assert.Equal(2, await Cli.Cli.Run(["plan", path, "--dialect", "oracle"], new StringWriter(), e));
        Assert.Contains("unknown dialect", e.ToString());
    }

    [Fact]
    public void A_rows_file_cell_that_is_an_object_is_refused_in_plain_words()
    {
        using var doc = JsonDocument.Parse("{\"q1\":[{\"a\":{\"b\":1}}]}");
        var (rows, problem) = RecipePlanner.ParseRows(doc.RootElement);
        Assert.Null(rows);
        Assert.Contains("column 'a'", problem);
    }
}
