using System.Text;
using Canvario.Viewer;

namespace Canvario.Tests;

/// <summary>Copy for email: the headline numbers read from the page tree, the HTML and text for the message, and the CF_HTML wrapper with byte offsets that Outlook and Word depend on.</summary>
public sealed class EmailPasteTests
{
    // A small page tree: a subtitle, a strip tile with two label/value pairs, a tile with a title and a to-plan line, and a bar block that must be ignored.
    private const string Tree = """
    {"root":{"nodeType":9,"nodeName":"#document","children":[{"nodeType":1,"nodeName":"BODY","children":[
      {"nodeType":1,"nodeName":"P","attributes":["class","rpt-canvas-subtitle"],"children":[{"nodeType":3,"nodeName":"#text","nodeValue":" Billed revenue and support load "}]},
      {"nodeType":1,"nodeName":"DIV","attributes":["data-canvario-block","strip","data-canvario-type","Kpi","class","rpt-kpi"],"children":[
        {"nodeType":1,"nodeName":"DIV","attributes":["class","rpt-kpi-title"],"children":[{"nodeType":3,"nodeName":"#text","nodeValue":"Totals"}]},
        {"nodeType":1,"nodeName":"DIV","attributes":["class","rpt-kpi-label"],"children":[{"nodeType":3,"nodeName":"#text","nodeValue":"Quantity"}]},
        {"nodeType":1,"nodeName":"DIV","attributes":["class","rpt-kpi-val"],"children":[{"nodeType":3,"nodeName":"#text","nodeValue":"1,934"}]},
        {"nodeType":1,"nodeName":"DIV","attributes":["class","rpt-kpi-label"],"children":[{"nodeType":3,"nodeName":"#text","nodeValue":"Total <Price>"}]},
        {"nodeType":1,"nodeName":"DIV","attributes":["class","rpt-kpi-val"],"children":[{"nodeType":3,"nodeName":"#text","nodeValue":"13,007,300"}]}]},
      {"nodeType":1,"nodeName":"DIV","attributes":["data-canvario-block","mrr","data-canvario-type","Kpi","class","rpt-kpi"],"children":[
        {"nodeType":1,"nodeName":"DIV","attributes":["class","rpt-kpi-title"],"children":[{"nodeType":3,"nodeName":"#text","nodeValue":"MRR"}]},
        {"nodeType":1,"nodeName":"DIV","attributes":["class","rpt-kpi-val"],"children":[{"nodeType":3,"nodeName":"#text","nodeValue":"$1.2M"}]},
        {"nodeType":1,"nodeName":"DIV","attributes":["class","rpt-kpi-subtitle"],"children":[{"nodeType":3,"nodeName":"#text","nodeValue":"▲ 112% to plan"}]}]},
      {"nodeType":1,"nodeName":"DIV","attributes":["data-canvario-block","bar","data-canvario-type","Bar"],"children":[
        {"nodeType":1,"nodeName":"DIV","attributes":["class","rpt-kpi-val"],"children":[{"nodeType":3,"nodeName":"#text","nodeValue":"NOT A KPI"}]}]}
    ]}]}}
    """;

    [Fact]
    public void The_headline_numbers_come_from_the_Kpi_tiles_only_in_page_order_with_their_labels_and_the_plan_line()
    {
        var s = EmailPaste.FromDocument(Tree, "Subscription Health");

        Assert.Equal("Subscription Health", s.Title);
        Assert.Equal("Billed revenue and support load", s.Subtitle);
        Assert.Equal(
            [("Quantity", "1,934"), ("Total <Price>", "13,007,300"), ("MRR", "$1.2M (▲ 112% to plan)")],
            s.Numbers.ToArray());
        Assert.DoesNotContain(s.Numbers, n => n.Value.Contains("NOT A KPI"));
    }

    [Fact]
    public void A_report_with_no_Kpi_tiles_has_a_title_and_no_numbers()
    {
        var s = EmailPaste.FromDocument("""{"root":{"nodeType":9,"nodeName":"#document","children":[]}}""", "Only charts");

        Assert.Empty(s.Numbers);
        Assert.Equal("Only charts", EmailPaste.PlainText(s));
        Assert.DoesNotContain("<table", EmailPaste.Html(s, null));
    }

