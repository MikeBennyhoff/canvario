using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Canvario.Viewer;
using BPS.Canvario;

namespace Canvario.Cli;

/// <summary>One scoring task: what to ask, and what a good answer must contain.</summary>
public sealed record ScoringTask(string Id, string Kind, string Prompt, string? Start, JsonElement Checks);

/// <summary>How one answer did: it exists, the check accepts it, it draws, and it meets the task's own checks.</summary>
public sealed record TaskScore(string Id, bool Answered, bool Validates, bool Draws, bool TaskOk, IReadOnlyList<string> Failures);

/// <summary>Scores AI answers against the tasks in scoring\tasks. Level 1: the check accepts the recipe. Level 2: it draws against the example data. Level 3: it meets the task's checks.
/// INVARIANT: the checks read the recipe, never the model; a fixed task set and fixed data make two runs comparable.
/// SEE: docs/scoring.md.</summary>
public static class Scoring
{
    private static readonly JsonSerializerOptions RecipeOpts = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

    public static IReadOnlyList<ScoringTask> LoadTasks(string root)
    {
        var dir = Path.Combine(root, "scoring", "tasks");
        if (!Directory.Exists(dir)) throw new DirectoryNotFoundException($"No tasks folder at {dir}.");
        var list = new List<ScoringTask>();
        foreach (var f in Directory.GetFiles(dir, "*.json").OrderBy(x => x, StringComparer.Ordinal))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(f));
            var r = doc.RootElement;
            list.Add(new ScoringTask(
                r.GetProperty("id").GetString()!,
                r.TryGetProperty("kind", out var k) ? k.GetString() ?? "new" : "new",
                r.GetProperty("prompt").GetString()!,
                r.TryGetProperty("start", out var s) ? s.GetString() : null,
                r.TryGetProperty("checks", out var c) ? c.Clone() : JsonDocument.Parse("{}").RootElement.Clone()));
        }
        return list;
    }

    /// <summary>Takes the recipe JSON out of a model's reply: a fenced block if there is one, else the outermost braces.</summary>
    public static string ExtractJson(string reply)
    {
        var text = reply.Trim();
        var fence = text.IndexOf("```", StringComparison.Ordinal);
        if (fence >= 0)
        {
            var start = text.IndexOf('\n', fence);
            var end = start < 0 ? -1 : text.IndexOf("```", start, StringComparison.Ordinal);
            if (start >= 0 && end > start) text = text[(start + 1)..end].Trim();
        }
        var open = text.IndexOf('{');
        var close = text.LastIndexOf('}');
        return open >= 0 && close > open ? text[open..(close + 1)] : text;
    }

    public static async Task<IReadOnlyList<TaskScore>> ScoreAsync(string root, string answersDir)
    {
        var dataFolder = Path.Combine(root, "examples", "data");
        var tasks = LoadTasks(root);
        var scores = new List<TaskScore>();
        var work = Path.Combine(Path.GetTempPath(), "canvario-score-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            foreach (var t in tasks)
            {
                var answerFile = FindAnswer(answersDir, t.Id);
                if (answerFile is null) { scores.Add(new TaskScore(t.Id, false, false, false, false, ["no answer file"])); continue; }

                var json = ExtractJson(File.ReadAllText(answerFile));
                var file = Path.Combine(work, t.Id + ".json");
                File.WriteAllText(file, json);

                var shape = await RecipeLoader.CheckAsync(file, render: false);
                if (!shape.Ok) { scores.Add(new TaskScore(t.Id, true, false, false, false, shape.Problems.Select(p => "check: " + p).ToList())); continue; }

                var drawn = await RecipeLoader.CheckAsync(file, render: true, dataFolder: dataFolder);
                if (!drawn.Ok) { scores.Add(new TaskScore(t.Id, true, true, false, false, drawn.Problems.Select(p => "draw: " + p).ToList())); continue; }

                var recipe = ParseRecipe(json);
                var start = t.Start is null ? null : ParseRecipe(File.ReadAllText(Path.Combine(root, t.Start)));
                var failures = TaskChecks.Run(recipe, start, t.Checks);
                scores.Add(new TaskScore(t.Id, true, true, true, failures.Count == 0, failures));
            }
        }
        finally { try { Directory.Delete(work, true); } catch { /* best effort */ } }
        return scores;
    }

    /// <summary>Reads recipe JSON the way the loader does: comments and trailing commas allowed, a {"recipe": ...} wrapper unwrapped.</summary>
    private static CanvasRecipe ParseRecipe(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var element = doc.RootElement.TryGetProperty("recipe", out var inner) && inner.ValueKind == JsonValueKind.Object ? inner : doc.RootElement;
        return JsonSerializer.Deserialize<CanvasRecipe>(JsonSerializer.Serialize(element), RecipeOpts)!;
    }

    private static string? FindAnswer(string dir, string id)
    {
        foreach (var ext in new[] { ".json", ".txt", ".md" })
        {
            var p = Path.Combine(dir, id + ext);
            if (File.Exists(p)) return p;
        }
        return null;
    }

    public static string Table(IReadOnlyList<TaskScore> scores)
    {
        var sb = new StringBuilder();
        sb.AppendLine("| Task | Checks | Draws | Task met | Why not |");
        sb.AppendLine("|---|---|---|---|---|");
        foreach (var s in scores)
            sb.AppendLine($"| {s.Id} | {Mark(s.Validates)} | {Mark(s.Draws)} | {Mark(s.TaskOk)} | {(s.Failures.Count == 0 ? "" : string.Join("; ", s.Failures).Replace("|", "/").Replace("\n", " "))} |");
        sb.AppendLine();
        sb.AppendLine(Summary(scores));
        return sb.ToString();
    }

    public static string Summary(IReadOnlyList<TaskScore> scores)
    {
        int n = scores.Count;
        string Pct(int k) => n == 0 ? "0%" : $"{100.0 * k / n:0}%";
        return $"{n} tasks: checks {Pct(scores.Count(s => s.Validates))}, draws {Pct(scores.Count(s => s.Draws))}, task met {Pct(scores.Count(s => s.TaskOk))}, answered {Pct(scores.Count(s => s.Answered))}.";
    }

    private static string Mark(bool b) => b ? "yes" : "no";

    /// <summary>The full prompt to give a model for one task: the guide, a description of the data, the starting recipe (edit tasks) and the task.</summary>
    public static string Prompt(string root, ScoringTask task)
    {
        var guidePath = Path.Combine(root, "scoring", "prompt-guide.md");
        var sb = new StringBuilder();
        sb.AppendLine(File.Exists(guidePath) ? File.ReadAllText(guidePath).Trim() : "(no guide found)");
        sb.AppendLine();
        sb.AppendLine("## The data");
        sb.AppendLine(DescribeData(Path.Combine(root, "examples", "data")));
        if (task.Start is not null)
        {
            sb.AppendLine("## The recipe to change");
            sb.AppendLine("```json");
            sb.AppendLine(File.ReadAllText(Path.Combine(root, task.Start)).Trim());
            sb.AppendLine("```");
            sb.AppendLine();
        }
        sb.AppendLine("## Your task");
        sb.AppendLine(task.Prompt);
        sb.AppendLine();
        sb.AppendLine("Reply with ONLY the complete recipe as one JSON object. No explanation, no markdown.");
        return sb.ToString();
    }

    private static string DescribeData(string dataFolder)
    {
        var sb = new StringBuilder();
        sb.AppendLine("`warehouseId` is `sample-data`. Tables (schema.table: columns), with three sample rows each:");
        foreach (var schemaDir in Directory.GetDirectories(dataFolder).OrderBy(x => x, StringComparer.Ordinal))
            foreach (var csv in Directory.GetFiles(schemaDir, "*.csv").OrderBy(x => x, StringComparer.Ordinal))
            {
                var lines = File.ReadLines(csv).Take(4).ToList();
                sb.AppendLine($"- `{Path.GetFileName(schemaDir)}.{Path.GetFileNameWithoutExtension(csv)}`: {lines.FirstOrDefault()}");
                foreach (var l in lines.Skip(1)) sb.AppendLine($"    {l}");
            }
        return sb.ToString();
    }
}
