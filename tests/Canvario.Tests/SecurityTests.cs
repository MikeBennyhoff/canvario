using System.Text.Json;
using Canvario.Sources.Csv;
using Canvario.Viewer;
using BPS.Canvario;

namespace Canvario.Tests;

/// <summary>Hostile input: a recipe, a CSV or a data folder written by someone who wants the viewer to run their code, read their files or hang.
/// Each test is one line of docs/threat-model.md.</summary>
public sealed class SecurityTests : IDisposable
{
    private readonly List<string> _temp = [];

    public void Dispose()
    {
        foreach (var d in _temp) try { Directory.Delete(d, true); } catch { /* best effort */ }
    }

    private string Temp()
    {
        var d = Path.Combine(Path.GetTempPath(), "canvario-sec-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        _temp.Add(d);
        return d;
    }

    private static string ExampleData => Path.Combine(AppContext.BaseDirectory, "examples", "data");

    /// <summary>A folder with recipe.json and data\salesforce\Opportunity.csv written from the given rows (header: Id,AccountId,StageName,Amount).</summary>
    private string Place(string recipeJson, params string[] csvRows)
    {
        var dir = Temp();
        Directory.CreateDirectory(Path.Combine(dir, "data", "salesforce"));
        File.WriteAllText(Path.Combine(dir, "data", "salesforce", "Opportunity.csv"), "Id,AccountId,StageName,Amount\n" + string.Join("\n", csvRows) + "\n");
        File.WriteAllText(Path.Combine(dir, "sources.json"), """{"sources":{"sample-data":{"type":"csv","folder":"data"}}}""");
        var path = Path.Combine(dir, "recipe.json");
        File.WriteAllText(path, recipeJson);
        return path;
    }

    private const string Script = "<script>alert(1)</script>";
    private const string Img = "\\\"><img src=x onerror=alert(1)>";

    [Fact]
    public async Task Hostile_text_anywhere_in_a_recipe_is_encoded_not_drawn_as_markup()
    {
        var json = """
            {"id":"r","title":"T @S@","subtitle":"S @S@","eyebrow":"E @S@","sourceLine":"L @S@",
             "warehouseId":"sample-data","schema":"salesforce","table":"Opportunity",
             "blocks":[
               {"id":"t","type":"Text","text":"@S@ @I@"},
               {"id":"k","type":"Kpi","label":"@S@","title":"@I@","caption":"@S@","query":{"measure":"Amount"}},
               {"id":"b","type":"Bar","title":"@S@","subtitle":"@I@","query":{"measure":"Amount","dimension":"StageName"}}]}
            """.Replace("@S@", Script).Replace("@I@", Img);
        var r = await RecipeLoader.LoadAsync(Place(json, "1,A,Won,10", "2,B,Lost,20"));
        Assert.True(r.Ok, string.Join("; ", r.Problems));
        Assert.DoesNotContain("<script", r.Html!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", r.Html!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<iframe", r.Html!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Hostile_values_in_the_data_are_encoded_not_drawn_as_markup()
    {
        var json = """
            {"id":"r","title":"T","warehouseId":"sample-data","schema":"salesforce","table":"Opportunity","blocks":[
            {"id":"b","type":"Bar","title":"By stage","query":{"measure":"Amount","dimension":"StageName"}},
            {"id":"t","type":"Table","title":"By account","query":{"measure":"Amount","dimension":"AccountId"}}]}
            """;
        var rows = new[] { "1,\"<img src=x onerror=alert(1)>\",\"<script>alert(1)</script>\",10", "2,\"<b onmouseover=alert(1)>x</b>\",\"\"\"><svg onload=alert(1)>\",20" };
        var r = await RecipeLoader.LoadAsync(Place(json, rows));
        Assert.True(r.Ok, string.Join("; ", r.Problems));
        // The chart draws its own <svg>, so look for the injected payloads, not for tags the page uses itself.
        foreach (var bad in new[] { "<script", "<img", "<svg onload", "<b onmouseover" })
            Assert.DoesNotContain(bad, r.Html!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;", r.Html!);
    }

    [Fact]
    public async Task Only_http_https_mailto_and_relative_links_become_links()
    {
        var blocks = string.Join(",", new[]
        {
            ("js", "javascript:alert(1)"), ("data", "data:text/html,<script>alert(1)</script>"), ("vb", "vbscript:msgbox(1)"),
            ("file", "file:///C:/Windows/win.ini"), ("web", "https://example.com/a"), ("mail", "mailto:a@example.com"), ("rel", "/reports/x"),
        }.Select(x => "{\"id\":\"" + x.Item1 + "\",\"type\":\"Text\",\"text\":\"link " + x.Item1 + "\",\"href\":\"" + x.Item2 + "\"}"));
        var json = "{\"id\":\"r\",\"title\":\"T\",\"warehouseId\":\"sample-data\",\"schema\":\"salesforce\",\"table\":\"Opportunity\",\"blocks\":[" + blocks + "]}";
        var r = await RecipeLoader.LoadAsync(Place(json, "1,A,Won,10"));
        Assert.True(r.Ok, string.Join("; ", r.Problems));
        foreach (var bad in new[] { "href=\"javascript", "href=\"data:", "href=\"vbscript", "href=\"file:" })
            Assert.DoesNotContain(bad, r.Html!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("href=\"https://example.com/a\"", r.Html!);
        Assert.Contains("mailto:a@example.com", r.Html!);
    }

    [Fact]
    public async Task A_table_or_schema_name_with_punctuation_is_refused_as_an_identifier()
    {
        var json = """{"id":"r","title":"T","warehouseId":"sample-data","schema":"salesforce","table":"Opportunity\"; DROP TABLE x;--","blocks":[{"id":"k","type":"Kpi","query":{"measure":"Amount"}}]}""";
        var r = await RecipeLoader.LoadAsync(Place(json, "1,A,Won,10"));
        Assert.False(r.Ok);
        Assert.Contains("is not a valid identifier", r.Problems[0]);
    }

    [Fact]
    public async Task Deeply_nested_json_is_a_problem_not_a_crash()
    {
        var json = "{\"id\":\"r\",\"x\":" + new string('[', 300) + new string(']', 300) + "}";
        var r = await RecipeLoader.LoadAsync(Place(json, "1,A,Won,10"));
        Assert.False(r.Ok);
        Assert.StartsWith("The file is not valid JSON", r.Problems[0]);
    }

    [Fact]
    public async Task A_page_too_large_to_show_is_refused()
    {
        var text = new string('x', 700);
        var blocks = string.Join(",", Enumerable.Range(0, 2400).Select(i => "{\"id\":\"t" + i + "\",\"type\":\"Text\",\"text\":\"" + text + "\"}"));
        var json = "{\"id\":\"r\",\"title\":\"T\",\"warehouseId\":\"sample-data\",\"schema\":\"salesforce\",\"table\":\"Opportunity\",\"blocks\":[" + blocks + "]}";
        Assert.True(json.Length < RecipeLoader.MaxFileBytes, "the test file must be under the size cap so the page cap is what refuses it");
        var r = await RecipeLoader.LoadAsync(Place(json, "1,A,Won,10"));
        Assert.False(r.Ok);
        Assert.Contains("too large", r.Problems[0]);
    }

    [Fact]
    public void A_csv_over_the_size_cap_is_refused_without_reading_it()
    {
        var dir = Temp();
        Directory.CreateDirectory(Path.Combine(dir, "salesforce"));
        using (var fs = File.Create(Path.Combine(dir, "salesforce", "Huge.csv"))) fs.SetLength(CsvSource.MaxCsvBytes + 1);
        var ex = Assert.Throws<InvalidOperationException>(() => CsvSource.Open(dir));
        Assert.Contains("larger than", ex.Message);
    }

    [Fact]
    public void A_symlink_to_a_folder_or_a_file_outside_the_data_folder_is_not_followed()
    {
        var outside = Temp();
        File.WriteAllText(Path.Combine(outside, "Secret.csv"), "a\n1\n");
        Directory.CreateDirectory(Path.Combine(outside, "salesforce"));
        File.WriteAllText(Path.Combine(outside, "salesforce", "Stolen.csv"), "a\n1\n");

        var data = Temp();
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(data, "linkedschema"), Path.Combine(outside, "salesforce"));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            return; // This machine may not create symlinks without extra rights; the check itself is exercised where it can.
        }
        var ex1 = Assert.Throws<InvalidOperationException>(() => CsvSource.Open(data));
        Assert.Contains("is a link", ex1.Message);

        var data2 = Temp();
        Directory.CreateDirectory(Path.Combine(data2, "salesforce"));
        File.CreateSymbolicLink(Path.Combine(data2, "salesforce", "Secret.csv"), Path.Combine(outside, "Secret.csv"));
        var ex2 = Assert.Throws<InvalidOperationException>(() => CsvSource.Open(data2));
        Assert.Contains("is a link", ex2.Message);
    }

    [Fact]
    public void A_junction_to_a_folder_outside_the_data_folder_is_not_followed()
    {
        // A junction needs no special rights on Windows, so unlike a symlink this runs on an ordinary account.
        // The one program started is cmd.exe by its full literal path (never a bare name, never a path built from a variable).
        const string Cmd = @"C:\Windows\System32\cmd.exe";
        if (!OperatingSystem.IsWindows() || !File.Exists(Cmd)) return;
        var outside = Temp();
        File.WriteAllText(Path.Combine(outside, "Stolen.csv"), "a\n1\n");
        var data = Temp();
        var link = Path.Combine(data, "linkedschema");
        var started = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = Cmd,
            Arguments = $"/c mklink /J \"{link}\" \"{outside}\"",
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
        })!;
        started.WaitForExit(15000);
        Assert.True(started.ExitCode == 0 && Directory.Exists(link), "the junction could not be created on this machine");

        var ex = Assert.Throws<InvalidOperationException>(() => CsvSource.Open(data));
        Assert.Contains("is a link", ex.Message);
        Directory.Delete(link); // remove the junction itself, never what it points at
    }

    [Fact]
    public async Task A_draw_that_ignores_the_cancel_signal_is_still_given_up_on_at_the_time_limit()
    {
        var recipe = JsonSerializer.Deserialize<CanvasRecipe>(
            """{"id":"r","title":"T","warehouseId":"x","table":"t","blocks":[{"id":"k","type":"Kpi","query":{"measure":"Amount"}}]}""",
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } })!;
        using var finished = new ManualResetEventSlim();
        CanvasRecipeRenderer.QueryRunner slow = (_, _) => { Thread.Sleep(5000); return Task.FromResult(new List<Dictionary<string, object?>> { new() { ["Amount"] = "1" } }); };