    [Fact]
    public void The_html_has_the_picture_then_a_table_and_every_value_is_encoded()
    {
        var s = new EmailSummary("A <b>title</b>", "x & y", [("Total <Price>", "<script>1</script>")]);

        var html = EmailPaste.Html(s, "file:///C:/pics/a b.png");

        Assert.Contains("A &lt;b&gt;title&lt;/b&gt;", html);
        Assert.Contains("x &amp; y", html);
        Assert.Contains("Total &lt;Price&gt;", html);
        Assert.DoesNotContain("<script", html);
        Assert.Contains("<img src=\"file:///C:/pics/a b.png\"", html);
        Assert.True(html.IndexOf("<img", StringComparison.Ordinal) < html.IndexOf("<table", StringComparison.Ordinal), "picture first, numbers after");
    }

    [Fact]
    public void The_plain_text_lists_the_numbers_one_per_line()
    {
        var text = EmailPaste.PlainText(new EmailSummary("T", "sub", [("Quantity", "5"), ("", "7")]));

        Assert.Equal(["T", "sub", "", "Quantity: 5", "7"], text.Replace("\r\n", "\n").Split('\n'));
    }

    [Fact]
    public void The_clipboard_html_header_has_byte_offsets_that_point_at_the_document_and_the_fragment_even_with_non_ascii_text()
    {
        var fragment = "<p>Prix: 12 € – été ▲</p>";

        var cf = EmailPaste.CfHtml(fragment);

        int Num(string key) => int.Parse(System.Text.RegularExpressions.Regex.Match(cf, key + ":(\\d{10})").Groups[1].Value);
        var bytes = Encoding.UTF8.GetBytes(cf);
        string Slice(int from, int to) => Encoding.UTF8.GetString(bytes, from, to - from);

        Assert.Equal(bytes.Length, Num("EndHTML"));
        Assert.StartsWith("<html>", Slice(Num("StartHTML"), Num("EndHTML")));
        Assert.EndsWith("</html>", Slice(Num("StartHTML"), Num("EndHTML")));
        Assert.Equal(fragment, Slice(Num("StartFragment"), Num("EndFragment")));
        Assert.StartsWith("Version:0.9", cf);
    }

    [Fact]
    public async Task The_shared_reader_gets_the_same_numbers_off_a_drawn_page_that_the_viewer_shows()
    {
        var examples = Path.Combine(AppContext.BaseDirectory, "examples");
        var file = Directory.GetFiles(examples, "01-*.json").Single();
        var recipe = System.Text.Json.JsonSerializer.Deserialize<BPS.Canvario.CanvasRecipe>(File.ReadAllText(file), new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } })!;
        using var conn = Canvario.Sources.Csv.CsvSource.Open(Path.Combine(examples, "data"));
        var html = await BPS.Canvario.CanvasRecipeRenderer.RenderAsync(recipe, Canvario.Sources.Csv.CsvSource.RunnerFor(conn));

        var s = BPS.Canvario.CanvasHeadlines.FromHtml(html, "Total");

        Assert.NotEmpty(s.Numbers);
        Assert.All(s.Numbers, n => Assert.False(string.IsNullOrWhiteSpace(n.Value)));
        Assert.DoesNotContain("<", BPS.Canvario.CanvasHeadlines.PlainText(s));
        Assert.Contains("<table", BPS.Canvario.CanvasHeadlines.Html(s, null));
    }

    [Fact]
    public void The_shared_reader_pairs_labels_with_values_adds_the_plan_line_ignores_other_blocks_and_encodes_the_output()
    {
        var html = """
            <html><head><style>.rpt-kpi-val{color:red}</style></head><body>
            <p class="rpt-canvas-subtitle"> Billed &amp; support </p>
            <div data-canvario-type="Kpi"><div class="rpt-kpi-label">Revenue</div><div class="rpt-kpi-val">$1.2M<svg><title>spark</title></svg></div><div class="rpt-kpi-subtitle">of $1.5M plan</div>
              <div class="rpt-kpi-label">Orphan title</div></div>
            <div data-canvario-type="Bar"><div class="rpt-kpi-val">999</div></div>
            <script>var x = "rpt-kpi-val";</script>
            </body></html>
            """;

        var s = BPS.Canvario.CanvasHeadlines.FromHtml(html, "A <b>");

        Assert.Equal("Billed & support", s.Subtitle);
        Assert.Equal([("Revenue", "$1.2M spark (of $1.5M plan)")], s.Numbers);   // the sparkline's own title text is part of the tile text, as the page shows it; an unvalued title and a non-KPI block are not numbers
        Assert.Contains("A &lt;b&gt;", BPS.Canvario.CanvasHeadlines.Html(s, null));
    }
}
