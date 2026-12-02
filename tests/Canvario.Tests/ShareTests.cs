using Canvario.Viewer;

namespace Canvario.Tests;

/// <summary>Go I: zoom steps, the PDF layout and its safe defaults, the PNG widths, and starting a new report from an example.</summary>
public sealed class ShareTests : IDisposable
{
    private readonly List<string> _temp = [];

    public void Dispose()
    {
        foreach (var d in _temp) try { Directory.Delete(d, true); } catch { /* best effort */ }
    }

    private string NewDir()
    {
        var d = Path.Combine(Path.GetTempPath(), "canvario-share-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        _temp.Add(d);
        return d;
    }

    [Fact]
    public void Zoom_moves_one_step_stops_at_the_ends_and_snaps_a_browser_zoom_to_the_nearest_step()
    {
        Assert.Equal(1.1, ZoomSteps.Next(1.0, +1));
        Assert.Equal(0.9, ZoomSteps.Next(1.0, -1));
        Assert.Equal(3.0, ZoomSteps.Next(3.0, +1));
        Assert.Equal(0.5, ZoomSteps.Next(0.5, -1));
        Assert.Equal(1.25, ZoomSteps.Next(1.12, +1));   // 1.12 snaps to 1.1, then one step up
        Assert.Equal(1.0, ZoomSteps.Next(1.0, 0));
    }

    [Fact]
    public void A_pdf_layout_outside_the_offered_scales_becomes_100_so_a_damaged_setting_cannot_make_an_unreadable_file()
    {
        Assert.Equal(75, PrintLayout.From(true, 75).ScalePercent);
        Assert.True(PrintLayout.From(true, 75).Landscape);
        Assert.Equal(100, PrintLayout.From(false, 7).ScalePercent);
        Assert.Equal(100, PrintLayout.From(false, 100000).ScalePercent);
        Assert.Equal(0.9, PrintLayout.From(false, 90).ScaleFactor, 3);
        Assert.False(PrintLayout.Default.Landscape);
        Assert.Equal(100, PrintLayout.Default.ScalePercent);
    }

    [Fact]
    public void The_layout_is_remembered_with_the_other_settings()
    {
        var file = Path.Combine(NewDir(), "settings.json");
        new ViewerSettings().Save(file);
        Assert.False(ViewerSettings.Load(file).Landscape);

        (new ViewerSettings() with { Landscape = true, PrintScale = 75 }).Save(file);
        var back = ViewerSettings.Load(file);
        Assert.True(back.Landscape);
        Assert.Equal(75, back.PrintScale);
    }

    [Fact]
    public void The_png_widths_offer_the_window_width_first_and_label_themselves()
    {
        Assert.Equal(0, PngWidths.All[0]);
        Assert.Equal("Window width", PngWidths.Label(0));
        Assert.Equal("1200 px wide", PngWidths.Label(1200));
        Assert.True(PngWidths.MaxHeight >= 8000);
    }

    [Fact]
    public async Task A_new_report_from_an_example_arrives_with_its_data_and_draws_and_never_overwrites_data_that_is_already_there()
    {
        var shipped = Path.Combine(AppContext.BaseDirectory, "examples");
        var example = ExampleLibrary.List(shipped)[0];
        var folder = NewDir();
        var mine = Path.Combine(folder, "my-report.json");

        var made = ExampleLibrary.StartFrom(shipped, example, mine);

        Assert.Equal(Path.GetFullPath(mine), made);
        Assert.True(File.Exists(Path.Combine(folder, "sources.json")));
        Assert.True(Directory.Exists(Path.Combine(folder, "data")));
        var result = await RecipeLoader.LoadAsync(made);
        Assert.True(result.Ok, string.Join("; ", result.Problems));
        Assert.True(result.HtmlChars > 1000);

        File.WriteAllText(Path.Combine(folder, "sources.json"), "MY MAPPING");
        ExampleLibrary.StartFrom(shipped, ExampleLibrary.List(shipped)[1], Path.Combine(folder, "second.json"));
        Assert.Equal("MY MAPPING", File.ReadAllText(Path.Combine(folder, "sources.json")));   // the first report's data mapping is not touched
        Assert.True(File.Exists(Path.Combine(folder, "second.json")));
    }
}
