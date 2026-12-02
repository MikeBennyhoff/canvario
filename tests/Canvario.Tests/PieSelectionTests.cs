using Canvario.Viewer;
using BPS.Canvario;

namespace Canvario.Tests;

/// <summary>A click on a pie or donut slice selects that slice by its label, and a drawn pie page is self-contained.</summary>
public sealed class PieSelectionTests
{
    private const string Tree = """
    {"root":{"nodeType":9,"nodeName":"#document","backendNodeId":1,"children":[
      {"nodeType":1,"nodeName":"DIV","backendNodeId":10,"attributes":["data-canvario-block","share","data-canvario-type","Bar"],"children":[
        {"nodeType":1,"nodeName":"svg","backendNodeId":11,"children":[
          {"nodeType":1,"nodeName":"path","backendNodeId":12,"children":[{"nodeType":1,"nodeName":"title","backendNodeId":13,"children":[{"nodeType":3,"nodeName":"#text","backendNodeId":14,"nodeValue":"Closed Won: 60 (60%)"}]}]}]}]}]}}
    """;

    [Fact]
    public void A_click_on_a_slice_selects_the_slice_by_its_label()
    {
        var s = SelectionPicker.Pick(Tree, 12)!;

        Assert.Equal("share", s.BlockId);
        Assert.Equal("slice", s.PartKind);
        Assert.Equal("Closed Won: 60 (60%)", s.PartLabel);
        Assert.Equal(12, s.HighlightBackendNodeId);
    }

    [Fact]
    public void A_drawn_pie_page_has_the_block_label_and_no_outside_reference()
    {
        var block = new CanvasBlock("share", CanvasBlockType.Bar, Title: "Share", RenderAs: "pie", Points: [("A", 3), ("B", 1)]);
        var html = CanvasPage.RenderPage("T", null, block);

        Assert.Contains("data-canvario-block=\"share\"", html);
        Assert.Contains("rpt-pie-slice", html);
        Assert.DoesNotContain("src=\"http", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("href=\"http", html, StringComparison.OrdinalIgnoreCase);
    }
}
