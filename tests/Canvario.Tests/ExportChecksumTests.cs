using System.Security.Cryptography;
using System.Text;
using Canvario.Viewer;

namespace Canvario.Tests;

/// <summary>The viewer compares each exported CSV with the checksum in the marker and says so when the data changed. It never refuses to open (a person may edit a CSV on purpose).</summary>
public sealed class ExportChecksumTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "canvario-sum-" + Guid.NewGuid().ToString("N"));

    public ExportChecksumTests() => Directory.CreateDirectory(Path.Combine(_dir, "data", "dbo"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { /* best effort */ }
    }

    private static string Sha(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private string Setup(string csv, string? fileInMarker = "data/dbo/T.csv", string? sha = null)
    {
        File.WriteAllText(Path.Combine(_dir, "data", "dbo", "T.csv"), csv, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(_dir, "r.json"), "{}");
        File.WriteAllText(Path.Combine(_dir, ExportNotice.MarkerFile),
            $$"""{ "client": "Acme", "exportedUtc": "2026-11-14T00:00:00Z", "expiresUtc": "2099-01-01T00:00:00Z", "tables": [ { "schema": "dbo", "table": "T", "file": "{{fileInMarker}}", "sha256": "{{sha ?? Sha("A,B\n1,2\n")}}" } ] }""");
        return Path.Combine(_dir, "r.json");
    }

    [Fact]
    public void Untouched_data_says_nothing_about_a_change()
    {
        var n = ExportNotice.For(Setup("A,B\n1,2\n"), DateTime.UtcNow)!;

        Assert.DoesNotContain("CHANGED", n.Text);
        Assert.True(n.Changed is null or { Count: 0 });
    }

    [Fact]
    public void An_edited_or_a_missing_csv_is_named()
    {
        var edited = ExportNotice.For(Setup("A,B\n1,999\n"), DateTime.UtcNow)!;
        Assert.Contains("DATA CHANGED since it was exported: T.csv", edited.Text);
        Assert.Equal(["T.csv"], edited.Changed!.ToArray());

        File.Delete(Path.Combine(_dir, "data", "dbo", "T.csv"));
        var gone = ExportNotice.For(Path.Combine(_dir, "r.json"), DateTime.UtcNow)!;
        Assert.Contains("T.csv (missing)", gone.Text);
    }

    [Fact]
    public void A_marker_cannot_point_outside_its_folder_so_a_planted_path_is_ignored()
    {
        var outside = Path.Combine(Path.GetTempPath(), "canvario-outside-" + Guid.NewGuid().ToString("N") + ".csv");
        File.WriteAllText(outside, "secret");
        try
        {
            var n = ExportNotice.For(Setup("A,B\n1,2\n", fileInMarker: "../../../" + Path.GetFileName(outside), sha: "00"), DateTime.UtcNow)!;

            Assert.DoesNotContain("CHANGED", n.Text);
        }
        finally { File.Delete(outside); }
    }

    [Fact]
    public void An_expired_export_with_changed_data_says_both()
    {
        File.WriteAllText(Path.Combine(_dir, "data", "dbo", "T.csv"), "different");
        File.WriteAllText(Path.Combine(_dir, "r.json"), "{}");
        File.WriteAllText(Path.Combine(_dir, ExportNotice.MarkerFile),
            $$"""{ "client": "Acme", "exportedUtc": "2026-01-01T00:00:00Z", "expiresUtc": "2026-01-15T00:00:00Z", "tables": [ { "file": "data/dbo/T.csv", "sha256": "{{Sha("A,B\n1,2\n")}}" } ] }""");

        var n = ExportNotice.For(Path.Combine(_dir, "r.json"), new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc))!;

        Assert.True(n.Expired);
        Assert.Contains("EXPIRED", n.Text);
        Assert.Contains("DATA CHANGED", n.Text);
    }
}
