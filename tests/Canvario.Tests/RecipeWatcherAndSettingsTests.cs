using Canvario.Viewer;

namespace Canvario.Tests;

/// <summary>The watcher turns a burst of writes into one call, and ignores other files. Short real-time waits (about a second in all).
/// Settings never throw, whatever is on disk.</summary>
public sealed class RecipeWatcherAndSettingsTests : IDisposable
{
    private readonly List<string> _temp = [];

    public void Dispose()
    {
        foreach (var d in _temp) try { Directory.Delete(d, true); } catch { /* best effort */ }
    }

    private string Temp()
    {
        var d = Path.Combine(Path.GetTempPath(), "canvario-watch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        _temp.Add(d);
        return d;
    }

    [Fact]
    public void A_burst_of_writes_to_the_recipe_raises_one_change()
    {
        var dir = Temp();
        var path = Path.Combine(dir, "r.json");
        File.WriteAllText(path, "{}");
        using var w = new RecipeWatcher(path, TimeSpan.FromMilliseconds(150));
        var count = 0;
        using var got = new ManualResetEventSlim();
        w.Changed += () => { Interlocked.Increment(ref count); got.Set(); };

        for (var i = 0; i < 4; i++) File.WriteAllText(path, "{\"n\":" + i + "}");

        Assert.True(got.Wait(TimeSpan.FromSeconds(5)), "no change was raised");
        Thread.Sleep(400);
        Assert.InRange(Volatile.Read(ref count), 1, 2);
    }

    [Fact]
    public void A_rename_onto_the_recipe_name_counts_like_an_editors_save()
    {
        var dir = Temp();
        var path = Path.Combine(dir, "r.json");
        File.WriteAllText(path, "{}");
        using var w = new RecipeWatcher(path, TimeSpan.FromMilliseconds(100));
        using var got = new ManualResetEventSlim();
        w.Changed += () => got.Set();

        var tmp = Path.Combine(dir, "r.json.tmp");
        File.WriteAllText(tmp, "{\"a\":1}");
        File.Move(tmp, path, overwrite: true);

        Assert.True(got.Wait(TimeSpan.FromSeconds(5)), "the rename was not noticed");
    }

    [Fact]
    public void Another_file_in_the_folder_does_not_raise_a_change()
    {
        var dir = Temp();
        var path = Path.Combine(dir, "r.json");
        File.WriteAllText(path, "{}");
        using var w = new RecipeWatcher(path, TimeSpan.FromMilliseconds(100));
        using var got = new ManualResetEventSlim();
        w.Changed += () => got.Set();

        File.WriteAllText(Path.Combine(dir, "notes.txt"), "hello");

        Assert.False(got.Wait(TimeSpan.FromMilliseconds(700)));
    }

    [Fact]
    public void The_sources_file_beside_the_recipe_does_raise_a_change()
    {
        var dir = Temp();
        var path = Path.Combine(dir, "r.json");
        File.WriteAllText(path, "{}");
        using var w = new RecipeWatcher(path, TimeSpan.FromMilliseconds(100));
        using var got = new ManualResetEventSlim();
        w.Changed += () => got.Set();

        File.WriteAllText(Path.Combine(dir, "sources.json"), "{}");

        Assert.True(got.Wait(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void Settings_round_trip_and_a_damaged_file_means_defaults()
    {
        var dir = Temp();
        var path = Path.Combine(dir, "sub", "settings.json");
        new ViewerSettings(800, 600, 10, 20, @"C:\x\r.json").Save(path);
        var back = ViewerSettings.Load(path);
        Assert.Equal(800, back.Width);
        Assert.Equal(@"C:\x\r.json", back.LastFile);

        File.WriteAllText(path, "garbage {{{");
        Assert.Null(ViewerSettings.Load(path).Width);
        Assert.Null(ViewerSettings.Load(Path.Combine(dir, "missing.json")).LastFile);
    }
}
