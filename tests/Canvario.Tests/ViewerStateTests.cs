using Canvario.Viewer;

namespace Canvario.Tests;

/// <summary>The banner rules, as pure logic: what the window does when the file is read again. No window, no file, no clock.</summary>
public sealed class ViewerStateTests
{
    private static LoadResult Good(string hash) => new(true, hash, "T", "<html>" + hash + "</html>", Array.Empty<string>(), Array.Empty<string>());
    private static LoadResult Bad(string hash, string why = "broken") => LoadResult.Fail(hash, why);

    [Fact]
    public void The_first_good_load_is_shown_straight_away()
    {
        var s = new ViewerState();
        var a = s.OnLoaded(Good("A"));
        Assert.Equal(ViewerActionKind.ShowNow, a.Kind);
        Assert.Equal("A", s.ShownHash);
    }

    [Fact]
    public void Reading_the_same_content_again_changes_nothing()
    {
        var s = new ViewerState();
        s.OnLoaded(Good("A"));
        Assert.Equal(ViewerActionKind.NoChange, s.OnLoaded(Good("A")).Kind);
    }

    [Fact]
    public void A_new_good_version_waits_behind_a_banner_and_does_not_replace_the_page()
    {
        var s = new ViewerState();
        s.OnLoaded(Good("A"));
        var a = s.OnLoaded(Good("B"));
        Assert.Equal(ViewerActionKind.NewVersion, a.Kind);
        Assert.Equal("A", s.ShownHash);
        Assert.True(s.HasPendingVersion);
    }

    [Fact]
    public void Accepting_the_banner_shows_the_waiting_version_once()
    {
        var s = new ViewerState();
        s.OnLoaded(Good("A"));
        s.OnLoaded(Good("B"));
        var accepted = s.Accept();
        Assert.Equal("B", accepted!.Hash);
        Assert.Equal("B", s.ShownHash);
        Assert.False(s.HasPendingVersion);
        Assert.Null(s.Accept());
    }

    [Fact]
    public void Another_save_while_a_version_waits_replaces_the_waiting_one_and_keeps_the_banner()
    {
        var s = new ViewerState();
        s.OnLoaded(Good("A"));
        s.OnLoaded(Good("B"));
        Assert.Equal(ViewerActionKind.NewVersion, s.OnLoaded(Good("C")).Kind);
        Assert.Equal("C", s.Accept()!.Hash);
    }

    [Fact]
    public void A_bad_save_shows_an_error_and_keeps_the_last_good_page()
    {
        var s = new ViewerState();
        s.OnLoaded(Good("A"));
        var a = s.OnLoaded(Bad("X", "no blocks"));
        Assert.Equal(ViewerActionKind.Error, a.Kind);
        Assert.Equal("no blocks", a.Result!.Problems[0]);
        Assert.Equal("A", s.ShownHash);
        Assert.True(s.HasError);
    }

    [Fact]
    public void The_same_bad_content_read_twice_does_not_repeat_the_error()
    {
        var s = new ViewerState();
        s.OnLoaded(Good("A"));
        s.OnLoaded(Bad("X"));
        Assert.Equal(ViewerActionKind.NoChange, s.OnLoaded(Bad("X")).Kind);
    }

    [Fact]
    public void A_different_bad_save_shows_the_new_error()
    {
        var s = new ViewerState();
        s.OnLoaded(Good("A"));
        s.OnLoaded(Bad("X"));
        Assert.Equal(ViewerActionKind.Error, s.OnLoaded(Bad("Y", "other")).Kind);
    }

    [Fact]
    public void Putting_the_shown_version_back_clears_the_error()
    {
        var s = new ViewerState();
        s.OnLoaded(Good("A"));
        s.OnLoaded(Bad("X"));
        var a = s.OnLoaded(Good("A"));
        Assert.Equal(ViewerActionKind.ClearMessages, a.Kind);
        Assert.False(s.HasError);
    }

    [Fact]
    public void Putting_the_shown_version_back_clears_a_waiting_banner()
    {
        var s = new ViewerState();
        s.OnLoaded(Good("A"));
        s.OnLoaded(Good("B"));
        Assert.Equal(ViewerActionKind.ClearMessages, s.OnLoaded(Good("A")).Kind);
        Assert.False(s.HasPendingVersion);
    }

    [Fact]
    public void Fixing_a_bad_save_with_a_new_good_version_offers_it_behind_the_banner()
    {
        var s = new ViewerState();
        s.OnLoaded(Good("A"));
        s.OnLoaded(Bad("X"));
        var a = s.OnLoaded(Good("B"));
        Assert.Equal(ViewerActionKind.NewVersion, a.Kind);
        Assert.False(s.HasError);
        Assert.Equal("A", s.ShownHash);
    }

    [Fact]
    public void A_bad_first_file_shows_an_error_and_nothing_else()
    {
        var s = new ViewerState();
        var a = s.OnLoaded(Bad("X"));
        Assert.Equal(ViewerActionKind.Error, a.Kind);
        Assert.Null(s.ShownHash);
        Assert.Equal(ViewerActionKind.ShowNow, s.OnLoaded(Good("A")).Kind);
    }

    [Fact]
    public void Opening_another_file_starts_clean()
    {
        var s = new ViewerState();
        s.OnLoaded(Good("A"));
        s.OnLoaded(Good("B"));
        s.Reset();
        Assert.Null(s.ShownHash);
        Assert.False(s.HasPendingVersion);
        Assert.Equal(ViewerActionKind.ShowNow, s.OnLoaded(Good("B")).Kind);
    }
}
