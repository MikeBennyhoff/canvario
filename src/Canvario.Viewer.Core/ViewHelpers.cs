namespace Canvario.Viewer;

/// <summary>Zoom steps for View > Zoom in / out / actual size. Pure.</summary>
public static class ZoomSteps
{
    public static readonly IReadOnlyList<double> All = [0.5, 0.67, 0.8, 0.9, 1.0, 1.1, 1.25, 1.5, 1.75, 2.0, 3.0];

    /// <summary>The next step in the direction asked; stays at the end of the range. A zoom that is not on a step (a browser zoom) snaps to the nearest step first.</summary>
    public static double Next(double current, int direction)
    {
        var nearest = 0;
        for (var i = 1; i < All.Count; i++)
            if (Math.Abs(All[i] - current) < Math.Abs(All[nearest] - current)) nearest = i;
        var index = Math.Clamp(nearest + Math.Sign(direction), 0, All.Count - 1);
        return All[index];
    }
}

/// <summary>How a PDF is laid out: portrait or landscape, and a scale. Remembered between runs; the command-line --pdf always uses the default so scripts give the same file every time.</summary>
public sealed record PrintLayout(bool Landscape = false, int ScalePercent = 100)
{
    public static readonly IReadOnlyList<int> Scales = [100, 90, 75, 50];

    public static PrintLayout Default { get; } = new();

    /// <summary>A scale that is not one of the offered ones becomes 100, so a damaged settings file cannot make an unreadable PDF.</summary>
    public static PrintLayout From(bool landscape, int scalePercent) => new(landscape, Scales.Contains(scalePercent) ? scalePercent : 100);

    public double ScaleFactor => ScalePercent / 100.0;
}

/// <summary>The widths offered for Save as PNG; 0 means the window's own width.</summary>
public static class PngWidths
{
    public static readonly IReadOnlyList<int> All = [0, 800, 1200, 1600];

    /// <summary>Taller than this and the picture would be too large to be useful (or to hold in memory); the page is cut here and the person is told.</summary>
    public const int MaxHeight = 16000;

    public static string Label(int width) => width == 0 ? "Window width" : width + " px wide";
}
