namespace Canvario.Viewer;

/// <summary>The one-word state shown in the toolbar chip. It only reads what the viewer already knows (a file is open, problems listed, a new version waiting); it decides nothing.</summary>
public enum ChipKind { NoReport, UpToDate, NewVersion, Problems }

public sealed record ChipState(ChipKind Kind, string Text)
{
    /// <summary>Problems win over a waiting version, because a bad file never has a version to load.</summary>
    public static ChipState For(bool fileOpen, bool showingProblems, int problemCount, bool newVersionWaiting) =>
        !fileOpen ? new(ChipKind.NoReport, "No report open")
        : showingProblems ? new(ChipKind.Problems, $"Problems ({Math.Max(1, problemCount)})")
        : newVersionWaiting ? new(ChipKind.NewVersion, "New version waiting")
        : new(ChipKind.UpToDate, "Up to date");
}
