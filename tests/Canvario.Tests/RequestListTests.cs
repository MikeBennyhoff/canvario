using Canvario.Viewer;

namespace Canvario.Tests;

/// <summary>Open requests: the list Data-Studio-MCP writes is read safely and shown with the ask and the part the reader pointed at.</summary>
public sealed class RequestListTests
{
    private const string Good = """
        {"kind":"canvario-requests","requests":[
          {"requestId":"a1","title":"Yellow bar","note":"Make this bar yellow.\nSelected part: bar \"Negotiation\".","clientKey":"Acme","requestedBy":"ann@example.com","requestedUtc":"2026-11-14T08:00:00Z","status":"open","file":"request-a1.json"},
          {"requestId":"a2","title":"Other","status":"done","file":"sub/evil.json"},
          {"requestId":"a3","title":"Plain","file":"request-a3.json"}]}
        """;

    [Fact]
    public void The_list_is_read_and_a_file_that_is_a_path_instead_of_a_plain_name_is_dropped()
    {
        var entries = RequestList.Parse(Good, out var problem);

        Assert.Null(problem);
        Assert.Equal(["a1", "a3"], entries!.Select(e => e.RequestId).ToArray());
        Assert.Equal("open", entries[1].Status);   // a missing status reads as open
        Assert.Equal(new DateTime(2026, 11, 14, 8, 0, 0, DateTimeKind.Utc), entries[0].RequestedUtc!.Value.ToUniversalTime());
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("{\"kind\":\"something-else\",\"requests\":[]}")]
    [InlineData("[1,2]")]
    public void A_file_that_is_not_a_request_list_is_refused_in_plain_words(string text)
    {
        Assert.Null(RequestList.Parse(text, out var problem));
        Assert.NotNull(problem);
    }

    [Fact]
    public void The_detail_shows_the_ask_and_the_selected_part_or_says_none_was_given()
    {
        var entries = RequestList.Parse(Good, out _)!;

        Assert.Contains("Make this bar yellow.", RequestList.Detail(entries[0]));
        Assert.StartsWith("Selected part: bar \"Negotiation\"", RequestList.SelectedPart(entries[0].Note));
        Assert.Contains("No part of the report was pointed at", RequestList.Detail(entries[1]));
        Assert.Null(RequestList.SelectedPart(null));
        Assert.StartsWith("[open] Yellow bar", RequestList.Row(entries[0]));
    }
}
