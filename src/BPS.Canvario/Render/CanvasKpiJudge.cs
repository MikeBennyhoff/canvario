namespace BPS.Canvario;

/// <summary>Thresholds on a flat, single-measure Kpi tile: drawn OK / Watch / Bad against a rule a person set ("Net margin floor").
/// The host supplies a judge for the length of one render (ambient scope, like <see cref="CanvasRenderNotes"/>); with none, a note says the rule was not applied.
/// INVARIANT: display only, the number is never changed. WHY: rules live in the host's business context, which this dependency-free library cannot read.
/// SEE: <see cref="CanvasLeafFormat.ThresholdRule"/>, docs/decisions/canvas-library.md</summary>
public static class CanvasKpiJudge
{
    /// <summary>Status (ok / watch / bad) and the limits text for one value, or null when the rule is unknown.</summary>
    public delegate (string Status, string Text)? Judge(string rule, double value);

    private static readonly AsyncLocal<Judge?> Current = new();

    public static IDisposable Begin(Judge judge)
    {
        var previous = Current.Value;
        Current.Value = judge;
        return new Scope(previous);
    }

    internal static (string Status, string Text)? Apply(string blockId, string? rule, double? value)
    {
        if (string.IsNullOrWhiteSpace(rule)) return null;
        if (value is null)
        {
            CanvasRenderNotes.Fallback(blockId, "threshold", "none", "the tile has no single value to judge");
            return null;
        }
        if (Current.Value is not { } judge)
        {
            CanvasRenderNotes.Fallback(blockId, "threshold", "none", "no threshold rules were supplied to this render");
            return null;
        }
        var r = judge(rule.Trim(), value.Value);
        if (r is null) CanvasRenderNotes.Fallback(blockId, "threshold", "none", $"no threshold rule '{rule}' is recorded for this client");
        return r;
    }

    private sealed class Scope(Judge? previous) : IDisposable
    {
        public void Dispose() => Current.Value = previous;
    }
}
