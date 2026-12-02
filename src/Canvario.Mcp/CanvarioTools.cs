using System.ComponentModel;
using System.Text;
using System.Text.Json;
using Canvario.Viewer;
using ModelContextProtocol.Server;

namespace Canvario.Mcp;

/// <summary>The tools of canvario-mcp. Each is a thin, testable wrapper over the viewer's own logic (<see cref="RecipeLoader"/>, <see cref="AiText"/>, <see cref="ExampleLibrary"/>), so the AI sees exactly the verdict the viewer shows.
/// INVARIANT: a report path must name an existing .json file; text is capped by the loader (2 MB); no tool returns data rows, SQL or anything but the report's own words, its problems, the rules and the selection file.
/// INVARIANT: the only write is <see cref="RenderReportPage"/>, to a .html file inside the report's folder or the temp folder. SEE: docs/mcp.md.</summary>
[McpServerToolType]
public static class CanvarioTools
{
    private static string ExamplesDir => Path.Combine(AppContext.BaseDirectory, "examples");

    [McpServerTool(Name = "validate_report"), Description("Checks a Canvario report file exactly as the viewer does (shape, fields, data found, draws) and returns OK or the problems in plain words, plus notes about anything drawn plainer than asked (for example an empty chart). Use it after every edit, before telling the person you are done.")]
    public static async Task<string> ValidateReport([Description("Full path of the report .json file.")] string path)
    {
        if (Check(path) is { } refusal) return refusal;
        if (!LooksLikeReport(path)) return NotAReport;
        var r = await RecipeLoader.CheckAsync(path, render: true);
        return Verdict(r);
    }

    [McpServerTool(Name = "render_report_page"), Description("Draws the report and saves it as one self-contained .html page (no script, no other file), so the person can open or send it. outPath must end in .html and sit in the report's folder or the temp folder.")]
    public static async Task<string> RenderReportPage([Description("Full path of the report .json file.")] string path, [Description("Full path of the .html file to write.")] string outPath)
    {
        if (Check(path) is { } refusal) return refusal;
        if (OutPathProblem(path, outPath) is { } bad) return bad;
        if (!LooksLikeReport(path)) return NotAReport;
        var r = await RecipeLoader.LoadAsync(path);
        if (!r.Ok || r.Html is null) return Verdict(r);
        await File.WriteAllTextAsync(outPath, r.Html, new UTF8Encoding(false));
        return $"Saved {Path.GetFullPath(outPath)} ({r.HtmlChars / 1024:N0} KB, drew in {r.DrawMs / 1000.0:0.0} s)." + Notes(r);
    }

    [McpServerTool(Name = "get_instructions"), Description("The rules for writing a Canvario report (shape, query, colouring one bar, what never to do), with the report file named first. Read it before changing a report.")]
    public static string GetInstructions([Description("Full path of the report .json file the person wants changed.")] string path) =>
        AiText.InstructionsFor(Path.GetFullPath(path));

    [McpServerTool(Name = "read_selection"), Description("What the person has selected in the viewer right now (block ids, bars or rows by label, and their note), from the file the viewer keeps beside the report. Returns a message when nothing is selected. Read it before a change that says 'this bar' or 'this chart'.")]
    public static string ReadSelection([Description("Full path of the report .json file.")] string path)
    {
        if (Check(path) is { } refusal) return refusal;
        var file = SelectionFile.PathFor(path);
        return File.Exists(file) ? File.ReadAllText(file) : "Nothing is selected in the viewer for this report. Ask the person what they mean.";
    }

    [McpServerTool(Name = "list_examples"), Description("The example reports that ship with Canvario, one line each (file name and title). Start from one that looks like what the person wants.")]
    public static string ListExamples()
    {
        var sb = new StringBuilder();
        foreach (var file in ExampleLibrary.List(ExamplesDir))
            sb.AppendLine($"{Path.GetFileName(file)}: {TitleOf(file)}");
        return sb.Length == 0 ? "No examples were found next to the server." : sb.ToString().TrimEnd();
    }

