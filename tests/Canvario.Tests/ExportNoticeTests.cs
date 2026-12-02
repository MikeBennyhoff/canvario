using Canvario.Viewer;

namespace Canvario.Tests;

/// <summary>The viewer says out loud when a report's folder holds exported customer data, and when it has expired.</summary>
public sealed class ExportNoticeTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "canvario-notice-" + Guid.NewGuid().ToString("N"));

    public ExportNoticeTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { /* best effort */ }
    }

    private string Report(string? marker)
    {
        var report = Path.Combine(_dir, "r.json");
        File.WriteAllText(report, "{}");
        if (marker is not null) File.WriteAllText(Path.Combine(_dir, ExportNotice.MarkerFile), marker);
        return report;
    }

    private const string Marker = """{ "client": "Acme", "exportedUtc": "2026-11-01T00:00:00Z", "expiresUtc": "2026-11-15T00:00:00Z" }""";

    [Fact]
    public void An_export_that_has_not_expired_is_announced_with_its_client_and_dates()
    {
        var n = ExportNotice.For(Report(Marker), new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Utc))!;

        Assert.False(n.Expired);
        Assert.Contains("customer data exported for Acme", n.Text);
        Assert.Contains("meant to be deleted by", n.Text);
    }

    [Fact]
    public void An_expired_export_says_EXPIRED_and_how_to_clean_it_up()
    {
        var n = ExportNotice.For(Report(Marker), new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc))!;

        Assert.True(n.Expired);
        Assert.Contains("EXPIRED", n.Text);
        Assert.Contains("purge_canvas_exports", n.Text);
    }

    [Fact]
    public void No_marker_an_unreadable_marker_or_one_without_dates_says_nothing()
    {
        var now = DateTime.UtcNow;
        Assert.Null(ExportNotice.For(Report(null), now));
        Assert.Null(ExportNotice.For(Report("{ not json"), now));
        Assert.Null(ExportNotice.For(Report("""{ "client": "Acme" }"""), now));
    }

    [Fact]
    public void A_marker_with_no_expiry_is_announced_and_says_none_was_recorded()
    {
        var n = ExportNotice.For(Report("""{ "client": "Acme", "exportedUtc": "2026-11-01T00:00:00Z" }"""), DateTime.UtcNow)!;

        Assert.False(n.Expired);
        Assert.Contains("no expiry was recorded", n.Text);
    }
}