        await Assert.ThrowsAsync<TimeoutException>(() => RecipeLoader.RenderWithTimeoutAsync(recipe, slow, TimeSpan.FromMilliseconds(200), default, finished.Set));
        // WHY not a stopwatch limit: a busy build machine can be a second late. What matters is that the caller got its
        // answer while the draw (5 seconds) was still running, so it was given up on and not waited for.
        Assert.False(finished.IsSet, "the time limit was reached only after the slow draw had already finished");

        Assert.True(finished.Wait(TimeSpan.FromSeconds(10)), "the abandoned draw never released its database");
    }

    [Fact]
    public async Task A_draw_inside_the_time_limit_returns_its_page_and_releases_the_database_once()
    {
        var recipe = JsonSerializer.Deserialize<CanvasRecipe>(
            """{"id":"r","title":"T","warehouseId":"x","table":"t","blocks":[{"id":"k","type":"Kpi","query":{"measure":"Amount"}}]}""",
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } })!;
        var released = 0;
        CanvasRecipeRenderer.QueryRunner quick = (_, _) => Task.FromResult(new List<Dictionary<string, object?>> { new() { ["Amount"] = "7" } });
        var (html, _) = await RecipeLoader.RenderWithTimeoutAsync(recipe, quick, TimeSpan.FromSeconds(5), default, () => Interlocked.Increment(ref released));
        Assert.Contains("T", html);
        Assert.Equal(1, released);
    }
}
