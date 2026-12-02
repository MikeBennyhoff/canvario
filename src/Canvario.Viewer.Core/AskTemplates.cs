namespace Canvario.Viewer;

/// <summary>Sentences a person can start from when asking an AI for a change. Plain text only: picking one copies it, with the file, the selection and the rules, to the clipboard.
/// NEVER: sent anywhere by the viewer; there is no chat in the app.</summary>
public static class AskTemplates
{
    public static IReadOnlyList<string> All { get; } =
    [
        "Make the selected bar yellow.",
        "Sort the selected chart from largest to smallest.",
        "Show only the top 5 in the selected chart.",
        "Add a KPI above the selected chart that shows the total.",
        "Change the title of the report to: ",
        "Add a short note under the selected block that says: ",
        "Highlight the largest bar in red and explain why in the note.",
        "Explain in one sentence what this report shows, then suggest one improvement.",
        "Fix the problems listed above.",
    ];
}
