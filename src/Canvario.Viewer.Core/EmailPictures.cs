namespace Canvario.Viewer;

/// <summary>The picture files "Copy for email" leaves for the pasted message to pull in. They show a customer's page, so they do not stay: removed after an hour while the viewer is open, and, when it closes, anything older than ten minutes.
/// WHY ten minutes and not "all": the clipboard still points at the newest file, so a paste a moment after closing the viewer must still work.
/// INVARIANT: only .png files in the one folder, never a link, and a file in use is left for the next time.</summary>
public static class EmailPictures
{
    public static readonly TimeSpan KeepWhileOpen = TimeSpan.FromHours(1);
    public static readonly TimeSpan KeepAfterClose = TimeSpan.FromMinutes(10);

    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Canvario", "EmailPictures");

    /// <summary>Deletes the .png files older than <paramref name="keep"/>; returns how many went. Never throws.</summary>
    public static int Purge(string folder, DateTime nowUtc, TimeSpan keep)
    {
        var removed = 0;
        try
        {
            if (!Directory.Exists(folder)) return 0;
            foreach (var file in Directory.GetFiles(folder, "*.png"))
            {
                try
                {
                    if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) continue;
                    if (nowUtc - File.GetLastWriteTimeUtc(file) < keep) continue;
                    File.Delete(file);
                    removed++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* in use: next time */ }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* folder not readable: nothing to do */ }
        return removed;
    }
}
