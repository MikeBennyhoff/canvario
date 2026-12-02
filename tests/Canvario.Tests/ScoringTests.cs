using Canvario.Cli;

namespace Canvario.Tests;

/// <summary>The scoring set proves itself: every reference answer must pass all three levels, and deliberately wrong answers must fail at the right level.
/// WHY: a task set whose own reference answers do not pass cannot measure anything.</summary>
public sealed class ScoringTests : IDisposable
{
    private static string Root => AppContext.BaseDirectory;
    private readonly List<string> _temp = [];

    public void Dispose()
    {
        foreach (var d in _temp) try { Directory.Delete(d, true); } catch { /* best effort */ }
    }

    private string Temp()
    {
        var d = Path.Combine(Path.GetTempPath(), "canvario-score-t-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        _temp.Add(d);
        return d;
    }

    private static string Reference(string id) => File.ReadAllText(Path.Combine(Root, "scoring", "reference", id + ".json"));

    private static async Task<TaskScore> ScoreOne(string id, string answerText)
    {
        var dir = Path.Combine(Path.GetTempPath(), "canvario-score-one-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, id + ".json"), answerText);
            var all = await Scoring.ScoreAsync(Root, dir);
            return all.Single(s => s.Id == id);
        }
        finally { try { Directory.Delete(dir, true); } catch { /* best effort */ } }
    }

    [Fact]
    public void The_set_has_30_tasks_with_unique_ids_a_reference_each_and_real_start_files()
    {
        var tasks = Scoring.LoadTasks(Root);
        Assert.Equal(30, tasks.Count);
        Assert.Equal(tasks.Count, tasks.Select(t => t.Id).Distinct().Count());
        foreach (var t in tasks)
        {
            Assert.True(File.Exists(Path.Combine(Root, "scoring", "reference", t.Id + ".json")), $"{t.Id} has no reference answer");
            if (t.Kind == "edit") Assert.True(t.Start is not null && File.Exists(Path.Combine(Root, t.Start)), $"{t.Id} has no start file");
        }
        Assert.True(tasks.Count(t => t.Kind == "edit") >= 8);
    }

    [Fact]
    public async Task Every_reference_answer_passes_all_three_levels()
    {
        var all = await Scoring.ScoreAsync(Root, Path.Combine(Root, "scoring", "reference"));
        var bad = all.Where(s => !(s.Validates && s.Draws && s.TaskOk)).Select(s => $"{s.Id}: {string.Join("; ", s.Failures)}").ToList();
        Assert.True(bad.Count == 0, string.Join(Environment.NewLine, bad));
        Assert.Equal("30 tasks: checks 100%, draws 100%, task met 100%, answered 100%.", Scoring.Summary(all));
    }

    [Fact]
    public async Task A_missing_answer_is_reported_as_not_answered()
    {
        var all = await Scoring.ScoreAsync(Root, Temp());
        Assert.All(all, s => Assert.False(s.Answered));
        Assert.Equal("30 tasks: checks 0%, draws 0%, task met 0%, answered 0%.", Scoring.Summary(all));
    }

    [Fact]
    public async Task Broken_json_fails_at_the_first_level()
    {
        var s = await ScoreOne("01-total-pipeline", "{ not json");
        Assert.True(s.Answered);
        Assert.False(s.Validates);
        Assert.Contains("check:", s.Failures[0]);
    }

    [Fact]
    public async Task A_recipe_the_check_accepts_but_that_cannot_draw_fails_at_the_second_level()
    {
        var wrongColumn = Reference("01-total-pipeline").Replace("\"Amount\"", "\"Ammount\"");
        var s = await ScoreOne("01-total-pipeline", wrongColumn);
        Assert.True(s.Validates);
        Assert.False(s.Draws);
        Assert.Contains("draw:", s.Failures[0]);
    }

    [Fact]
    public async Task A_good_recipe_for_another_task_draws_but_does_not_meet_this_one()
    {
        var s = await ScoreOne("06-amount-by-stage", Reference("01-total-pipeline"));
        Assert.True(s.Validates);
        Assert.True(s.Draws);
        Assert.False(s.TaskOk);
        Assert.Contains(s.Failures, f => f.Contains("needs a Bar block"));
    }

    [Fact]
    public async Task An_edit_that_changes_nothing_fails_must_differ()
    {
        var start = File.ReadAllText(Path.Combine(Root, "examples", "05-bar-by-stage.json"));
        var s = await ScoreOne("25-edit-group-by-owner", start);
        Assert.False(s.TaskOk);
        Assert.Contains(s.Failures, f => f.Contains("does not use column OwnerId") || f.Contains("same as the one it started from"));
    }

    [Fact]
    public async Task An_edit_that_damages_a_block_it_was_told_to_keep_fails()
    {
        // Task 24 says to keep the chart as it is; here the chart's title is changed too (it still draws, so only the task check can catch it).
        var damaged = Reference("24-edit-add-total").Replace("Opportunity amount by stage", "Something else entirely");
        Assert.NotEqual(Reference("24-edit-add-total"), damaged);
        var s = await ScoreOne("24-edit-add-total", damaged);
        Assert.True(s.Draws);
        Assert.False(s.TaskOk);
        Assert.Contains(s.Failures, f => f.Contains("block 'bar' should not have changed"));
    }

    [Fact]
    public async Task A_reply_wrapped_in_chatter_and_a_code_fence_is_still_read()
    {
        var reply = "Sure! Here is the recipe:\n```json\n" + Reference("01-total-pipeline") + "\n```\nLet me know if you want changes.";
        var s = await ScoreOne("01-total-pipeline", reply);
        Assert.True(s.Validates && s.Draws && s.TaskOk, string.Join("; ", s.Failures));
    }

    [Fact]
    public void The_prompt_holds_the_guide_the_data_the_task_and_the_start_recipe_for_an_edit()
    {
        var edit = Scoring.LoadTasks(Root).Single(t => t.Id == "23-edit-title");
        var p = Scoring.Prompt(Root, edit);
        Assert.Contains("You write reports as one JSON object", p);
        Assert.Contains("salesforce.Opportunity", p);
        Assert.Contains("Id,Name,AccountId,OwnerId,StageName,Amount,CloseDate", p);
        Assert.Contains("## The recipe to change", p);
        Assert.Contains("Amount by stage", p);
        Assert.Contains(edit.Prompt, p);
        Assert.Contains("Reply with ONLY the complete recipe", p);

        var fresh = Scoring.Prompt(Root, Scoring.LoadTasks(Root).Single(t => t.Id == "01-total-pipeline"));
        Assert.DoesNotContain("## The recipe to change", fresh);
    }

    [Fact]
    public async Task The_score_and_prompts_commands_work_through_the_command_line_entry()
    {
        var o = new StringWriter();
        var e = new StringWriter();
        var code = await Cli.Cli.Run(["score", "--root", Root, "--answers", Path.Combine(Root, "scoring", "reference")], o, e);
        Assert.Equal(0, code);
        Assert.Contains("30 tasks: checks 100%", o.ToString());

        var outDir = Temp();
        o = new StringWriter();
        code = await Cli.Cli.Run(["prompts", "--root", Root, "--out-dir", outDir], o, e);
        Assert.Equal(0, code);
        Assert.Equal(30, Directory.GetFiles(outDir, "*.txt").Length);

        code = await Cli.Cli.Run(["score", "--root", Root, "--answers", Temp()], new StringWriter(), e);
        Assert.Equal(1, code);
    }
}
