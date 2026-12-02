using Canvario.Viewer;

namespace Canvario.Tests;

/// <summary>History keeps every version the viewer saw (bad ones too), reverts safely, and the recent-files list stays tidy.</summary>
public sealed class RecipeHistoryTests : IDisposable
{
    private readonly List<string> _temp = [];

    public void Dispose()
    {
        foreach (var d in _temp) try { Directory.Delete(d, true); } catch { /* best effort */ }
    }

    private string File1(string content = "{\"v\":1}")
    {
        var dir = Path.Combine(Path.GetTempPath(), "canvario-hist-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        _temp.Add(dir);
        var path = Path.Combine(dir, "r.json");
        File.WriteAllText(path, content);
        return path;
    }

    private static string H(string text) => RecipeLoader.HashOf(text);

    private static readonly DateTime T0 = new(2026, 11, 13, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void A_version_is_kept_once_and_listed_newest_first_with_its_state()
    {
        var h = new RecipeHistory(File1());
        Assert.NotNull(h.Record("{\"a\":1}", H("{\"a\":1}"), ok: true, T0));
        Assert.NotNull(h.Record("{ bad", H("{ bad"), ok: false, T0.AddSeconds(5)));
        var list = h.List();
        Assert.Equal(2, list.Count);
        Assert.False(list[0].Ok);
        Assert.True(list[1].Ok);
        Assert.True(list[0].SavedUtc > list[1].SavedUtc);
    }

    [Fact]
    public void Reading_the_same_content_again_adds_nothing_but_going_back_to_it_later_does()
    {
        var h = new RecipeHistory(File1());
        h.Record("A", H("A"), true, T0);
        Assert.Null(h.Record("A", H("A"), true, T0.AddSeconds(1)));
        h.Record("B", H("B"), true, T0.AddSeconds(2));
        Assert.NotNull(h.Record("A", H("A"), true, T0.AddSeconds(3)));
        Assert.Equal(3, h.List().Count);
    }

    [Fact]
    public void Only_the_newest_fifty_are_kept()
    {
        var h = new RecipeHistory(File1(), maxEntries: 5);
        for (var i = 0; i < 9; i++) h.Record("v" + i, H("v" + i), true, T0.AddSeconds(i));
        var list = h.List();
        Assert.Equal(5, list.Count);
        Assert.Equal("v8", h.ReadContent(list[0]));
        Assert.Equal("v4", h.ReadContent(list[4]));
    }

    [Fact]
    public void The_default_is_fifty()
    {
        Assert.Equal(50, RecipeHistory.MaxEntries);
    }

    [Fact]
    public void Revert_puts_the_old_text_back_and_keeps_what_it_replaced_so_it_can_be_undone()
    {
        var path = File1("GOOD");
        var h = new RecipeHistory(path);
        h.Record("GOOD", H("GOOD"), true, T0);
        File.WriteAllText(path, "BAD"); // an AI saved something worse
        h.Record("BAD", H("BAD"), false, T0.AddSeconds(2));

        var good = h.List().Single(e => e.Ok);
        var r = h.Revert(good, H("BAD"), "BAD", currentOk: false);

        Assert.True(r.Done, r.Message);
        Assert.Equal("GOOD", File.ReadAllText(path));
        Assert.Contains(h.List(), e => !e.Ok && h.ReadContent(e) == "BAD"); // the bad one is still there
    }

    [Fact]
    public void Revert_is_undone_by_reverting_to_the_version_it_replaced()
    {
        var path = File1("ONE");
        var h = new RecipeHistory(path);
        h.Record("ONE", H("ONE"), true, T0);
        File.WriteAllText(path, "TWO");
        h.Record("TWO", H("TWO"), true, T0.AddSeconds(2));
        var one = h.List().Last();
        Assert.True(h.Revert(one, H("TWO"), "TWO", true).Done);
        Assert.Equal("ONE", File.ReadAllText(path));

        var two = h.List().First(e => h.ReadContent(e) == "TWO");
        Assert.True(h.Revert(two, H("ONE"), "ONE", true).Done);
        Assert.Equal("TWO", File.ReadAllText(path));
    }

    [Fact]
    public void SaveEdit_writes_the_typed_text_and_keeps_the_version_it_replaced()
    {
        var path = File1("BEFORE");
        var h = new RecipeHistory(path);

        var r = h.SaveEdit("AFTER", H("BEFORE"), "BEFORE", currentOk: true);

        Assert.True(r.Done, r.Message);
        Assert.Equal("AFTER", File.ReadAllText(path));
        Assert.Contains(h.List(), e => h.ReadContent(e) == "BEFORE");
    }

    [Fact]
    public void SaveEdit_refuses_when_an_AI_saved_the_file_after_the_editor_loaded_it()
    {
        var path = File1("LOADED");
        var h = new RecipeHistory(path);
        File.WriteAllText(path, "SAVED BY AN AI");

        var r = h.SaveEdit("MY EDIT", H("LOADED"), "LOADED", true);

        Assert.False(r.Done);
        Assert.Contains("changed since you looked", r.Message);
        Assert.Equal("SAVED BY AN AI", File.ReadAllText(path));
    }

    [Fact]
    public void SaveEdit_refuses_text_over_the_file_size_limit_and_leaves_the_file_alone()
    {
        var path = File1("SMALL");
        var h = new RecipeHistory(path);

        var r = h.SaveEdit(new string('x', (int)RecipeLoader.MaxFileBytes + 1), H("SMALL"), "SMALL", true);

        Assert.False(r.Done);
        Assert.Equal("SMALL", File.ReadAllText(path));
    }

    [Fact]
    public void Revert_refuses_when_the_file_changed_since_the_person_looked()
    {
        var path = File1("SEEN");
        var h = new RecipeHistory(path);
        h.Record("OLD", H("OLD"), true, T0);
        h.Record("SEEN", H("SEEN"), true, T0.AddSeconds(1));
        File.WriteAllText(path, "SAVED BY SOMEONE ELSE");

        var r = h.Revert(h.List().Last(), H("SEEN"), "SEEN", true);

        Assert.False(r.Done);
        Assert.Contains("changed since you looked", r.Message);
        Assert.Equal("SAVED BY SOMEONE ELSE", File.ReadAllText(path));
    }

    [Fact]
    public void Revert_refuses_an_entry_that_is_not_in_this_files_history()
    {
        var path = File1("X");
        var h = new RecipeHistory(path);
        var elsewhere = Path.Combine(Path.GetDirectoryName(path)!, "other.json");
        File.WriteAllText(elsewhere, "NOT HISTORY");
        var r = h.Revert(new HistoryEntry(elsewhere, T0, "000000000000", true, 11), H("X"), "X", true);
        Assert.False(r.Done);
        Assert.Equal("X", File.ReadAllText(path));
    }

    [Fact]
    public void History_lives_beside_the_recipe_and_is_not_seen_by_the_watcher_as_the_recipe()
    {
        var path = File1();
        var h = new RecipeHistory(path);
        Assert.StartsWith(Path.Combine(Path.GetDirectoryName(path)!, ".canvario"), h.Folder);
        h.Record("A", H("A"), true);
        Assert.True(Directory.Exists(h.Folder));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.json").Where(f => f != path)); // nothing new in the recipe's own folder
    }

    [Fact]
    public void A_missing_or_unwritable_history_never_throws()
    {
        var h = new RecipeHistory(Path.Combine(Path.GetTempPath(), "canvario-nowhere-" + Guid.NewGuid().ToString("N"), "r.json"));
        Assert.Empty(h.List());
        var r = h.Revert(new HistoryEntry("x", T0, "000000000000", true, 1), "h", null, true);
        Assert.False(r.Done);
    }

    [Fact]
    public void Recent_files_put_the_latest_first_without_duplicates_and_stop_at_eight()
    {
        var s = new ViewerSettings();
        for (var i = 0; i < 10; i++) s = s.WithRecent($@"C:\r\{i}.json");
        Assert.Equal(8, s.RecentFiles.Count);
        Assert.Equal(@"C:\r\9.json", s.RecentFiles[0]);
        s = s.WithRecent(@"C:\R\5.JSON");
        Assert.Equal(@"C:\R\5.JSON", s.RecentFiles[0]);
        Assert.Equal(1, s.RecentFiles.Count(p => p.Equals(@"C:\r\5.json", StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(@"C:\R\5.JSON", s.LastFile);
    }

    [Fact]
    public void Settings_written_before_recent_files_existed_still_load()
    {
        var dir = Path.Combine(Path.GetTempPath(), "canvario-set-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        _temp.Add(dir);
        var path = Path.Combine(dir, "settings.json");
        File.WriteAllText(path, "{ \"Width\": 900, \"Height\": 700, \"LastFile\": \"C:\\\\x\\\\r.json\" }");
        var s = ViewerSettings.Load(path);
        Assert.Equal(900, s.Width);
        Assert.Empty(s.RecentFiles);
    }
}
