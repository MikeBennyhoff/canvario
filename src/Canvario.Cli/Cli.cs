using System.Text.Json;
using Canvario.Viewer;
using BPS.Canvario;

namespace Canvario.Cli;

/// <summary>canvasctl: check, draw and describe Canvario recipes from a command line, so any AI that can run a command can check its own work.
/// Exit codes: 0 fine, 1 the recipe has problems (or a score is below 100%), 2 wrong usage.
/// INVARIANT: every message is plain words naming the block or field; no stack traces.
/// SEE: docs/decisions/canvario.md.</summary>
public static class Cli
{
    public const string Usage = """
        canvasctl <command>

          validate <recipe.json> [--render] [--json]   Check a recipe. With --render also finds the data and draws it.
          render   <recipe.json> --out <page.html>     Draw a recipe to an HTML file (needs its data: sources.json or a data folder beside it).
          plan     <recipe.json> [--dialect <d>] [--rows <rows.json>]   List the SQL queries the recipe needs, as JSON (any language).
          draw     <recipe.json> --rows <rows.json> [--dialect <d>] [--out <page.html>]   Draw the page from the rows the app fetched. Exit 3 = more queries needed.
          schema   [--out <file>]                      Print the JSON Schema of a recipe (spec v0.1).
          prompts  --root <dir> --out-dir <dir>        Write the full prompt of every scoring task (one <task>.txt each) for a model to answer.
          score    --root <dir> --answers <dir>        Score a model's answers (<task>.json or .txt, a fenced block is fine) and print a table.
          version                                      Print the version.

        <d> is sqlserver (default), postgres, sqlite, duckdb or mysql.
        --root is the folder that holds scoring\ and examples\ (the canvario folder).

        Exit codes: 0 fine, 1 problems found, 2 wrong usage, 3 draw needs more queries (printed as JSON, run them and call draw again).
        """;

