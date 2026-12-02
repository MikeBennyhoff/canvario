using System.Reflection;
using System.Text;

namespace Canvario.Viewer;

/// <summary>The text the viewer puts on the clipboard for an AI: the rules for writing a report, and the problems the viewer found.
/// INVARIANT: only text the person can already see (the file path, the problems on the red bar, the shipped instructions); never data rows, never the recipe's contents.
/// SEE: docs/ai-instructions.md (the shipped text), docs/decisions/canvario.md.</summary>
public static class AiText
{
    /// <summary>docs/ai-instructions.md, compiled into the viewer so it travels with the installer.</summary>
    public static string Instructions()
    {
        using var s = typeof(AiText).Assembly.GetManifestResourceStream("ai-instructions.md")
            ?? throw new InvalidOperationException("ai-instructions.md is not compiled into the viewer.");
        using var r = new StreamReader(s, Encoding.UTF8);
        return r.ReadToEnd().Replace("\r\n", "\n");
    }

    /// <summary>The instructions with the file the AI should edit named first.</summary>
    public static string InstructionsFor(string filePath) => "Report file: " + filePath + "\n\n" + Instructions();

    /// <summary>Everything an AI needs in ONE paste: the file, the person's request (when they picked one), what they selected and their note, the problems on the red bar (when there are any), then the rules.
    /// Each part is left out when there is nothing to say, so a plain paste is still just the file and the rules.</summary>
    public static string Everything(string filePath, IReadOnlyList<Selection> picks, string? note, IReadOnlyList<string> problems, string? request)
    {
        var sb = new StringBuilder();
        sb.Append("Report file: ").AppendLine(filePath);
        if (!string.IsNullOrWhiteSpace(request)) sb.Append("Request: ").AppendLine(request.Trim());
        var section = SelectionPicker.Section(picks, note);
        if (section.Length > 0) sb.AppendLine(section);
        if (problems.Count > 0)
        {
            sb.AppendLine("The Canvario viewer could not accept the file as it is. Fix it and save it; the viewer then offers the new version.");
            sb.AppendLine("Problems:");
            foreach (var p in problems) sb.Append("- ").AppendLine(p.TrimStart('•', ' ').Trim());
        }
        sb.AppendLine();
        sb.Append(Instructions());
        return sb.ToString();
    }

    /// <summary>The words to give an AI that has the Data-Studio-MCP tools, to take this report from the file to a published page. It starts nothing; every step still waits for the person's yes.</summary>
    public static string PublishLine(string filePath) =>
        "Report file: " + filePath + Environment.NewLine +
        "Please import this Canvario report with import_canvas_recipe (preview first), tell me what it would save, and save it only after I say yes. " +
        "Then render it and publish it as a page, or schedule it, only when I ask for that step. Do not change the report file for this.";

    /// <summary>The words to give an AI that has the Data-Studio-MCP tools, to run this report on a schedule (daily, weekly or monthly). It starts nothing; the AI must preview and wait for a yes before it creates a schedule.</summary>
    public static string ScheduleLine(string filePath, string cadence)
    {
        var word = cadence.Trim().ToLowerInvariant() switch { "weekly" => "weekly", "monthly" => "monthly", _ => "daily" };
        return "Report file: " + filePath + Environment.NewLine +
            "Please import this Canvario report with import_canvas_recipe (preview first) and save it only after I say yes. " +
            "Then set it up to run " + word + " with create_canvas_schedule, tell me what it would do and who would receive it, and create the schedule only after I say yes. " +
            "Do not change the report file for this.";
    }

    /// <summary>The red-bar problems, with the file, as a request an AI can act on at once.</summary>
    public static string ErrorsFor(string filePath, IReadOnlyList<string> problems)
    {
        var sb = new StringBuilder();
        sb.Append("Report file: ").AppendLine(filePath);
        sb.AppendLine("The Canvario viewer could not accept this report. Fix the file and save it; the viewer then offers the new version.");
        sb.AppendLine("Problems:");
        foreach (var p in problems) sb.Append("- ").AppendLine(p.TrimStart('•', ' ', '•').Trim());
        return sb.ToString().TrimEnd();
    }
}
