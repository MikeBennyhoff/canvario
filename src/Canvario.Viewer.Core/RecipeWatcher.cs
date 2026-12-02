namespace Canvario.Viewer;

/// <summary>Raises Changed shortly after the recipe file (or the sources.json beside it) is written, created, renamed or deleted.
/// A burst of events (editors write a temp file and rename it) becomes one call after a quiet moment.
/// INVARIANT: one folder, no subfolders; only those two files count.
/// SEE: docs/decisions/canvario.md.</summary>
public sealed class RecipeWatcher : IDisposable
{
    private readonly FileSystemWatcher _watcher;
    private readonly Timer _timer;
    private readonly TimeSpan _quiet;
    private readonly string _recipeName;
    private int _disposed;

    public event Action? Changed;

    public RecipeWatcher(string recipePath, TimeSpan? quietPeriod = null)
    {
        var full = Path.GetFullPath(recipePath);
        _recipeName = Path.GetFileName(full);
        _quiet = quietPeriod ?? TimeSpan.FromMilliseconds(500);
        _timer = new Timer(_ => Fire(), null, Timeout.Infinite, Timeout.Infinite);
        _watcher = new FileSystemWatcher(Path.GetDirectoryName(full)!)
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.CreationTime,
            IncludeSubdirectories = false,
        };
        _watcher.Changed += (_, e) => Touch(e.Name);
        _watcher.Created += (_, e) => Touch(e.Name);
        _watcher.Deleted += (_, e) => Touch(e.Name);
        _watcher.Renamed += (_, e) => { Touch(e.Name); Touch(e.OldName); };
        _watcher.EnableRaisingEvents = true;
    }

    private void Touch(string? name)
    {
        if (Volatile.Read(ref _disposed) != 0 || name is null) return;
        if (!name.Equals(_recipeName, StringComparison.OrdinalIgnoreCase) && !name.Equals("sources.json", StringComparison.OrdinalIgnoreCase)) return;
        try { _timer.Change(_quiet, Timeout.InfiniteTimeSpan); } catch (ObjectDisposedException) { /* closing */ }
    }

    private void Fire()
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        try { Changed?.Invoke(); } catch { /* a listener must never break watching */ }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _watcher.Dispose();
        _timer.Dispose();
    }
}
