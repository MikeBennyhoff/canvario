using Microsoft.AspNetCore.Mvc.Testing;

namespace Starter.Tests;

public sealed class StarterTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public StarterTests(WebApplicationFactory<Program> factory) => _factory = factory;

    [Fact]
    public async Task The_report_route_returns_a_page_with_every_block_and_the_sample_numbers()
    {
        var client = _factory.CreateClient();
        var response = await client.GetAsync("/report");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("text/html", response.Content.Headers.ContentType!.MediaType);
        foreach (var id in new[] { "total", "rows", "by-stage", "by-month", "top-accounts" })
            Assert.Contains(id, html);
        Assert.Contains("Negotiation", html);   // a stage from the demo data
        Assert.Contains("Fabrikam", html);      // an account from the demo data
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("default-src 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
    }

    [Fact]
    public async Task The_home_page_shows_the_report_in_a_sandboxed_frame()
    {
        var html = await _factory.CreateClient().GetStringAsync("/");
        Assert.Contains("<iframe src=\"/report\" sandbox", html);
    }
}
