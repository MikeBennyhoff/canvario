namespace Canvario.Viewer;

public enum ViewerActionKind { NoChange, ShowNow, NewVersion, Error, ClearMessages }

/// <param name="Result">The load the action is about (ShowNow carries the page to show).</param>
public sealed record ViewerAction(ViewerActionKind Kind, LoadResult? Result = null);

/// <summary>Decides what the window does each time the file is read: show it, offer a new version, show an error, or nothing.
/// INVARIANT: a new valid version never replaces a shown page by itself; it waits behind a banner until the reader accepts.
/// INVARIANT: a bad version never replaces the page; the last good page stays. Pure: no window, no file, no clock.
/// SEE: docs/decisions/canvario.md.</summary>
public sealed class ViewerState
{
    private string? _shownHash;
    private LoadResult? _pending;
    private bool _hasError;
    private string? _errorHash;

    public bool HasPendingVersion => _pending is not null;
    public bool HasError => _hasError;
    public string? ShownHash => _shownHash;

    /// <summary>Forget everything (a different file was opened).</summary>
    public void Reset()
    {
        _shownHash = null;
        _pending = null;
        _hasError = false;
        _errorHash = null;
    }

    public ViewerAction OnLoaded(LoadResult r)
    {
        if (!r.Ok)
        {
            var same = _hasError && _errorHash == r.Hash;
            _hasError = true;
            _errorHash = r.Hash;
            return same ? new ViewerAction(ViewerActionKind.NoChange) : new ViewerAction(ViewerActionKind.Error, r);
        }

        var wasError = _hasError;
        _hasError = false;
        _errorHash = null;

        if (_shownHash is null)
        {
            _shownHash = r.Hash;
            _pending = null;
            return new ViewerAction(ViewerActionKind.ShowNow, r);
        }

        if (r.Hash == _shownHash)
        {
            var hadMessages = wasError || _pending is not null;
            _pending = null;
            return new ViewerAction(hadMessages ? ViewerActionKind.ClearMessages : ViewerActionKind.NoChange);
        }

        if (_pending?.Hash == r.Hash)
            return new ViewerAction(wasError ? ViewerActionKind.NewVersion : ViewerActionKind.NoChange);

        _pending = r;
        return new ViewerAction(ViewerActionKind.NewVersion, r);
    }

    /// <summary>The reader clicked Load: the waiting version becomes the shown one. Null when nothing is waiting.</summary>
    public LoadResult? Accept()
    {
        if (_pending is null) return null;
        var p = _pending;
        _shownHash = p.Hash;
        _pending = null;
        return p;
    }
}