    public static async Task<int> Run(string[] args, TextWriter output, TextWriter error)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            (args.Length == 0 ? error : output).WriteLine(Usage);
            return args.Length == 0 ? 2 : 0;
        }

        var rest = args.Skip(1).ToList();
        switch (args[0].ToLowerInvariant())
        {
            case "version":
                output.WriteLine($"canvasctl (Canvario recipe spec v{RecipeSchema.SpecVersion})");
                return 0;
            case "schema":
                return Schema(rest, output, error);
            case "validate":
                return await Validate(rest, output, error);
            case "render":
                return await Render(rest, output, error);
            case "plan":
                return await Plan(rest, output, error, draw: false);
            case "draw":
                return await Plan(rest, output, error, draw: true);
            case "prompts":
                return Prompts(rest, output, error);
            case "score":
                return await Score(rest, output, error);
            default:
                error.WriteLine($"Unknown command '{args[0]}'.{Environment.NewLine}{Usage}");
                return 2;
        }
    }

    private static int Schema(List<string> rest, TextWriter output, TextWriter error)
    {
        var out_ = TakeValue(rest, "--out");
        if (rest.Count > 0) { error.WriteLine($"schema: unexpected '{rest[0]}'."); return 2; }
        var schema = RecipeSchema.Generate();
        if (out_ is null) output.Write(schema);
        else
        {
            File.WriteAllText(out_, schema);
            output.WriteLine($"Wrote {out_}");
        }
        return 0;
    }

    private static async Task<int> Validate(List<string> rest, TextWriter output, TextWriter error)
    {
        var render = TakeFlag(rest, "--render");
        var json = TakeFlag(rest, "--json");
        if (rest.Count != 1) { error.WriteLine("validate: give exactly one recipe file."); return 2; }

        var r = await RecipeLoader.CheckAsync(rest[0], render);
        if (json)
        {
            output.WriteLine(JsonSerializer.Serialize(new { ok = r.Ok, problems = r.Problems, warnings = r.Warnings, notes = r.Notes ?? Array.Empty<string>() },
                new JsonSerializerOptions { WriteIndented = true }));
        }
        else
        {
            if (r.Ok) output.WriteLine(render ? "OK: the recipe is valid and draws." : "OK: the recipe is valid.");
            foreach (var p in r.Problems) output.WriteLine("PROBLEM: " + p);
            foreach (var w in r.Warnings) output.WriteLine("WARNING (ignored by the renderer, check the spelling): " + w);
            foreach (var n in r.Notes ?? []) output.WriteLine("NOTE (drawn plainer than asked): " + n);
        }
        return r.Ok ? 0 : 1;
    }

    private static async Task<int> Render(List<string> rest, TextWriter output, TextWriter error)
    {
        var out_ = TakeValue(rest, "--out");
        if (rest.Count != 1 || out_ is null) { error.WriteLine("render: give one recipe file and --out <page.html>."); return 2; }

        var r = await RecipeLoader.LoadAsync(rest[0]);
        foreach (var p in r.Problems) output.WriteLine("PROBLEM: " + p);
        foreach (var w in r.Warnings) output.WriteLine("WARNING (ignored by the renderer, check the spelling): " + w);
        foreach (var n in r.Notes ?? []) output.WriteLine("NOTE (drawn plainer than asked): " + n);
        if (!r.Ok) return 1;
        File.WriteAllText(out_, r.Html!);
        output.WriteLine($"Wrote {out_} ({r.Html!.Length:N0} characters).");
        return 0;
    }

    private static bool TryDialect(string? name, out CanvasSqlDialect dialect)
    {
        dialect = CanvasSqlDialect.SqlServer;
        if (name is null) return true;
        var map = new Dictionary<string, CanvasSqlDialect>(StringComparer.OrdinalIgnoreCase)
        {
            ["sqlserver"] = CanvasSqlDialect.SqlServer, ["postgres"] = CanvasSqlDialect.Postgres, ["sqlite"] = CanvasSqlDialect.Sqlite,
            ["duckdb"] = CanvasSqlDialect.DuckDb, ["mysql"] = CanvasSqlDialect.MySql,
        };
        return map.TryGetValue(name, out dialect);
    }

    private static string QueriesJson(PlanResult r, bool includeNotes) => JsonSerializer.Serialize(new
    {
        complete = r.Complete,
        queries = r.Missing.Select(q => new { id = q.Id, sql = q.Sql }),
        warnings = r.Warnings,
        notes = includeNotes ? r.Notes : null,
    }, new JsonSerializerOptions { WriteIndented = true, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });

    /// <summary>plan and draw share one path: run the renderer with the rows given (none for plan). plan prints the queries still missing; draw prints the page, or the missing queries (exit 3).</summary>
    private static async Task<int> Plan(List<string> rest, TextWriter output, TextWriter error, bool draw)
    {
        var cmd = draw ? "draw" : "plan";
        var dialectName = TakeValue(rest, "--dialect");
        var rowsPath = TakeValue(rest, "--rows");
        var out_ = TakeValue(rest, "--out");
        if (rest.Count != 1 || (draw && rowsPath is null) || (!draw && out_ is not null))
        {
            error.WriteLine(draw ? "draw: give one recipe file and --rows <rows.json> (and optionally --dialect, --out)." : "plan: give one recipe file (and optionally --dialect, --rows).");
            return 2;
        }
        if (!TryDialect(dialectName, out var dialect)) { error.WriteLine($"{cmd}: unknown dialect '{dialectName}'. Use sqlserver, postgres, sqlite, duckdb or mysql."); return 2; }

        Dictionary<string, List<Dictionary<string, object?>>>? rows = null;
        if (rowsPath is not null)
        {
            var (r, problem) = RecipePlanner.ReadRows(rowsPath);
            if (r is null) { error.WriteLine($"{cmd}: {problem}"); return 2; }
            rows = r;
        }

        var result = await RecipePlanner.RunAsync(rest[0], dialect, rows);
        if (!result.Ok)
        {
            foreach (var p in result.Problems) error.WriteLine("PROBLEM: " + p);
            return 1;
        }
        if (!draw || !result.Complete)
        {
            output.WriteLine(QueriesJson(result, includeNotes: false));
            // plan always succeeds with a list; draw that is not finished tells the caller to fetch more.
            return draw ? 3 : 0;
        }
        foreach (var w in result.Warnings) error.WriteLine("WARNING (ignored by the renderer, check the spelling): " + w);
        foreach (var n in result.Notes) error.WriteLine("NOTE (drawn plainer than asked): " + n);
        if (out_ is null) output.Write(result.Html);
        else
        {
            File.WriteAllText(out_, result.Html!);
            output.WriteLine($"Wrote {out_} ({result.Html!.Length:N0} characters).");
        }
        return 0;
    }

    private static int Prompts(List<string> rest, TextWriter output, TextWriter error)
    {
        var root = TakeValue(rest, "--root");
        var outDir = TakeValue(rest, "--out-dir");
        if (root is null || outDir is null || rest.Count > 0) { error.WriteLine("prompts: give --root <dir> and --out-dir <dir>."); return 2; }
        try
        {
            Directory.CreateDirectory(outDir);
            var tasks = Scoring.LoadTasks(root);
            foreach (var t in tasks) File.WriteAllText(Path.Combine(outDir, t.Id + ".txt"), Scoring.Prompt(root, t));
            output.WriteLine($"Wrote {tasks.Count} prompts to {outDir}");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException)
        {
            error.WriteLine("prompts: " + ex.Message);
            return 2;
        }
    }

    private static async Task<int> Score(List<string> rest, TextWriter output, TextWriter error)
    {
        var root = TakeValue(rest, "--root");
        var answers = TakeValue(rest, "--answers");
        if (root is null || answers is null || rest.Count > 0) { error.WriteLine("score: give --root <dir> and --answers <dir>."); return 2; }
        if (!Directory.Exists(answers)) { error.WriteLine($"score: no answers folder at {answers}."); return 2; }
        try
        {
            var scores = await Scoring.ScoreAsync(root, answers);
            output.Write(Scoring.Table(scores));
            return scores.All(s => s.TaskOk) ? 0 : 1;
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException)
        {
            error.WriteLine("score: " + ex.Message);
            return 2;
        }
    }

    private static bool TakeFlag(List<string> rest, string flag)
    {
        var i = rest.FindIndex(a => a.Equals(flag, StringComparison.OrdinalIgnoreCase));
        if (i < 0) return false;
        rest.RemoveAt(i);
        return true;
    }

    private static string? TakeValue(List<string> rest, string flag)
    {
        var i = rest.FindIndex(a => a.Equals(flag, StringComparison.OrdinalIgnoreCase));
        if (i < 0 || i + 1 >= rest.Count) return null;
        var v = rest[i + 1];
        rest.RemoveRange(i, 2);
        return v;
    }
}
