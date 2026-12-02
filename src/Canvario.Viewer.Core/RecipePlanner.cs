using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BPS.Canvario;

namespace Canvario.Viewer;

/// <summary>One SQL query a recipe needs, with a stable id (a hash of the SQL text) that the app uses as the key of its rows.</summary>
public sealed record PlannedQuery(string Id, string Sql);

/// <summary>The outcome of one plan or draw round: the queries still missing, or the finished page.</summary>
public sealed record PlanResult(
    bool Ok, string Hash, IReadOnlyList<string> Problems, IReadOnlyList<string> Warnings, IReadOnlyList<string> Notes,
    IReadOnlyList<PlannedQuery> Missing, string? Html)
{
    /// <summary>True when every query the renderer asked for had rows, so <see cref="Html"/> is the finished page.</summary>
    public bool Complete => Ok && Missing.Count == 0 && Html is not null;

    public static PlanResult Fail(string hash, IReadOnlyList<string> problems, IReadOnlyList<string> warnings)
        => new(false, hash, problems, warnings, Array.Empty<string>(), Array.Empty<PlannedQuery>(), null);
}

/// <summary>Any-language embedding in two commands: <c>plan</c> lists the SQL a recipe needs, the app runs it on its own database, <c>draw</c> turns the rows into the page.
/// The renderer is the same one the library uses, so the page is byte-identical to the in-process page (proven in PlanDrawTests).
/// INVARIANT: no connection and no database in here; rows come in as JSON, keyed by the query id. A query the renderer asks for that has no rows yet is reported, never guessed.
/// WHY rounds: a block may ask for a second query after it has seen the first one's rows (a card's trend). The first plan lists what is asked with no rows; draw with those rows reports the next batch (exit 3) until it is complete.
/// SEE: docs/decisions/canvario.md.</summary>
public static class RecipePlanner
{
    /// <summary>The largest rows file read. A recipe's queries return a few hundred rows each; this is far above that.</summary>
    public const long MaxRowsBytes = 50L * 1024 * 1024;

    /// <summary>The id of a query: the first 12 hex digits of the SHA-256 of its text. The same text always has the same id, in every round.</summary>
    public static string IdOf(string sql) => "q" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sql)))[..12].ToLowerInvariant();

    /// <summary>Runs the renderer with the rows given (none for plan). Queries without rows come back in <see cref="PlanResult.Missing"/> in the order they were first asked.</summary>
    public static async Task<PlanResult> RunAsync(
        string recipePath, CanvasSqlDialect dialect, IReadOnlyDictionary<string, List<Dictionary<string, object?>>>? rowsById, CancellationToken ct = default)
    {
        var parsed = await RecipeLoader.ParseFileAsync(recipePath, ct).ConfigureAwait(false);
        if (!parsed.Ok) return PlanResult.Fail(parsed.Hash, parsed.Problems, parsed.Warnings);
        return await RunAsync(parsed, dialect, rowsById, ct).ConfigureAwait(false);
    }

    public static async Task<PlanResult> RunAsync(
        RecipeLoader.ParsedRecipe parsed, CanvasSqlDialect dialect, IReadOnlyDictionary<string, List<Dictionary<string, object?>>>? rowsById, CancellationToken ct = default)
    {
        var missing = new List<PlannedQuery>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var gate = new object();

        CanvasRecipeRenderer.QueryRunner runner = (sql, _) =>
        {
            var id = IdOf(sql);
            if (rowsById is not null && rowsById.TryGetValue(id, out var rows)) return Task.FromResult(rows);
            lock (gate) { if (seen.Add(id)) missing.Add(new PlannedQuery(id, sql)); }
            return Task.FromResult(new List<Dictionary<string, object?>>());
        };

        try
        {
            var (html, blockNotes) = await RecipeLoader.RenderWithTimeoutAsync(parsed.Recipe!, runner, RecipeLoader.RenderTimeout, ct, null, dialect).ConfigureAwait(false);
            var notes = blockNotes.Select(n => $"block '{n.BlockId}': asked for {n.Requested} but drew {n.Applied}: {n.Reason}").ToList();
            // A page drawn while rows were still missing is a guess; only the list of missing queries is real.
            if (missing.Count > 0) return new PlanResult(true, parsed.Hash, Array.Empty<string>(), parsed.Warnings, Array.Empty<string>(), missing, null);
            if (html.Length > RecipeLoader.MaxHtmlChars)
                return PlanResult.Fail(parsed.Hash, ["The drawn page is too large to show; reduce the number of rows or blocks."], parsed.Warnings);
            return new PlanResult(true, parsed.Hash, Array.Empty<string>(), parsed.Warnings, notes, Array.Empty<PlannedQuery>(), html);
        }
        catch (TimeoutException)
        {
            return PlanResult.Fail(parsed.Hash, ["Drawing the report took too long and was given up on."], parsed.Warnings);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Empty stand-in rows can make a block fail only because its real rows are not here yet: then the list so far is the answer.
            if (missing.Count > 0) return new PlanResult(true, parsed.Hash, Array.Empty<string>(), parsed.Warnings, Array.Empty<string>(), missing, null);
            return PlanResult.Fail(parsed.Hash, [$"The report could not be drawn: {ex.Message}"], parsed.Warnings);
        }
    }

    /// <summary>Reads a rows file: one JSON object, query id -> array of row objects (a cell is text, a number, true/false or null). Problems are plain words.</summary>
    public static (Dictionary<string, List<Dictionary<string, object?>>>? Rows, string? Problem) ReadRows(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return (null, $"The rows file '{path}' does not exist.");
            if (info.Length > MaxRowsBytes) return (null, $"The rows file is larger than {MaxRowsBytes / 1024 / 1024} MB.");
            using var doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { AllowTrailingCommas = true });
            return ParseRows(doc.RootElement);
        }
        catch (JsonException ex) { return (null, $"The rows file is not valid JSON: {ex.Message}"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return (null, $"The rows file cannot be read: {ex.Message}"); }
    }

    public static (Dictionary<string, List<Dictionary<string, object?>>>? Rows, string? Problem) ParseRows(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            return (null, "The rows file must be one JSON object: query id -> array of rows (see 'canvasctl plan').");
        var all = new Dictionary<string, List<Dictionary<string, object?>>>(StringComparer.Ordinal);
        foreach (var q in root.EnumerateObject())
        {
            if (q.Value.ValueKind != JsonValueKind.Array)
                return (null, $"Rows for query '{q.Name}' must be an array of row objects.");
            var rows = new List<Dictionary<string, object?>>();
            foreach (var r in q.Value.EnumerateArray())
            {
                if (r.ValueKind != JsonValueKind.Object)
                    return (null, $"Query '{q.Name}' has a row that is not an object.");
                var row = new Dictionary<string, object?>();
                foreach (var c in r.EnumerateObject())
                {
                    switch (c.Value.ValueKind)
                    {
                        case JsonValueKind.String: row[c.Name] = c.Value.GetString(); break;
                        case JsonValueKind.Number: row[c.Name] = c.Value.TryGetInt64(out var l) ? l : c.Value.GetDouble(); break;
                        case JsonValueKind.True: row[c.Name] = "true"; break;
                        case JsonValueKind.False: row[c.Name] = "false"; break;
                        case JsonValueKind.Null: row[c.Name] = null; break;
                        default: return (null, $"Query '{q.Name}', column '{c.Name}': a cell must be text, a number, true/false or null.");
                    }
                }
                rows.Add(row);
            }
            all[q.Name] = rows;
        }
        return (all, null);
    }
}
