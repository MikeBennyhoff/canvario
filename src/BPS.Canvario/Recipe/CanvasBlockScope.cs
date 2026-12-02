namespace BPS.Canvario;

/// <summary>Tells a query function which block of the recipe is being drawn, for a host that fills some blocks from another source (for example an answer it already holds).
/// INVARIANT: set only around one block's own queries and restored afterwards; nothing in the library reads it, so a host that never looks at it behaves exactly as before.
/// WHY ambient (AsyncLocal) and not an extra argument: the query function's shape is the library's one public seam and stays the same.
/// SEE: docs/decisions/canvas-library.md</summary>
public static class CanvasBlockScope
{
    private static readonly AsyncLocal<string?> Block = new();

    /// <summary>The id of the block being drawn, or null outside a block.</summary>
    public static string? Current => Block.Value;

    internal static IDisposable Begin(string blockId)
    {
        var previous = Block.Value;
        Block.Value = blockId;
        return new Restore(previous);
    }

    private sealed class Restore(string? previous) : IDisposable
    {
        public void Dispose() => Block.Value = previous;
    }
}
