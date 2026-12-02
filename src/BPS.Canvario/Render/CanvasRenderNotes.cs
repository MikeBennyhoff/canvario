namespace BPS.Canvario;

/// <summary>One thing a render did NOT do the way the recipe asked: a presentation mode (<see cref="CanvasLeafQuery.RenderAs"/>)
/// that fell back to the plain drawing, with the reason.
/// WHY: heat cells quietly became ordinary bars on real invoice data (credit memos make values negative) and nothing said so.</summary>
public sealed record CanvasBlockNote(string BlockId, string Requested, string Applied, string Reason);

/// <summary>Collects <see cref="CanvasBlockNote"/>s during one render, without changing any
/// drawing code's signature or any drawn output: a presentation fallback calls
/// <see cref="Fallback"/>; when no collector is active (a plain render, a unit test) the call
/// does nothing, so the rendered HTML is byte-identical either way. Metadata only: it adds
/// no page weight and no query.</summary>
public static class CanvasRenderNotes
{
    private static readonly AsyncLocal<List<CanvasBlockNote>?> Current = new();

    /// <summary>Starts collecting; dispose to stop. The list fills as the page renders.</summary>
    public static IDisposable Begin(out List<CanvasBlockNote> notes)
    {
        var list = new List<CanvasBlockNote>();
        notes = list;
        var previous = Current.Value;
        Current.Value = list;
        return new Scope(previous);
    }

    internal static void Fallback(string blockId, string requested, string applied, string reason) =>
        Current.Value?.Add(new CanvasBlockNote(blockId, requested, applied, reason));

    private sealed class Scope(List<CanvasBlockNote>? previous) : IDisposable
    {
        public void Dispose() => Current.Value = previous;
    }
}
