using Canvario.Viewer;

namespace Canvario.Tests;

/// <summary>A click on the page becomes "this block, this bar or row" in the recipe's own words, from the page tree the browser reports.</summary>
public sealed class SelectionPickerTests
{
    // A small page tree in the shape DOM.getDocument returns: a labelled Bar block with an svg and two bars, a labelled Table block with a header row and a data row.
    private const string Page = """
    {"root":{"nodeType":9,"nodeName":"#document","backendNodeId":1,"children":[
      {"nodeType":1,"nodeName":"HTML","backendNodeId":2,"children":[{"nodeType":1,"nodeName":"BODY","backendNodeId":3,"children":[
        {"nodeType":1,"nodeName":"DIV","backendNodeId":10,"attributes":["data-canvario-block","by-stage","data-canvario-type","Bar"],"children":[
          {"nodeType":1,"nodeName":"svg","backendNodeId":11,"children":[
            {"nodeType":1,"nodeName":"rect","backendNodeId":12,"children":[{"nodeType":1,"nodeName":"title","backendNodeId":13,"children":[{"nodeType":3,"nodeName":"#text","backendNodeId":14,"nodeValue":"Closed Won: 1.2M"}]}]},
            {"nodeType":1,"nodeName":"rect","backendNodeId":15,"children":[{"nodeType":1,"nodeName":"title","backendNodeId":16,"children":[{"nodeType":3,"nodeName":"#text","backendNodeId":17,"nodeValue":"Negotiation: 800K"}]}]}]}]},
        {"nodeType":1,"nodeName":"DIV","backendNodeId":20,"attributes":["data-canvario-block","top-ten","data-canvario-type","Table"],"children":[
          {"nodeType":1,"nodeName":"table","backendNodeId":21,"children":[{"nodeType":1,"nodeName":"tbody","backendNodeId":22,"children":[
            {"nodeType":1,"nodeName":"TR","backendNodeId":23,"children":[
              {"nodeType":1,"nodeName":"TD","backendNodeId":24,"children":[{"nodeType":3,"nodeName":"#text","backendNodeId":25,"nodeValue":" Acme  Corp "}]},
              {"nodeType":1,"nodeName":"TD","backendNodeId":26,"children":[{"nodeType":3,"nodeName":"#text","backendNodeId":27,"nodeValue":"90,000"}]}]}]}]}]},
        {"nodeType":1,"nodeName":"P","backendNodeId":30,"children":[{"nodeType":3,"nodeName":"#text","backendNodeId":31,"nodeValue":"a footer outside any block"}]}
      ]}]}]}}
    """;

    [Fact]
    public void A_click_on_a_bar_selects_that_bar_in_its_block_and_outlines_the_bar()
    {
        var s = SelectionPicker.Pick(Page, 12)!;

        Assert.Equal("by-stage", s.BlockId);
        Assert.Equal("Bar", s.BlockType);
        Assert.Equal("bar", s.PartKind);
        Assert.Equal("Closed Won: 1.2M", s.PartLabel);
        Assert.Equal(12, s.HighlightBackendNodeId);
    }

    [Fact]
    public void A_click_on_the_text_inside_a_bar_mark_still_finds_the_bar()
    {
        var s = SelectionPicker.Pick(Page, 17)!; // the text node inside the second bar's title

        Assert.Equal("Negotiation: 800K", s.PartLabel);
        Assert.Equal(15, s.HighlightBackendNodeId);
    }

    [Fact]
    public void A_click_on_empty_space_in_a_chart_selects_the_whole_block()
    {
        var s = SelectionPicker.Pick(Page, 11)!; // the svg itself, between bars

        Assert.Equal("by-stage", s.BlockId);
        Assert.Null(s.PartLabel);
        Assert.Equal(10, s.HighlightBackendNodeId);
    }

    [Fact]
    public void A_click_on_a_table_cell_selects_the_row_with_its_cells_tidied()
    {
        var s = SelectionPicker.Pick(Page, 25)!;

        Assert.Equal("top-ten", s.BlockId);
        Assert.Equal("Table", s.BlockType);
        Assert.Equal("table row", s.PartKind);
        Assert.Equal("Acme Corp | 90,000", s.PartLabel);
        Assert.Equal(23, s.HighlightBackendNodeId);
    }

    [Fact]
    public void A_click_outside_every_block_selects_nothing()
    {
        Assert.Null(SelectionPicker.Pick(Page, 31));
        Assert.Null(SelectionPicker.Pick(Page, 999)); // not in the tree at all
    }

    [Fact]
    public void The_text_for_an_AI_names_the_file_the_block_and_the_part()
    {
        var text = SelectionPicker.ForAi(SelectionPicker.Pick(Page, 12)!, @"C:\reports\stage.json");

        Assert.Contains(@"Report file: C:\reports\stage.json", text);
        Assert.Contains("id \"by-stage\" (type Bar)", text);
        Assert.Contains("\"Closed Won: 1.2M\"", text);
    }
}