    [McpServerTool(Name = "get_example"), Description("The text of one shipped example report, to copy and change. Name it as list_examples shows it (for example 05-bar-by-stage.json).")]
    public static string GetExample([Description("File name from list_examples.")] string name)
    {
        var file = Path.Combine(ExamplesDir, Path.GetFileName(name));   // GetFileName: no folder escapes
        if (!File.Exists(file) || !file.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(file).Equals("sources.json", StringComparison.OrdinalIgnoreCase))
            return $"There is no example called '{name}'. Call list_examples for the names.";
        return File.ReadAllText(file);
    }

    [McpServerTool(Name = "get_schema"), Description("The JSON Schema of a Canvario report, generated from the same code the viewer uses. Use it to check a field name or an allowed value.")]
    public static string GetSchema() => RecipeSchema.Generate();

    // ---- helpers (internal so the tests can reach them) ----

    /// <summary>The folders this server may read reports from: those named in the CANVARIO_MCP_FOLDERS setting (full paths, separated by semicolons). With none set it reads nothing.</summary>
    internal static IReadOnlyList<string> AllowedFolders() =>
        (Environment.GetEnvironmentVariable("CANVARIO_MCP_FOLDERS") ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(f => { try { return Path.GetFullPath(f).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); } catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return ""; } })
            .Where(f => f.Length > 0).ToList();

    internal static string? Check(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "Give the full path of the report file.";
        if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) return "A report file ends in .json.";
        var folders = AllowedFolders();
        if (folders.Count == 0)
            return "canvario-mcp reads no files until the CANVARIO_MCP_FOLDERS setting names the folders it may read (full paths, separated by semicolons), in the MCP settings of your AI app.";
        var full = Path.GetFullPath(path);
        if (!folders.Any(f => full.StartsWith(f + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            return "That file is not under a folder this server may read (CANVARIO_MCP_FOLDERS). Ask the person to add its folder.";
        if (!File.Exists(full)) return $"There is no file at {path}.";
        return null;
    }

    /// <summary>True when the file is a JSON object with a blocks list (or a gallery wrapper holding a recipe). A file that is not a report gets a flat refusal and none of the parser's messages, which can name the file's own properties.</summary>
    internal static bool LooksLikeReport(string path)
    {
        try
        {
            if (new FileInfo(path).Length > RecipeLoader.MaxFileBytes) return true;   // the loader's own size message is safe
            using var doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;
            if (root.TryGetProperty("recipe", out var inner) && inner.ValueKind == JsonValueKind.Object) root = inner;
            return root.TryGetProperty("blocks", out var blocks) && blocks.ValueKind == JsonValueKind.Array;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return false; }
    }

    internal const string NotAReport = "NOT OK. This file does not look like a Canvario report (it has no blocks list).";

    internal static string? OutPathProblem(string reportPath, string outPath)
    {
        if (string.IsNullOrWhiteSpace(outPath) || !outPath.EndsWith(".html", StringComparison.OrdinalIgnoreCase)) return "The output file must end in .html.";
        var folder = Path.GetDirectoryName(Path.GetFullPath(outPath)) ?? "";
        var reportFolder = Path.GetDirectoryName(Path.GetFullPath(reportPath)) ?? "";
        var temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
        bool Inside(string root) => folder.Equals(root, StringComparison.OrdinalIgnoreCase) || folder.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        return Inside(reportFolder) || Inside(temp) ? null : "The page must be saved in the report's folder or the temp folder.";
    }

    internal static string Verdict(LoadResult r)
    {
        if (!r.Ok) return "NOT OK. The viewer would show a red bar:\n" + string.Join("\n", r.Problems.Select(p => "- " + p));
        var sb = new StringBuilder("OK. The viewer would draw it.");
        if (r.Warnings.Count > 0) sb.Append("\nNot used (check the spelling):\n").Append(string.Join("\n", r.Warnings.Select(w => "- " + w)));
        sb.Append(Notes(r));
        return sb.ToString();
    }

    private static string Notes(LoadResult r) =>
        r.Notes is { Count: > 0 } n ? "\nDrawn differently from what the file asked, or empty:\n" + string.Join("\n", n.Select(x => "- " + x)) : "";

    private static string TitleOf(string file)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var root = doc.RootElement;
            if (root.TryGetProperty("recipe", out var inner) && inner.ValueKind == JsonValueKind.Object) root = inner;
            return root.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
        }
        catch (Exception ex) when (ex is JsonException or IOException) { return ""; }
    }
}
