using System.Diagnostics;
using System.Text.Json;
using Canvario.Mcp;

namespace Canvario.Tests;

/// <summary>canvario-mcp: the tools give the AI the viewer's own verdicts, refuse paths they should not touch, and the server really speaks the protocol over standard input and output.</summary>
public sealed class McpServerTests : IDisposable
{
    private readonly List<string> _temp = [];
    private readonly string? _savedFolders = Environment.GetEnvironmentVariable("CANVARIO_MCP_FOLDERS");

    public McpServerTests() => Environment.SetEnvironmentVariable("CANVARIO_MCP_FOLDERS", Path.GetFullPath(Path.GetTempPath()));   // the server reads only folders it is told about

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("CANVARIO_MCP_FOLDERS", _savedFolders);
        foreach (var d in _temp) try { Directory.Delete(d, true); } catch { /* best effort */ }
    }

    private static string Examples => Path.Combine(AppContext.BaseDirectory, "examples");

    /// <summary>A folder holding one example report with its mapping and data beside it, as an AI would be working on.</summary>
    private string Place(string recipeText)
    {
        var dir = Path.Combine(Path.GetTempPath(), "canvario-mcp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        _temp.Add(dir);
        File.Copy(Path.Combine(Examples, "sources.json"), Path.Combine(dir, "sources.json"));
        foreach (var src in Directory.GetFiles(Path.Combine(Examples, "data"), "*", SearchOption.AllDirectories))
        {
            var to = Path.Combine(dir, "data", Path.GetRelativePath(Path.Combine(Examples, "data"), src));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(src, to);
        }
        var path = Path.Combine(dir, "r.json");
        File.WriteAllText(path, recipeText);
        return path;
    }

    private static string Good => File.ReadAllText(Path.Combine(Examples, "01-kpi-total.json"));

    [Fact]
    public async Task Validate_says_OK_for_a_good_report_and_lists_the_problems_of_a_bad_one_the_way_the_red_bar_would()
    {
        Assert.StartsWith("OK.", await CanvarioTools.ValidateReport(Place(Good)));

        var bad = await CanvarioTools.ValidateReport(Place(Good.Replace("\"blocks\"", "\"blocks_broken\"")));
        Assert.StartsWith("NOT OK.", bad);
        Assert.Contains("blocks", bad);
    }

    [Fact]
    public async Task A_path_that_is_not_an_existing_json_file_is_refused_before_anything_is_read()
    {
        Assert.Contains(".json", await CanvarioTools.ValidateReport(@"C:\Windows\win.ini"));
        Assert.Contains("no file", await CanvarioTools.ValidateReport(Path.Combine(Path.GetTempPath(), "nope-" + Guid.NewGuid().ToString("N") + ".json")));
        Assert.Contains("full path", await CanvarioTools.ValidateReport(""));
    }

    [Fact]
    public async Task Render_page_writes_one_self_contained_html_next_to_the_report_and_refuses_other_places()
    {
        var report = Place(Good);
        var page = Path.Combine(Path.GetDirectoryName(report)!, "out.html");

        var said = await CanvarioTools.RenderReportPage(report, page);

        Assert.StartsWith("Saved ", said);
        var html = File.ReadAllText(page);
        Assert.Contains("data-canvario-block", html);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);

        Assert.Contains("must end in .html", await CanvarioTools.RenderReportPage(report, Path.Combine(Path.GetDirectoryName(report)!, "out.exe")));
        Assert.Contains("report's folder or the temp folder", await CanvarioTools.RenderReportPage(report, @"C:\Windows\System32\out.html"));
    }

    [Fact]
    public async Task Render_page_does_not_write_a_page_for_a_report_that_has_problems()
    {
        var report = Place(Good.Replace("\"blocks\"", "\"blocks_broken\""));
        var page = Path.Combine(Path.GetDirectoryName(report)!, "out.html");

        Assert.StartsWith("NOT OK.", await CanvarioTools.RenderReportPage(report, page));
        Assert.False(File.Exists(page));
    }

    [Fact]
    public void Examples_the_schema_the_rules_and_the_selection_come_from_the_viewers_own_code_and_files()
    {
        var list = CanvarioTools.ListExamples();
        Assert.Contains("05-bar-by-stage.json", list);
        Assert.DoesNotContain("sources.json", list);

        Assert.Contains("\"blocks\"", CanvarioTools.GetExample("01-kpi-total.json"));
        Assert.Contains("no example called", CanvarioTools.GetExample(@"..\..\secrets.json"));   // no folder escape
        Assert.Contains("no example called", CanvarioTools.GetExample("sources.json"));

        Assert.Contains("\"properties\"", CanvarioTools.GetSchema());
        Assert.StartsWith("Report file: ", CanvarioTools.GetInstructions(@"C:\r\x.json"));

        var report = Place(Good);
        Assert.Contains("Nothing is selected", CanvarioTools.ReadSelection(report));
        SelectionFileWriter(report);
        Assert.Contains("by-stage", CanvarioTools.ReadSelection(report));
    }

    private static void SelectionFileWriter(string report) =>
        Canvario.Viewer.SelectionFile.Write(report, [new Canvario.Viewer.Selection("by-stage", "Bar", "bar", "Closed Won: 1.2M", 1)], "too small");

    [Fact]
    public async Task With_no_folder_named_nothing_is_read_and_a_file_outside_the_named_folders_is_refused()
    {
        var report = Place(Good);

        Environment.SetEnvironmentVariable("CANVARIO_MCP_FOLDERS", null);
        Assert.Contains("CANVARIO_MCP_FOLDERS", await CanvarioTools.ValidateReport(report));
        Assert.Contains("CANVARIO_MCP_FOLDERS", CanvarioTools.ReadSelection(report));

        Environment.SetEnvironmentVariable("CANVARIO_MCP_FOLDERS", Path.Combine(Path.GetTempPath(), "some-other-folder-" + Guid.NewGuid().ToString("N")));
        Assert.Contains("not under a folder", await CanvarioTools.ValidateReport(report));
        Assert.Contains("not under a folder", await CanvarioTools.RenderReportPage(report, Path.Combine(Path.GetDirectoryName(report)!, "o.html")));
    }

    [Fact]
    public async Task A_json_file_that_is_not_a_report_gets_a_flat_refusal_that_echoes_none_of_its_content()
    {
        var path = Place("""{ "apiKeyHolder": "sk-live-123", "blocks": 5 }""");

        var said = await CanvarioTools.ValidateReport(path);

        Assert.StartsWith("NOT OK. This file does not look like a Canvario report", said);
        Assert.DoesNotContain("apiKeyHolder", said);
        Assert.DoesNotContain("sk-live", said);
        Assert.Contains("does not look like", await CanvarioTools.RenderReportPage(path, Path.Combine(Path.GetDirectoryName(path)!, "o.html")));
    }

    [Fact]
    public async Task The_server_speaks_the_protocol_over_standard_input_and_lists_its_tools()
    {
        var dotnet = @"C:\Program Files\dotnet\dotnet.exe";
        var dll = Path.Combine(AppContext.BaseDirectory, "canvario-mcp.dll");
        Assert.True(File.Exists(dotnet), "dotnet.exe not at its usual place");
        Assert.True(File.Exists(dll), "canvario-mcp.dll was not built beside the tests");

        var psi = new ProcessStartInfo(dotnet) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        psi.ArgumentList.Add(dll);
        using var proc = Process.Start(psi)!;
        try
        {
            await proc.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""");
            await proc.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
            await proc.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/list","params":{}}""");
            await proc.StandardInput.FlushAsync();

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            string? toolsLine = null;
            while (toolsLine is null)
            {
                var line = await proc.StandardOutput.ReadLineAsync(cts.Token);
                Assert.NotNull(line);
                if (line!.Contains("\"id\":2")) toolsLine = line;
            }
            using var doc = JsonDocument.Parse(toolsLine);
            var names = doc.RootElement.GetProperty("result").GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("name").GetString()).ToList();
            foreach (var expected in new[] { "validate_report", "render_report_page", "get_instructions", "read_selection", "list_examples", "get_example", "get_schema" })
                Assert.Contains(expected, names);
        }
        finally
        {
            try { proc.Kill(entireProcessTree: true); } catch (InvalidOperationException) { /* already gone */ }
        }
    }
}
