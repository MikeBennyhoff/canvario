using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Canvario.Sources.Csv;
using BPS.Canvario;

namespace Canvario.Viewer;

/// <summary>What happened when a recipe file was loaded: a drawn page, or plain-words problems an AI or a person can act on.</summary>
public sealed record LoadResult(bool Ok, string Hash, string? Title, string? Html, IReadOnlyList<string> Problems, IReadOnlyList<string> Warnings, IReadOnlyList<string>? Notes = null, string? Text = null, long DrawMs = 0, int HtmlChars = 0)
{
    public static LoadResult Fail(string hash, params string[] problems) => new(false, hash, null, null, problems, Array.Empty<string>());
}

/// <summary>Reads a recipe file, checks it, finds its data, draws it. A bad file never throws: every failure is a plain problem message.
/// INVARIANT: the file is untrusted: size-capped, parsed as data, data stays beside it, the render has a time limit.
/// WHY accepts a wrapper: gallery files wrap the recipe as {name, category, blurb, recipe}; a bare recipe works too.
/// SEE: docs/decisions/canvario.md.</summary>
public static class RecipeLoader
{
    public const long MaxFileBytes = 2 * 1024 * 1024;
    public const int MaxHtmlChars = 1_500_000;
    public static readonly TimeSpan RenderTimeout = TimeSpan.FromSeconds(30);

