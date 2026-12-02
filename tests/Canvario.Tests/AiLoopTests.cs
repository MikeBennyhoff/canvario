using Canvario.Viewer;

namespace Canvario.Tests;

/// <summary>The pure parts of the AI loop: one paste for everything, the same part found again after a reload, several picks and a note, the line a problem points to, the ask sentences.</summary>
public sealed class AiLoopTests
{
    // Before and after a new version: same block and same bar label, but the browser gave every element new ids, and the second bar moved.
    private static string PageWithBars(int firstId, params string[] labels)
    {
        var bars = string.Join(",", labels.Select((l, i) =>
            $$"""{"nodeType":1,"nodeName":"rect","backendNodeId":{{firstId + 10 + i * 10}},"children":[{"nodeType":1,"nodeName":"title","backendNodeId":{{firstId + 11 + i * 10}},"children":[{"nodeType":3,"nodeName":"#text","backendNodeId":{{firstId + 12 + i * 10}},"nodeValue":"{{l}}"}]}]}"""));
        return "{\"root\":{\"nodeType\":9,\"nodeName\":\"#document\",\"backendNodeId\":" + firstId + ",\"children\":["
            + "{\"nodeType\":1,\"nodeName\":\"DIV\",\"backendNodeId\":" + (firstId + 1) + ",\"attributes\":[\"data-canvario-block\",\"by-stage\",\"data-canvario-type\",\"Bar\"],\"children\":["
            + "{\"nodeType\":1,\"nodeName\":\"svg\",\"backendNodeId\":" + (firstId + 2) + ",\"children\":[" + bars + "]}]}]}}";
    }

    [Fact]
    public void After_a_reload_the_same_bar_is_found_by_its_label_even_when_it_moved_and_the_ids_changed()
    {
        var before = SelectionPicker.Pick(PageWithBars(100, "Closed Won: 1.2M", "Negotiation: 800K"), 122)!;   // the text inside the second bar
        Assert.Equal("Negotiation: 800K", before.PartLabel);

        var after = SelectionPicker.Find(PageWithBars(500, "Negotiation: 800K", "Closed Won: 1.2M"), before)!;   // now the first bar, new ids

        Assert.Equal("by-stage", after.BlockId);
        Assert.Equal("bar", after.PartKind);
        Assert.Equal("Negotiation: 800K", after.PartLabel);
        Assert.Equal(510, after.HighlightBackendNodeId);
    }

    [Fact]
    public void A_bar_that_is_gone_or_a_block_that_is_gone_is_not_found_so_nothing_is_guessed()
    {
        var picked = new Selection("by-stage", "Bar", "bar", "Lost: 5K", 1);
        Assert.Null(SelectionPicker.Find(PageWithBars(100, "Closed Won: 1.2M"), picked));
        Assert.Null(SelectionPicker.Find(PageWithBars(100, "x"), new Selection("another-block", "Bar", null, null, 1)));
    }

    [Fact]
    public void A_whole_block_selection_follows_its_block_to_the_new_ids()
    {
        var found = SelectionPicker.Find(PageWithBars(900, "A: 1"), new Selection("by-stage", "Bar", null, null, 5))!;

        Assert.Null(found.PartLabel);
        Assert.Equal(901, found.HighlightBackendNodeId);
    }

    [Fact]
    public void One_paste_holds_the_file_the_request_the_selection_the_note_the_problems_and_the_rules_and_leaves_out_what_is_empty()
    {
        var pick = new Selection("by-stage", "Bar", "bar", "Closed Won: 1.2M", 12);
        var full = AiText.Everything(@"C:\r\stage.json", [pick], "this one is too small", ["• 'k': Kpi leaf needs query.measure."], "Make the selected bar yellow.");

        Assert.StartsWith(@"Report file: C:\r\stage.json", full);
        Assert.Contains("Request: Make the selected bar yellow.", full);
        Assert.Contains("Selected part: bar \"Closed Won: 1.2M\"", full);
        Assert.Contains("Note from the person about the selection: this one is too small", full);
        Assert.Contains("- 'k': Kpi leaf needs query.measure.", full);
        Assert.Contains("highlights", full);   // the rules are in the same paste
        Assert.DoesNotContain("•", full);

        var plain = AiText.Everything(@"C:\r.json", [], null, [], null);
        var head = plain.Replace("\r\n", "\n").Split("\n\n")[0];   // what comes before the rules
        Assert.Equal(@"Report file: C:\r.json", head.Trim());      // nothing else when there is nothing to say
        Assert.Contains("highlights", plain);
    }

    [Fact]
    public void Several_picks_are_a_numbered_list_and_one_pick_keeps_the_old_wording()
    {
        var a = new Selection("by-stage", "Bar", "bar", "Closed Won: 1.2M", 1);
        var b = new Selection("top-ten", "Table", "table row", "Acme Corp | 90,000", 2);

        var many = SelectionPicker.ForAi([a, b], @"C:\r.json", "make both blue");
        Assert.Contains("Selected parts (2):", many);
        Assert.Contains("1. block \"by-stage\" (type Bar), bar \"Closed Won: 1.2M\"", many);
        Assert.Contains("2. block \"top-ten\" (type Table), table row \"Acme Corp | 90,000\"", many);
        Assert.Contains("make both blue", many);

        Assert.Equal(SelectionPicker.ForAi(a, @"C:\r.json").Replace("\r\n", "\n"), SelectionPicker.ForAi([a], @"C:\r.json", null).Replace("\r\n", "\n"));
    }

    private const string File3 = "{\n  \"id\": \"r\",\n  \"blocks\": [\n    { \"id\": \"k\", \"type\": \"Kpi\" }\n  ]\n}";

    [Fact]
    public void A_problem_points_to_the_line_it_names_or_to_the_block_it_names_and_otherwise_to_nowhere()
    {
        Assert.Equal(3, ProblemTarget.LineFor("• Line 3, column 5: Expected a comma.", File3));
        Assert.Equal(4, ProblemTarget.LineFor("• 'k': Kpi leaf needs query.measure.", File3));
        Assert.Null(ProblemTarget.LineFor("• 'zzz': Kpi leaf needs query.measure.", File3));
        Assert.Null(ProblemTarget.LineFor("• The recipe needs a \"blocks\" list.", File3));
    }

    [Fact]
    public void The_ask_sentences_are_plain_and_there_are_several()
    {
        Assert.True(AskTemplates.All.Count >= 6);
        Assert.All(AskTemplates.All, s => Assert.False(string.IsNullOrWhiteSpace(s)));
        Assert.Contains(AskTemplates.All, s => s.Contains("yellow"));
    }
}
