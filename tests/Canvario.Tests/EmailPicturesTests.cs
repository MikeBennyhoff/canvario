using Canvario.Viewer;

namespace Canvario.Tests;

/// <summary>The picture files left for a pasted email are short-lived, and only those files in that folder are touched.</summary>
public sealed class EmailPicturesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "canvario-pics-" + Guid.NewGuid().ToString("N"));

    public EmailPicturesTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { /* best effort */ }
    }

    private string Pic(string name, TimeSpan age)
    {
        var f = Path.Combine(_dir, name);
        File.WriteAllBytes(f, [0x89, 0x50, 0x4E, 0x47]);
        File.SetLastWriteTimeUtc(f, DateTime.UtcNow - age);
        return f;
    }

    [Fact]
    public void While_the_viewer_is_open_pictures_older_than_an_hour_go_and_newer_ones_stay()
    {
        var old = Pic("old.png", TimeSpan.FromMinutes(61));
        var fresh = Pic("fresh.png", TimeSpan.FromMinutes(5));

        var removed = EmailPictures.Purge(_dir, DateTime.UtcNow, EmailPictures.KeepWhileOpen);

        Assert.Equal(1, removed);
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(fresh));
    }

    [Fact]
    public void On_close_pictures_older_than_ten_minutes_go_so_a_paste_a_moment_later_still_works()
    {
        var older = Pic("older.png", TimeSpan.FromMinutes(11));
        var justMade = Pic("just-made.png", TimeSpan.FromMinutes(2));

        EmailPictures.Purge(_dir, DateTime.UtcNow, EmailPictures.KeepAfterClose);

        Assert.False(File.Exists(older));
        Assert.True(File.Exists(justMade));
    }

    [Fact]
    public void Only_png_files_are_touched_and_a_missing_folder_is_fine()
    {
        var other = Path.Combine(_dir, "notes.txt");
        File.WriteAllText(other, "keep");
        File.SetLastWriteTimeUtc(other, DateTime.UtcNow.AddDays(-30));

        Assert.Equal(0, EmailPictures.Purge(_dir, DateTime.UtcNow, TimeSpan.Zero));
        Assert.True(File.Exists(other));
        Assert.Equal(0, EmailPictures.Purge(Path.Combine(_dir, "nope"), DateTime.UtcNow, TimeSpan.Zero));
    }
}
