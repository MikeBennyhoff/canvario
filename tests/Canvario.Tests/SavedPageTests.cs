using Canvario.Viewer;

namespace Canvario.Tests;

/// <summary>Open page: a saved page (a scheduled run's page, a "Save as web page" file) opens read only. Pure rules: what counts as a page, and what the bar says.</summary>
public sealed class SavedPageTests
{
    [Theory]
    [InlineData(@"C:\r\run.html", true)]
    [InlineData(@"C:\r\run.HTM", true)]
    [InlineData(@"C:\r\report.json", false)]
    public void Only_html_files_open_as_pages(string path, bool page) => Assert.Equal(page, SavedPage.LooksLikePageFile(path));

    [Fact]
    public void A_real_page_is_accepted_and_anything_else_or_anything_huge_is_refused_in_plain_words()
    {
        Assert.Null(SavedPage.Problem(1000, "<!DOCTYPE html><html><body>x</body></html>"));
        Assert.Null(SavedPage.Problem(1000, "<html lang=\"en\"><body>x</body></html>"));
        Assert.Contains("not a saved report page", SavedPage.Problem(1000, "{ \"id\": \"r\" }"));
        Assert.Contains("larger than 8 MB", SavedPage.Problem(SavedPage.MaxBytes + 1, "<html>"));
    }

    [Fact]
    public void The_notice_says_when_it_was_saved_and_that_it_is_not_live()
    {
        var text = SavedPage.Notice(new DateTime(2026, 11, 14, 9, 5, 0));

        Assert.StartsWith("Saved page from 2026-11-14 09:05, not live.", text);
        Assert.Contains("read-only", text);
    }
}