    private static readonly JsonSerializerOptions Opts = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>The fingerprint of a file's text: what the banner rules, the history and a safe revert compare.</summary>
    public static string HashOf(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>Check the file AND draw it (what the viewer does).</summary>
    public static Task<LoadResult> LoadAsync(string path, TimeSpan? timeout = null, CancellationToken ct = default)
        => CheckAsync(path, render: true, timeout, ct);

    /// <summary>The check on its own (render: false): shape, structure and unknown fields only, with no data needed. render: true also finds the data and draws the page.</summary>
    public static async Task<LoadResult> CheckAsync(string path, bool render, TimeSpan? timeout = null, CancellationToken ct = default, string? dataFolder = null)
    {
        string text;
        try { text = await ReadAsync(path, ct).ConfigureAwait(false); }
        catch (FileTooLargeException) { return LoadResult.Fail("", $"The file is larger than {MaxFileBytes / 1024 / 1024} MB, which is too big to be a report recipe."); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { return LoadResult.Fail("", $"The file cannot be read: {ex.Message}"); }

        // Text carries exactly what was read, so history can keep it (a bad version too) without reading the file a second time.
        return (await CheckTextAsync(path, text, render, timeout, ct, dataFolder).ConfigureAwait(false)) with { Text = text };
    }

    /// <summary>A recipe text read, parsed and structure-checked, with no data needed. Ok means <see cref="Recipe"/> is set.</summary>
    public sealed record ParsedRecipe(bool Ok, string Hash, CanvasRecipe? Recipe, IReadOnlyList<string> Problems, IReadOnlyList<string> Warnings);

    /// <summary>Reads a recipe file and checks its shape (what plan and draw start from). A bad file never throws: every failure is a plain problem.</summary>
    public static async Task<ParsedRecipe> ParseFileAsync(string path, CancellationToken ct = default)
    {
        try { return ParseText(await ReadAsync(path, ct).ConfigureAwait(false)); }
        catch (FileTooLargeException) { return Failed("", $"The file is larger than {MaxFileBytes / 1024 / 1024} MB, which is too big to be a report recipe."); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Failed("", $"The file cannot be read: {ex.Message}"); }
    }

    private static ParsedRecipe Failed(string hash, string problem) => new(false, hash, null, [problem], Array.Empty<string>());

    public static ParsedRecipe ParseText(string text)
    {
        var hash = HashOf(text);

        string recipeJson;
        try
        {
            using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return Failed(hash, "The file must hold one JSON object (a recipe, or {\"recipe\": {...}}).");
            var element = doc.RootElement.TryGetProperty("recipe", out var inner) && inner.ValueKind == JsonValueKind.Object ? inner : doc.RootElement;
            recipeJson = JsonSerializer.Serialize(element); // clean JSON: the comments and trailing commas tolerated above are gone
        }
        catch (JsonException ex) { return Failed(hash, $"The file is not valid JSON: {ex.Message}"); }

        CanvasRecipe? recipe;
        try { recipe = JsonSerializer.Deserialize<CanvasRecipe>(recipeJson, Opts); }
        catch (JsonException ex) { return Failed(hash, $"The recipe has a wrong shape: {ex.Message}"); }
        if (recipe is null) return Failed(hash, "The file holds no recipe.");
        if (recipe.Blocks is null || recipe.Blocks.Count == 0) return Failed(hash, "The recipe needs a \"blocks\" list with at least one block.");
        if (string.IsNullOrWhiteSpace(recipe.WarehouseId)) return Failed(hash, "The recipe needs a \"warehouseId\" naming its data source.");

        if (CanvasRecipeValidator.ValidateStructure(recipe.Blocks) is { } structureError)
            return Failed(hash, structureError);

        var warnings = CanvasRecipeLint.UnknownFields(recipeJson).Select(f => $"{f.Path}: {f.Message}").ToList();
        return new ParsedRecipe(true, hash, recipe, Array.Empty<string>(), warnings);
    }

    internal static async Task<LoadResult> CheckTextAsync(string path, string text, bool render, TimeSpan? timeout, CancellationToken ct, string? dataFolder)
    {
        var parsed = ParseText(text);
        if (!parsed.Ok) return LoadResult.Fail(parsed.Hash, parsed.Problems.ToArray());
        var hash = parsed.Hash;
        var recipe = parsed.Recipe!;
        var warnings = parsed.Warnings;

        if (!render) return new LoadResult(true, hash, recipe.Title, null, Array.Empty<string>(), warnings);

        // dataFolder lets a caller that already knows where the CSVs are (the scoring run) skip the mapping file.
        var (folder, problem) = dataFolder is not null
            ? (Directory.Exists(dataFolder) ? dataFolder : null, $"The data folder '{dataFolder}' does not exist.")
            : SourceMapping.Resolve(path, recipe.WarehouseId);
        if (folder is null) return LoadResult.Fail(hash, problem ?? "The data source could not be found.");

        try
        {
            var db = CsvSource.Open(folder);
            // The database is closed when the draw ends, even a draw that was given up on after the time limit.
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var (html, blockNotes) = await RenderWithTimeoutAsync(recipe, CsvSource.RunnerFor(db), timeout ?? RenderTimeout, ct, db.Dispose).ConfigureAwait(false);
            if (html.Length > MaxHtmlChars)
                return LoadResult.Fail(hash, "The drawn page is too large to show; reduce the number of rows or blocks.");
            var notes = blockNotes.Select(n => $"block '{n.BlockId}': asked for {n.Requested} but drew {n.Applied}: {n.Reason}").ToList();
            return new LoadResult(true, hash, recipe.Title, html, Array.Empty<string>(), warnings, notes, null, clock.ElapsedMilliseconds, html.Length);
        }
        catch (TimeoutException)
        {
            return LoadResult.Fail(hash, "Drawing the report took too long and was given up on.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return LoadResult.Fail(hash, $"The report could not be drawn: {ex.Message}");
        }
    }

    /// <summary>Draws on a worker thread and gives up after <paramref name="timeout"/> (throws TimeoutException). A query that ignores the cancel signal cannot be killed,
    /// so the abandoned draw finishes on its own in the background; <paramref name="whenFinished"/> runs once it has, so its database is closed then and not before.</summary>
    internal static async Task<(string Html, IReadOnlyList<CanvasBlockNote> Notes)> RenderWithTimeoutAsync(
        CanvasRecipe recipe, CanvasRecipeRenderer.QueryRunner runner, TimeSpan timeout, CancellationToken ct, Action? whenFinished = null, CanvasSqlDialect dialect = CanvasSqlDialect.SqlServer)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var render = Task.Run(() => CanvasRecipeRenderer.RenderWithNotesAsync(recipe, runner, cts.Token, dialect), CancellationToken.None);
        var first = await Task.WhenAny(render, Task.Delay(timeout, ct)).ConfigureAwait(false);
        if (first == render)
        {
            whenFinished?.Invoke();
            return await render.ConfigureAwait(false);
        }
        cts.Cancel();
        ct.ThrowIfCancellationRequested();
        _ = render.ContinueWith(t => { _ = t.Exception; whenFinished?.Invoke(); }, TaskScheduler.Default);
        throw new TimeoutException("The draw took longer than the time limit.");
    }

    private sealed class FileTooLargeException : Exception;

    /// <summary>Reads the whole file, tolerating an editor that is still writing or has it locked for a moment.</summary>
    private static async Task<string> ReadAsync(string path, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (fs.Length > MaxFileBytes) throw new FileTooLargeException();
                using var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                return await reader.ReadToEndAsync(ct).ConfigureAwait(false);
            }
            catch (IOException) when (attempt < 5 && File.Exists(path))
            {
                await Task.Delay(100, ct).ConfigureAwait(false);
            }
        }
    }
}
