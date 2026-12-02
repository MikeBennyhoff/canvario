using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace Canvario.Viewer.Windows;

/// <summary>The window: shows one report, offers new versions behind a banner, keeps the last good page when a save is bad, keeps a history you can revert from.
/// INVARIANT: the recipe file is untrusted; the page viewer is locked down by ViewerLockdown. Decisions come from Canvario.Viewer.Core.
/// Command line: Canvario [recipe.json] [--pdf out.pdf] [--selftest result.json]; the last two do their job and exit.
/// SEE: docs/decisions/canvario.md.</summary>
public partial class MainWindow : Window
{
    private readonly ViewerState _state = new();
    private ViewerSettings _settings = ViewerSettings.Load();
    private RecipeWatcher? _watcher;
    private RecipeHistory? _history;
    private List<HistoryEntry> _entries = [];
    private LoadResult? _lastSeen;
    private string? _path;
    private bool _webReady;
    private CoreWebView2Environment? _env;
    private TaskCompletionSource<bool>? _navDone;
    private string? _pdfOut;
    private string? _pngOut, _htmlOut;   // --png out.png [--width N] and --html out.html: save and exit, for scripts and for the smoke test
    private int _pngWidth;
    private string _codeBaseHash = "";      // fingerprint of the file as the editor loaded it; a save is refused if the file no longer has it
    private string? _codeBaseText;
    private bool _codeBaseOk;
    private bool _codeDirty;
    private bool _loadingCode;

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => Canvario.Ui.Palette.ApplyFrame(this, mica: false);
        if (_settings.Width is > 300 && _settings.Height is > 200)
        {
            Width = _settings.Width.Value;
            Height = _settings.Height.Value;
            if (_settings.Left is { } l && _settings.Top is { } t
                && l > SystemParameters.VirtualScreenLeft - 50 && t > SystemParameters.VirtualScreenTop - 50
                && l < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100
                && t < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 100)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = l;
                Top = t;
            }
        }
        Loaded += async (_, _) => await StartAsync();
        Closing += (_, _) => { EmailPictures.Purge(EmailPictures.DefaultFolder, DateTime.UtcNow, EmailPictures.KeepAfterClose); SaveSettings(); if (_path is not null) SelectionFile.Write(_path, [], null); };   // a selection file left behind would describe a window that is gone
        PreviewKeyDown += OnKey;
        RebuildRecentMenu();
        WireToggles();
        AutoLoadMenu.IsChecked = _settings.AutoLoad;
        BuildExamplesMenu();
        BuildShareMenus();
    }

    private async Task StartAsync()
    {
        string? file = null, selfTest = null;
        var argv = Environment.GetCommandLineArgs().Skip(1).ToList();
        for (var i = 0; i < argv.Count; i++)
        {
            if (argv[i] == "--pdf" && i + 1 < argv.Count) _pdfOut = argv[++i];
            else if (argv[i] == "--findtest" && i + 2 < argv.Count) { _findTestOut = argv[++i]; _findTestQueries = argv[++i]; }
            else if (argv[i] == "--emailtest" && i + 1 < argv.Count) _emailTestOut = argv[++i];
            else if (argv[i] == "--noticetest" && i + 1 < argv.Count) _noticeTestOut = argv[++i];
            else if (argv[i] == "--png" && i + 1 < argv.Count) _pngOut = argv[++i];
            else if (argv[i] == "--html" && i + 1 < argv.Count) _htmlOut = argv[++i];
            else if (argv[i] == "--width" && i + 1 < argv.Count && int.TryParse(argv[i + 1], out var wpx)) { _pngWidth = PngWidths.All.Contains(wpx) ? wpx : 0; i++; }
            else if (argv[i] == "--selftest" && i + 1 < argv.Count) selfTest = argv[++i];
            else if (argv[i] == "--selecttest" && i + 1 < argv.Count) _selectTestOut = argv[++i];
            else if (argv[i] == "--requeststest" && i + 2 < argv.Count) { _requestsTestOut = argv[++i]; _requestsTestFile = argv[++i]; }
            else if (file is null && File.Exists(argv[i])) file = argv[i];
        }

        try
        {
            var dataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Canvario", "WebView2");
            _env = await CoreWebView2Environment.CreateAsync(null, dataFolder);
            await Web.EnsureCoreWebView2Async(_env);
            ViewerLockdown.Apply(Web.CoreWebView2, _env);
            StopPageTakingDrops();
            Web.NavigationCompleted += (_, e) => _navDone?.TrySetResult(e.IsSuccess);
            _webReady = true;
        }
        catch (Exception ex)
        {
            ShowError("The page viewer (Microsoft Edge WebView2) could not start: " + ex.Message);
            if (selfTest is not null || (_pdfOut ?? _pngOut ?? _htmlOut) is not null) Application.Current.Shutdown(1);
            return;
        }

        if (selfTest is not null)
        {
            Application.Current.Shutdown(await LiveChecks.RunAsync(Web, selfTest));
            return;
        }

        if (_requestsTestOut is not null && _requestsTestFile is not null) { Application.Current.Shutdown(RunRequestsTest(_requestsTestOut, _requestsTestFile) ? 0 : 1); return; }

        var start = file ?? ((_pdfOut ?? _pngOut ?? _htmlOut) is null && _settings.LastFile is { } last && File.Exists(last) ? last : null);
        if (start is null)
        {
            if ((_pdfOut ?? _pngOut ?? _htmlOut) is not null) Application.Current.Shutdown(1);
            else ShowPage(Welcome, null);
            return;
        }
        OpenFile(start);
    }

    private void OpenFile(string path)
    {
        if (SavedPage.LooksLikePageFile(path)) { OpenSavedPage(path); return; }
        _watcher?.Dispose();
        if (_picks.Count > 0) _ = ClearSelectionAsync();   // another file: its blocks are not the ones that were picked
        _path = Path.GetFullPath(path);
        _state.Reset();
        _undo.Reset();
        UpdateEditMenu();
        _lastSeen = null;
        HideMessages();
        _settings = _settings.WithRecent(_path);
        RebuildRecentMenu();
        if (ReportsMenu.IsChecked) FillReports();
        _history = new RecipeHistory(_path);
        RefreshHistoryList();
        _watcher = new RecipeWatcher(_path);
        _watcher.Changed += () => Dispatcher.InvokeAsync(async () => await RefreshAsync());
        PathText.Text = _path;
        StatusText.Text = "";
        _codeDirty = false;
        _ = RefreshAsync();
    }

    /// <summary>Opens a saved page read only: nothing is watched, nothing is saved, and the bar says it is a past copy.</summary>
    private void OpenSavedPage(string path)
    {
        if (!_webReady) return;
        string full, text;
        try
        {
            full = Path.GetFullPath(path);
            var info = new FileInfo(full);
            text = info.Length > SavedPage.MaxBytes ? "" : File.ReadAllText(full);
            if (SavedPage.Problem(info.Length, text) is { } problem) { ShowError(problem); return; }
            _watcher?.Dispose();
            _watcher = null;
            if (_picks.Count > 0) _ = ClearSelectionAsync();
            _path = null;              // not a report: every report-only command says "Open a report first"
            _history = null;
            _state.Reset();
            _lastSeen = null;
            _codeDirty = false;
            PathText.Text = full;
            ShowPage(text, null);
            Title = Path.GetFileNameWithoutExtension(full) + " (saved page) — Canvario";
            WarnText.Text = SavedPage.Notice(info.LastWriteTime);
            WarnBar.Visibility = Visibility.Visible;
            StatusText.Text = "";
            if (_noticeTestOut is not null) { var o = _noticeTestOut; _noticeTestOut = null; File.WriteAllText(o, WarnText.Text); Application.Current.Shutdown(0); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowError("The page could not be read: " + ex.Message); }
    }

    private async Task RefreshAsync()
    {
        if (_path is null || !_webReady) return;
        var result = await RecipeLoader.LoadAsync(_path);
        _lastSeen = result;
        if (result.Text is not null && _history?.Record(result.Text, result.Hash, result.Ok) is not null) { /* a new version was kept */ }
        if (result.Text is not null) { _undo.Seen(result.Text); UpdateEditMenu(); }
        var action = _state.OnLoaded(result);
        switch (action.Kind)
        {
            case ViewerActionKind.ShowNow:
                ShowPage(result.Html!, result);
                break;
            case ViewerActionKind.NewVersion:
                ErrorBar.Visibility = Visibility.Collapsed;
                // INVARIANT: only a VALID new version is ever auto-loaded (a bad one is the Error case below and never replaces the page); off by default.
                if (_settings.AutoLoad && _state.Accept() is { } auto) ShowPage(auto.Html!, auto);
                else
                {
                    var what = RecipeDiff.Summarize(_shownText, result.Text);
                    BannerText.Text = "A new version of this report is available." + (what is null ? "" : " " + char.ToUpperInvariant(what[0]) + what[1..] + ".");
                    Banner.Visibility = Visibility.Visible;
                }
                break;
            case ViewerActionKind.Error:
                ShowError(string.Join(Environment.NewLine, result.Problems.Select(p => "• " + p)) + Environment.NewLine + "The last good version is still shown.");
                break;
            case ViewerActionKind.ClearMessages:
                HideMessages();
                break;
        }
        UpdateChip();
        RefreshHistoryList();
        SyncCode();

        if (_noticeTestOut is not null && action.Kind == ViewerActionKind.ShowNow) { var o = _noticeTestOut; _noticeTestOut = null; File.WriteAllText(o, WarnText.Text ?? ""); Application.Current.Shutdown(0); return; }
        if (_emailTestOut is not null && action.Kind == ViewerActionKind.ShowNow) { var o = _emailTestOut; _emailTestOut = null; await RunEmailTestAsync(o); return; }
        if (_findTestOut is not null && _findTestQueries is not null && action.Kind == ViewerActionKind.ShowNow) { var o = _findTestOut; _findTestOut = null; await RunFindTestAsync(o, _findTestQueries); return; }
        if (_selectTestOut is not null && action.Kind == ViewerActionKind.ShowNow) { var o = _selectTestOut; _selectTestOut = null; await RunSelectTestAsync(o); return; }
        if (_pdfOut is not null && action.Kind == ViewerActionKind.ShowNow) await ExportAndExitAsync(_pdfOut);
        else if (_pngOut is not null && action.Kind == ViewerActionKind.ShowNow) await ExportPictureAndExitAsync(_pngOut, _pngWidth, isHtml: false);
        else if (_htmlOut is not null && action.Kind == ViewerActionKind.ShowNow) await ExportPictureAndExitAsync(_htmlOut, 0, isHtml: true);
        else if ((_pdfOut ?? _pngOut ?? _htmlOut) is not null && action.Kind == ViewerActionKind.Error) Application.Current.Shutdown(1);
    }

    private void ShowPage(string html, LoadResult? result)
    {
        HideMessages();
        _navDone = new TaskCompletionSource<bool>();
        if (_picks.Count > 0) _ = ReselectAfterLoadAsync(_navDone.Task);   // a new page: the old elements are gone, so look for the same block, bar or row by name
        Web.NavigateToString(html);
        _shownHtml = html;
        Title = result?.Title is { Length: > 0 } t ? $"{t} — Canvario" : "Canvario – The Open Canvas Editor";
        _shownText = result?.Text;
        StatusChip.ToolTip = result is { } drawn && (drawn.DrawMs > 0 || drawn.HtmlChars > 0)
            ? $"Drew in {drawn.DrawMs / 1000.0:0.0} s, page {Math.Max(1, drawn.HtmlChars / 1024):N0} KB"
            : null;

        var lines = new List<string>();
        if (result is { Warnings.Count: > 0 }) { lines.Add("Not used (check the spelling):"); lines.AddRange(result.Warnings.Select(w => "• " + w)); }
        if (result?.Notes is { Count: > 0 } notes) { lines.Add("Drawn differently from what the file asked, or empty:"); lines.AddRange(notes.Select(n => "• " + n)); }
        if (_path is not null && ExportNotice.For(_path, DateTime.UtcNow) is { } notice) lines.Add(notice.Text);   // customer data on disk is always said out loud
        if (lines.Count > 0)
        {
            WarnText.Text = string.Join(Environment.NewLine, lines);
            WarnBar.Visibility = Visibility.Visible;
        }
    }

    private string? _shownText;   // the text of the report file as drawn on the page now: what the blue bar compares a new version with, and where a selection's source is read from

    private void UpdateSourceText() =>
        SourceText.Text = _selection is { } s && _shownText is not null && NumberSource.Describe(_shownText, s.BlockId) is { } how ? "Where this number comes from: " + how : "";

    private void ShowError(string text)
    {
        ErrorText.Text = text;
        ErrorBar.Visibility = Visibility.Visible;
        // each problem that points somewhere in the file gets a link that opens the code at that line
        ProblemJumps.Children.Clear();
        var fileText = _lastSeen?.Text ?? "";
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(l => l.StartsWith('•')).Take(6))
        {
            if (ProblemTarget.LineFor(line, fileText) is not { } n) continue;
            var label = line.TrimStart('•', ' ');
            var jump = new Button { Content = $"Go to line {n}: " + (label.Length > 48 ? label[..48] + "…" : label), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 6, 4) };
            jump.Click += (_, _) => GoToLine(n);
            ProblemJumps.Children.Add(jump);
        }
        UpdateChip();
    }

    private void HideMessages()
    {
        Banner.Visibility = Visibility.Collapsed;
        ErrorBar.Visibility = Visibility.Collapsed;
        WarnBar.Visibility = Visibility.Collapsed;
        UpdateChip();
    }

    /// <summary>The state of the report in one word, read from what the coloured bars already show; it decides nothing.</summary>
    private void UpdateChip()
    {
        var chip = ChipState.For(_path is not null, ErrorBar.Visibility == Visibility.Visible, _lastSeen?.Problems.Count ?? 0, Banner.Visibility == Visibility.Visible);
        var (back, fore) = Canvario.Ui.Palette.Chip(chip.Kind switch { ChipKind.NoReport => "none", ChipKind.Problems => "problems", ChipKind.NewVersion => "new", _ => "ok" });
        StatusChipText.Text = chip.Text;
        StatusChipText.Foreground = Brush(fore);
        StatusChip.Background = Brush(back);
    }

    private static System.Windows.Media.SolidColorBrush Brush(string hex) =>
        new((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));

    // ---- drag a report file onto the window ----

    /// <summary>The WPF control does not expose its controller, so it is read from the control's private field. If a newer WebView2 renames it, drops simply go to the page, which refuses them (the lockdown allows no navigation), and opening by menu still works.</summary>
    private void StopPageTakingDrops()
    {
        try
        {
            var field = typeof(Microsoft.Web.WebView2.Wpf.WebView2).GetField("_coreWebView2Controller", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (field?.GetValue(Web) is CoreWebView2Controller controller) controller.AllowExternalDrop = false;
        }
        catch (Exception) { /* cosmetic convenience only */ }
    }

    private static string? DroppedReport(DragEventArgs e) =>
        e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files
        && (files[0].EndsWith(".json", StringComparison.OrdinalIgnoreCase) || SavedPage.LooksLikePageFile(files[0])) && File.Exists(files[0]) ? files[0] : null;

    private void OnDragOverFile(object sender, DragEventArgs e)
    {
        e.Effects = DroppedReport(e) is null ? DragDropEffects.None : DragDropEffects.Copy;
        e.Handled = true;
    }

    private void OnDropFile(object sender, DragEventArgs e)
    {
        if (DroppedReport(e) is { } file) OpenFile(file);
        else StatusText.Text = "Drop a report file (.json) or a saved page (.html) to open it.";
        e.Handled = true;
    }

    // ---- history ----

    private void RefreshHistoryList()
    {
        _entries = _history?.List().ToList() ?? [];
        var shown = _state.ShownHash is { Length: >= 12 } h ? h[..12] : null;
        HistoryList.Items.Clear();
        foreach (var e in _entries)
        {
            var when = e.SavedUtc.ToLocalTime().ToString("HH:mm:ss");
            var state = e.Ok ? "good" : "had problems";
            var mark = e.Hash12 == shown ? "   (showing)" : "";
            HistoryList.Items.Add($"{when}   {state}   {e.Bytes:N0} bytes{mark}");
        }
        RevertButton.IsEnabled = HistoryList.SelectedIndex >= 0;
    }

    private void OnHistorySelected(object sender, SelectionChangedEventArgs e)
    {
        RevertButton.IsEnabled = HistoryList.SelectedIndex >= 0;
        // what would change if this version were put back: the chosen version against the file as it is now
        DiffBox.Text = "";
        if (_history is null || _lastSeen?.Text is not { } now || HistoryList.SelectedIndex < 0 || HistoryList.SelectedIndex >= _entries.Count) return;
        try { DiffBox.Text = RecipeDiff.Lines(_history.ReadContent(_entries[HistoryList.SelectedIndex]), now); }
        catch (IOException) { DiffBox.Text = "That version could not be read."; }
    }

    private async void OnRevert(object sender, RoutedEventArgs e)
    {
        if (_history is null || _lastSeen is null || HistoryList.SelectedIndex < 0 || HistoryList.SelectedIndex >= _entries.Count) return;
        var result = _history.Revert(_entries[HistoryList.SelectedIndex], _lastSeen.Hash, _lastSeen.Text, _lastSeen.Ok);
        StatusText.Text = result.Message;
        if (!result.Done)
        {
            MessageBox.Show(this, result.Message, "Canvario", MessageBoxButton.OK, MessageBoxImage.Information);
            await RefreshAsync();
            return;
        }
        await RefreshAsync();
        // The person chose this version on purpose, so show it now instead of making them click the banner as well.
        if (_state.HasPendingVersion && _state.Accept() is { } accepted) ShowPage(accepted.Html!, accepted);
        RefreshHistoryList();
    }

    private void OnToggleHistory(object sender, RoutedEventArgs e) => HistoryPanel.Visibility = HistoryMenu.IsChecked ? Visibility.Visible : Visibility.Collapsed;

    // ---- code panel: path copy, view, edit, copy ----

    private static bool CopyToClipboard(string text)
    {
        try { Clipboard.SetText(text); return true; }
        catch (System.Runtime.InteropServices.ExternalException) { return false; }   // another program holds the clipboard; the person can try again
    }

    private void OnCopyPath(object sender, RoutedEventArgs e)
    {
        if (_path is null) { StatusText.Text = "No report is open."; return; }
        StatusText.Text = CopyToClipboard(_path) ? "Path copied." : "The path could not be copied. Try again.";
    }

    private void OnCopyCode(object sender, RoutedEventArgs e) =>
        StatusText.Text = CopyToClipboard(CodeBox.Text) ? "Code copied." : "The code could not be copied. Try again.";

    private void OnToggleCode(object sender, RoutedEventArgs e)
    {
        CodePanel.Visibility = CodeMenu.IsChecked ? Visibility.Visible : Visibility.Collapsed;
        if (CodeMenu.IsChecked) LoadCodeFromFile();
    }

    private void OnCodeChanged(object sender, TextChangedEventArgs e)
    {
        if (_loadingCode) return;
        _codeDirty = true;
        SetSaveEnabled(_path is not null && _lastSeen is not null);
        ScheduleCodeCheck();
    }

    private void SetSaveEnabled(bool on) => CodeSaveButton.IsEnabled = SaveButton.IsEnabled = on;

    // ---- live check of the code box: debounced, same verdict the file would get, never draws ----

    private readonly System.Windows.Threading.DispatcherTimer _codeCheckTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private int _codeCheckRun;

    private void ScheduleCodeCheck()
    {
        _codeCheckTimer.Stop();
        _codeCheckTimer.Tick -= OnCodeCheckTick;
        _codeCheckTimer.Tick += OnCodeCheckTick;
        _codeCheckTimer.Start();
    }

    private async void OnCodeCheckTick(object? sender, EventArgs e)
    {
        _codeCheckTimer.Stop();
        await RunCodeCheckAsync();
    }

    private async Task RunCodeCheckAsync()
    {
        if (CodePanel.Visibility != Visibility.Visible) return;
        var run = ++_codeCheckRun;
        var result = await CodeCheck.RunAsync(CodeBox.Text);
        if (run != _codeCheckRun) return;   // the person kept typing; a newer check is on its way
        _checkLine = result.Line;
        CodeCheckText.Text = result.Summary + (result.Line is { } ln ? $"  (click to go to line {ln})" : "");
        CodeCheckBorder.Cursor = result.Line is null ? Cursors.Arrow : Cursors.Hand;
        var (fore, back) = result.Ok
            ? (result.Warnings.Count > 0 ? ("#FF6B4E00", "#FFFFF6DD") : ("#FF1B6E2E", "#FFE3F4E7"))
            : ("#FF8A1C1C", "#FFFDE7E7");
        CodeCheckText.Foreground = Brush(fore);
        CodeCheckBorder.Background = Brush(back);
    }

    private int? _checkLine;

    /// <summary>Click the live-check message to put the cursor on the line it names.</summary>
    private void OnCodeCheckClick(object sender, MouseButtonEventArgs e)
    {
        if (_checkLine is { } line) GoToLine(line);
    }

    private void OnCodeReload(object sender, RoutedEventArgs e) => LoadCodeFromFile();

    /// <summary>Puts the file as last read into the editor and drops unsaved typing; the person asked for that (opening the panel or Reload from file).</summary>
    private void LoadCodeFromFile()
    {
        _loadingCode = true;
        _codeBaseHash = _lastSeen?.Hash ?? "";
        _codeBaseText = _lastSeen?.Text;
        _codeBaseOk = _lastSeen?.Ok ?? false;
        CodeBox.Text = _lastSeen?.Text ?? "";
        _loadingCode = false;
        _codeDirty = false;
        SetSaveEnabled(false);
        CodeNote.Text = _lastSeen is null ? "No report is open." : "";
        _ = RunCodeCheckAsync();
    }

    /// <summary>After every read of the file: an untouched editor follows the file; one with unsaved typing is left alone and warns that the file moved on.</summary>
    private void SyncCode()
    {
        if (CodePanel.Visibility != Visibility.Visible || _lastSeen is null) return;
        if (!_codeDirty) LoadCodeFromFile();
        else if (_lastSeen.Hash != _codeBaseHash)
            CodeNote.Text = "The file changed on disk since you started editing (an AI or another program saved it). Saving here would be refused: copy what you need, then choose Reload from file.";
    }

    private async void OnCodeSave(object sender, RoutedEventArgs e)
    {
        if (_history is null || _path is null || !_codeDirty) return;
        var result = _history.SaveEdit(CodeBox.Text, _codeBaseHash, _codeBaseText, _codeBaseOk);
        StatusText.Text = result.Message;
        if (!result.Done)
        {
            CodeNote.Text = result.Message;
            return;
        }
        CodeNote.Text = "";
        _codeDirty = false;
        await RefreshAsync();
        // The person typed this themselves, so show it now (if it is a valid report) instead of making them click the banner as well.
        if (_state.HasPendingVersion && _state.Accept() is { } accepted) ShowPage(accepted.Html!, accepted);
        RefreshHistoryList();
        LoadCodeFromFile();
        if (_lastSeen is { Ok: false })
            CodeNote.Text = "Saved, but the report has problems, so the page still shows the last good version. The problems are listed above the page.";
    }

    // ---- select an area: the browser's own element picker and highlight, driven from here; page scripts stay off ----

    private Selection? _selection;                       // the newest pick: the one that is outlined and pictured
    private readonly List<Selection> _picks = [];        // everything picked (Add another); Copy for AI lists them all
    private bool _adding;                                // the next pick is added instead of replacing
    private bool _selectHooked;

    private const string HoverStyle = """{"showInfo":false,"showStyles":false,"showRulers":false,"showAccessibilityInfo":false,"contentColor":{"r":255,"g":200,"b":0,"a":0.22},"borderColor":{"r":255,"g":160,"b":0,"a":1}}""";
    private const string PickedStyle = """{"showInfo":false,"showStyles":false,"showRulers":false,"showAccessibilityInfo":false,"contentColor":{"r":255,"g":140,"b":0,"a":0.20},"borderColor":{"r":230,"g":90,"b":0,"a":1}}""";

    private Task<string> Cdp(string method, string json = "{}") => Web.CoreWebView2.CallDevToolsProtocolMethodAsync(method, json);

    private async void OnToggleSelect(object sender, RoutedEventArgs e)
    {
        if (!_webReady) { SelectMenu.IsChecked = false; return; }
        if (SelectMenu.IsChecked) await StartSelectingAsync();
        else await StopSelectingAsync(clear: false);
    }

    private async Task StartSelectingAsync()
    {
        try
        {
            await Cdp("DOM.enable");
            await Cdp("Overlay.enable");
            if (!_selectHooked)
            {
                Web.CoreWebView2.GetDevToolsProtocolEventReceiver("Overlay.inspectNodeRequested").DevToolsProtocolEventReceived += async (_, a) =>
                {
                    using var p = System.Text.Json.JsonDocument.Parse(a.ParameterObjectAsJson);
                    var id = p.RootElement.TryGetProperty("backendNodeId", out var b) ? b.GetInt64() : -1;
                    await Dispatcher.InvokeAsync(async () => await OnPickedAsync(id));
                };
                _selectHooked = true;
            }
            await Cdp("Overlay.setInspectMode", $$"""{"mode":"searchForNode","highlightConfig":{{HoverStyle}}}""");
            SelectBar.Visibility = Visibility.Visible;
            SelectText.Text = _selection is null ? "Click a bar, a number, a table row or a block on the page." : SelectionPicker.Describe(_selection);
        }
        catch (Exception ex)
        {
            SelectMenu.IsChecked = false;
            StatusText.Text = "Select an area could not start: " + ex.Message;
        }
    }

    private async Task StopSelectingAsync(bool clear)
    {
        try { await Cdp("Overlay.setInspectMode", """{"mode":"none","highlightConfig":{}}"""); } catch (Exception) { /* the page may be gone */ }
        if (clear) await ClearSelectionAsync();
        else if (_selection is null) SelectBar.Visibility = Visibility.Collapsed;
        SelectMenu.IsChecked = false;
    }

    private async Task OnPickedAsync(long backendNodeId)
    {
        try
        {
            var tree = await Cdp("DOM.getDocument", """{"depth":-1,"pierce":false}""");
            var picked = SelectionPicker.Pick(tree, backendNodeId);
            await Cdp("Overlay.setInspectMode", """{"mode":"none","highlightConfig":{}}""");
            SelectMenu.IsChecked = false;
            if (picked is null)
            {
                SelectText.Text = "That is not part of a report block. Choose View > Select an area and click a bar, a row or a block.";
                return;
            }
            if (!_adding) _picks.Clear();
            _adding = false;
            _picks.Add(picked);
            _selection = picked;
            await Cdp("Overlay.highlightNode", $$"""{"highlightConfig":{{PickedStyle}},"backendNodeId":{{picked.HighlightBackendNodeId}}}""");
            SelectText.Text = DescribePicks();
            UpdateSourceText();
            PersistSelection();
            CopyForAiButton.IsEnabled = CopyPictureButton.IsEnabled = AddAnotherButton.IsEnabled = true;
            SelectBar.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            SelectText.Text = "The selection failed: " + ex.Message;
        }
    }

    private string DescribePicks() =>
        _picks.Count <= 1 ? SelectionPicker.Describe(_picks[0]) : $"{_picks.Count} parts selected. Newest: " + SelectionPicker.Describe(_picks[^1]).Replace("Selected: ", "");

    private async void OnAddAnother(object sender, RoutedEventArgs e)
    {
        _adding = true;
        SelectMenu.IsChecked = true;
        await StartSelectingAsync();
        SelectText.Text = DescribePicks() + "   Click the next one.";
    }

    /// <summary>After the page was drawn again (a new version): put the picks back on the same block, bar, point or row, found by the block id and the label the page shows.</summary>
    private async Task ReselectAfterLoadAsync(Task<bool> navigated)
    {
        var old = _picks.ToList();
        try
        {
            if (!await navigated) { await ClearSelectionAsync(); return; }
            await Cdp("DOM.enable");
            var tree = await Cdp("DOM.getDocument", """{"depth":-1,"pierce":false}""");
            var found = old.Select(o => SelectionPicker.Find(tree, o)).OfType<Selection>().ToList();
            if (found.Count == 0)
            {
                await ClearSelectionAsync();
                StatusText.Text = old.Count == 1 ? "The part you selected is no longer in the report." : "None of the selected parts are in the report any more.";
                return;
            }
            _picks.Clear();
            _picks.AddRange(found);
            _selection = found[^1];
            await Cdp("Overlay.highlightNode", $$"""{"highlightConfig":{{PickedStyle}},"backendNodeId":{{_selection.HighlightBackendNodeId}}}""");
            SelectText.Text = DescribePicks();
            UpdateSourceText();
            PersistSelection();
            if (found.Count < old.Count) StatusText.Text = $"{old.Count - found.Count} of the selected parts are no longer in the report.";
        }
        catch (Exception) { await ClearSelectionAsync(); }
    }

    private async Task ClearSelectionAsync()
    {
        _selection = null;
        _picks.Clear();
        _adding = false;
        NoteBox.Text = "";
        SourceText.Text = "";
        PersistSelection();   // an empty selection deletes the file
        AddAnotherButton.IsEnabled = false;
        CopyForAiButton.IsEnabled = CopyPictureButton.IsEnabled = false;
        SelectBar.Visibility = Visibility.Collapsed;
        try { await Cdp("Overlay.hideHighlight"); } catch (Exception) { /* nothing was drawn */ }
    }

    private async void OnClearSelection(object sender, RoutedEventArgs e) => await StopSelectingAsync(clear: true);

    private string? _selectTestOut;
    private string? _requestsTestOut, _requestsTestFile;

    /// <summary>Test hook: builds the requests window from a list file (as File > Open report requests does) and writes what it shows, so a real window proves the XAML and the list.</summary>
    private bool RunRequestsTest(string outFile, string listFile)
    {
        var entries = RequestList.Parse(File.ReadAllText(listFile), out var problem);
        if (entries is null) { File.WriteAllText(outFile, "refused: " + problem); return false; }
        string? opened = null;
        var win = new Windows.RequestsWindow(listFile, entries, p => opened = p);
        var text = win.FindName("DetailText") as System.Windows.Controls.TextBox;
        var items = (win.FindName("RequestsList") as System.Windows.Controls.ListBox)?.Items.Count ?? -1;
        File.WriteAllText(outFile, $"items={items}{Environment.NewLine}{text?.Text}{Environment.NewLine}opened={opened ?? "(not yet)"}");
        win.Close();
        return items == entries.Count;
    }

    /// <summary>--selecttest result.json report.json: starts Select, clicks the first bar through the browser's own input path, and writes what was selected. Exits 0 when a bar was selected and copied.</summary>
    private async Task RunSelectTestAsync(string outPath)
    {
        var steps = new List<string>();
        var ok = false;
        try
        {
            if (_navDone is not null) await _navDone.Task;
            SelectMenu.IsChecked = true;
            await StartSelectingAsync();
            steps.Add("select mode started");
            var tree = System.Text.Json.JsonDocument.Parse(await Cdp("DOM.getDocument", """{"depth":-1}"""));
            var rootId = tree.RootElement.GetProperty("root").GetProperty("nodeId").GetInt32();
            var q = System.Text.Json.JsonDocument.Parse(await Cdp("DOM.querySelector", $$"""{"nodeId":{{rootId}},"selector":"rect.rpt-chart-bar"}"""));
            var nodeId = q.RootElement.GetProperty("nodeId").GetInt32();
            var box = System.Text.Json.JsonDocument.Parse(await Cdp("DOM.getBoxModel", $$"""{"nodeId":{{nodeId}}}"""));
            var c = box.RootElement.GetProperty("model").GetProperty("content").EnumerateArray().Select(v => v.GetDouble()).ToArray();
            var cx = ((c[0] + c[4]) / 2).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var cy = ((c[1] + c[5]) / 2).ToString(System.Globalization.CultureInfo.InvariantCulture);
            steps.Add($"bar centre {cx},{cy}");
            foreach (var type in new[] { "mouseMoved", "mousePressed", "mouseReleased" })
            {
                var extra = type == "mouseMoved" ? "" : ",\"button\":\"left\",\"clickCount\":1";
                await Cdp("Input.dispatchMouseEvent", $$"""{"type":"{{type}}","x":{{cx}},"y":{{cy}}{{extra}}}""");
                await Task.Delay(150);
            }
            for (var i = 0; i < 30 && _selection is null; i++) await Task.Delay(100);
            if (_selection is null) steps.Add("nothing was selected");
            else
            {
                steps.Add("selected: " + SelectionPicker.Describe(_selection));
                var text = SelectionPicker.ForAi(_selection, _path ?? "");
                ok = _selection.PartLabel is not null && text.Contains(_selection.BlockId);
                var hl = await Cdp("DOM.getBoxModel", $$"""{"backendNodeId":{{_selection.HighlightBackendNodeId}}}""");
                steps.Add("outlined element has a box: " + hl.Contains("model"));
                OnCopyPicture(this, new RoutedEventArgs());
                await Task.Delay(800);
                steps.Add("status after copy picture: " + StatusText.Text);
                ok &= StatusText.Text == "Picture copied.";
                if (ok) ok = await SelectionFollowUpChecksAsync(steps);
            }
        }
        catch (Exception ex) { steps.Add("failed: " + ex.Message); }
        File.WriteAllText(outPath, System.Text.Json.JsonSerializer.Serialize(new { ok, steps }));
        Application.Current.Shutdown(ok ? 0 : 1);
    }

    /// <summary>Part of --selecttest: with one bar selected, adds a note and a second bar (Add another), checks the selection file beside the report and the text for an AI, then draws the page again
    /// (a new version) and checks the same two bars are selected again by their labels.</summary>
    private async Task<bool> SelectionFollowUpChecksAsync(List<string> steps)
    {
        var firstLabel = _selection!.PartLabel;
        NoteBox.Text = "too small";
        OnAddAnother(this, new RoutedEventArgs());
        await Task.Delay(400);
        var tree = System.Text.Json.JsonDocument.Parse(await Cdp("DOM.getDocument", """{"depth":-1}"""));
        var rootId = tree.RootElement.GetProperty("root").GetProperty("nodeId").GetInt32();
        var all = System.Text.Json.JsonDocument.Parse(await Cdp("DOM.querySelectorAll", $$"""{"nodeId":{{rootId}},"selector":"rect.rpt-chart-bar"}"""));
        var bars = all.RootElement.GetProperty("nodeIds").EnumerateArray().Select(n => n.GetInt32()).ToList();
        if (bars.Count < 2) { steps.Add("the report has fewer than two bars"); return false; }
        var box = System.Text.Json.JsonDocument.Parse(await Cdp("DOM.getBoxModel", $$"""{"nodeId":{{bars[1]}}}"""));
        var c = box.RootElement.GetProperty("model").GetProperty("content").EnumerateArray().Select(v => v.GetDouble()).ToArray();
        var cx = ((c[0] + c[4]) / 2).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var cy = ((c[1] + c[5]) / 2).ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var type in new[] { "mouseMoved", "mousePressed", "mouseReleased" })
        {
            var extra = type == "mouseMoved" ? "" : ",\"button\":\"left\",\"clickCount\":1";
            await Cdp("Input.dispatchMouseEvent", $$"""{"type":"{{type}}","x":{{cx}},"y":{{cy}}{{extra}}}""");
            await Task.Delay(150);
        }
        for (var i = 0; i < 30 && _picks.Count < 2; i++) await Task.Delay(100);
        steps.Add($"picks after Add another: {_picks.Count}");
        if (_picks.Count != 2) return false;

        var file = _path is null ? "" : SelectionFile.PathFor(_path);
        var fileText = File.Exists(file) ? File.ReadAllText(file) : "";
        steps.Add("selection file written: " + (fileText.Length > 0));
        var both = _picks.All(p => fileText.Contains(p.PartLabel ?? "?", StringComparison.Ordinal)) && fileText.Contains("too small");
        steps.Add("selection file has both parts and the note: " + both);
        var forAi = SelectionPicker.ForAi(_picks, _path ?? "", NoteBox.Text);
        steps.Add("text for an AI lists both and the note: " + (forAi.Contains("Selected parts (2)") && forAi.Contains("too small")));

        var before = _picks.Select(p => p.PartLabel).ToList();
        var oldNode = _selection!.HighlightBackendNodeId;
        ShowPage(_shownHtml!, _lastSeen);   // the page is drawn again, as when a new version is loaded
        for (var i = 0; i < 40 && (_selection is null || _selection.HighlightBackendNodeId == oldNode); i++) await Task.Delay(100);
        var after = _picks.Select(p => p.PartLabel).ToList();
        steps.Add($"after a redraw the same parts are selected again: {string.Join(" | ", after)}");
        var again = after.Count == 2 && before.SequenceEqual(after) && _selection!.HighlightBackendNodeId != oldNode;
        steps.Add("re-selected: " + again);
        _ = firstLabel;
        return both && forAi.Contains("Selected parts (2)") && forAi.Contains("too small") && again;
    }

    private void OnCopyForAi(object sender, RoutedEventArgs e)
    {
        if (_picks.Count == 0 || _path is null) return;
        StatusText.Text = CopyToClipboard(SelectionPicker.ForAi(_picks, _path, NoteBox.Text)) ? "Copied for AI." : "It could not be copied. Try again.";
    }

    private async void OnCopyPicture(object sender, RoutedEventArgs e)
    {
        if (_selection is null) return;
        try
        {
            using var box = System.Text.Json.JsonDocument.Parse(await Cdp("DOM.getBoxModel", $$"""{"backendNodeId":{{_selection.HighlightBackendNodeId}}}"""));
            var q = box.RootElement.GetProperty("model").GetProperty("border").EnumerateArray().Select(v => v.GetDouble()).ToArray();
            double x = new[] { q[0], q[2], q[4], q[6] }.Min(), y = new[] { q[1], q[3], q[5], q[7] }.Min();
            double w = new[] { q[0], q[2], q[4], q[6] }.Max() - x, h = new[] { q[1], q[3], q[5], q[7] }.Max() - y;
            using var lm = System.Text.Json.JsonDocument.Parse(await Cdp("Page.getLayoutMetrics"));
            var vv = lm.RootElement.GetProperty("cssVisualViewport");
            x += vv.GetProperty("pageX").GetDouble();
            y += vv.GetProperty("pageY").GetDouble();
            await Cdp("Overlay.hideHighlight"); // so the outline is not in the picture
            string shot;
            try
            {
                var clip = string.Create(System.Globalization.CultureInfo.InvariantCulture, $$$"""{"format":"png","captureBeyondViewport":true,"clip":{"x":{{{x}}},"y":{{{y}}},"width":{{{Math.Max(w, 1)}}},"height":{{{Math.Max(h, 1)}}},"scale":1}}""");
                using var r = System.Text.Json.JsonDocument.Parse(await Cdp("Page.captureScreenshot", clip));
                shot = r.RootElement.GetProperty("data").GetString() ?? "";
            }
            finally
            {
                await Cdp("Overlay.highlightNode", $$"""{"highlightConfig":{{PickedStyle}},"backendNodeId":{{_selection.HighlightBackendNodeId}}}""");
            }
            var bytes = Convert.FromBase64String(shot);
            var image = new System.Windows.Media.Imaging.BitmapImage();
            image.BeginInit();
            image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            image.StreamSource = new MemoryStream(bytes);
            image.EndInit();
            Clipboard.SetImage(image);
            StatusText.Text = "Picture copied.";
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or InvalidOperationException or KeyNotFoundException or FormatException or System.Text.Json.JsonException)
        {
            StatusText.Text = "The picture could not be copied: " + ex.Message;
        }
    }

    // ---- toolbar, copy for AI, auto-load, examples ----

    private void OnCodeToggleButton(object sender, RoutedEventArgs e) { CodeMenu.IsChecked = CodeToggle.IsChecked == true; OnToggleCode(sender, e); }
    private void OnSelectToggleButton(object sender, RoutedEventArgs e) { SelectMenu.IsChecked = SelectToggle.IsChecked == true; OnToggleSelect(sender, e); }
    private void OnHistoryToggleButton(object sender, RoutedEventArgs e) { HistoryMenu.IsChecked = HistoryToggle.IsChecked == true; OnToggleHistory(sender, e); }

    private void WireToggles()
    {
        // A menu item and its toolbar button are one switch: whichever changed (a click, a key, the code), the other follows.
        CodeMenu.Checked += (_, _) => CodeToggle.IsChecked = true;
        CodeMenu.Unchecked += (_, _) => CodeToggle.IsChecked = false;
        SelectMenu.Checked += (_, _) => SelectToggle.IsChecked = true;
        SelectMenu.Unchecked += (_, _) => SelectToggle.IsChecked = false;
        HistoryMenu.Checked += (_, _) => HistoryToggle.IsChecked = true;
        HistoryMenu.Unchecked += (_, _) => HistoryToggle.IsChecked = false;
    }

    private void OnCopyErrors(object sender, RoutedEventArgs e)
    {
        var lines = ErrorText.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(l => l.Length > 0).ToList();
        StatusText.Text = CopyToClipboard(AiText.ErrorsFor(_path ?? "(no file open)", lines)) ? "Problems copied for AI." : "It could not be copied. Try again.";
    }

    private void OnCopyInstructions(object sender, RoutedEventArgs e)
    {
        StatusText.Text = CopyToClipboard(EverythingFor(null)) ? CopiedWhat() : "It could not be copied. Try again.";
    }

    /// <summary>One paste: the file, a request when given, the current selection and note, the problems on the red bar when it is showing, and the rules.</summary>
    private string EverythingFor(string? request)
    {
        var problems = ErrorBar.Visibility == Visibility.Visible
            ? ErrorText.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(l => l.StartsWith('•')).ToList()
            : [];
        return AiText.Everything(_path ?? "(open a report first)", _picks, NoteBox.Text, problems, request);
    }

    private string CopiedWhat() =>
        "AI instructions copied" + (_picks.Count > 0 ? " with your selection" : "") + (ErrorBar.Visibility == Visibility.Visible ? " and the problems" : "") + ".";

    private void OnCopyPublishLine(object sender, RoutedEventArgs e)
    {
        if (_path is null) { StatusText.Text = "Open a report first."; return; }
        StatusText.Text = CopyToClipboard(AiText.PublishLine(_path)) ? "Publish line copied. Give it to an AI that has your Data-Studio-MCP tools." : "It could not be copied. Try again.";
    }

    private void OnCopyScheduleLine(object sender, RoutedEventArgs e)
    {
        if (_path is null) { StatusText.Text = "Open a report first."; return; }
        var cadence = (sender as MenuItem)?.Tag as string ?? "daily";
        StatusText.Text = CopyToClipboard(AiText.ScheduleLine(_path, cadence)) ? "Schedule line copied (" + cadence + "). Give it to an AI that has your Data-Studio-MCP tools." : "It could not be copied. Try again.";
    }

    /// <summary>Keeps the selection file beside the report in step with what the bar shows, so an AI that reads files sees it without a paste.</summary>
    private void PersistSelection()
    {
        if (_path is null) return;
        if (!SelectionFile.Write(_path, _picks, NoteBox.Text) && _picks.Count > 0)
            StatusText.Text = "The selection could not be saved beside the report (the folder is read-only). Copy for AI still works.";
    }

    private void OnNoteLostFocus(object sender, RoutedEventArgs e) => PersistSelection();

    private void OnIdeas(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = IdeasButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var sentence in AskTemplates.All)
        {
            var item = new MenuItem { Header = sentence };
            var picked = sentence;
            item.Click += (_, _) => StatusText.Text = CopyToClipboard(EverythingFor(picked)) ? "Copied. Paste it into your AI; finish the sentence there if it ends with a colon." : "It could not be copied. Try again.";
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    /// <summary>Puts the cursor on a line of the report text, opening the code panel first when it is closed.</summary>
    private void GoToLine(int line)
    {
        if (CodePanel.Visibility != Visibility.Visible) { CodeMenu.IsChecked = true; OnToggleCode(this, new RoutedEventArgs()); }
        Dispatcher.BeginInvoke(() =>
        {
            try
            {
                var index = Math.Clamp(line - 1, 0, Math.Max(0, CodeBox.LineCount - 1));
                CodeBox.Focus();
                CodeBox.ScrollToLine(index);
                var start = CodeBox.GetCharacterIndexFromLineIndex(index);
                CodeBox.Select(start, CodeBox.GetLineLength(index));
            }
            catch (ArgumentException) { /* the text changed; the live check will say where it is now */ }
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void OnToggleAutoLoad(object sender, RoutedEventArgs e)
    {
        _settings = _settings with { AutoLoad = AutoLoadMenu.IsChecked };
        _settings.Save();
        StatusText.Text = AutoLoadMenu.IsChecked ? "New valid versions will load by themselves." : "New versions wait behind the blue bar.";
    }

    private void BuildExamplesMenu()
    {
        var shipped = Path.Combine(AppContext.BaseDirectory, "examples");
        foreach (var file in ExampleLibrary.List(shipped))
        {
            var item = new MenuItem { Header = Path.GetFileNameWithoutExtension(file).Replace("_", "__") };
            var chosen = file;
            item.Click += (_, _) =>
            {
                try { OpenFile(ExampleLibrary.EnsureCopy(shipped, ExampleLibrary.DefaultCopyDir, chosen)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { ShowError("The example could not be copied to your folder: " + ex.Message); }
            };
            ExamplesMenu.Items.Add(item);
        }
        ExamplesMenu.IsEnabled = ExamplesMenu.Items.Count > 0;
    }

    // ---- menus ----

    private void RebuildRecentMenu()
    {
        RecentMenu.Items.Clear();
        foreach (var p in _settings.RecentFiles.Where(File.Exists))
        {
            var item = new MenuItem { Header = p.Replace("_", "__") };
            var path = p;
            item.Click += (_, _) => OpenFile(path);
            RecentMenu.Items.Add(item);
        }
        RecentMenu.IsEnabled = RecentMenu.Items.Count > 0;
    }

    private void OnLoadNew(object sender, RoutedEventArgs e)
    {
        if (_state.Accept() is { } accepted) ShowPage(accepted.Html!, accepted);
        else HideMessages();
        RefreshHistoryList();
    }

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Open a report",
            Filter = "Canvario report (*.json)|*.json|Saved page, read only (*.html)|*.html|All files (*.*)|*.*",
            CheckFileExists = true,
        };
        if (_path is not null) dlg.InitialDirectory = Path.GetDirectoryName(_path);
        if (dlg.ShowDialog(this) == true) OpenFile(dlg.FileName);
    }

    private async void OnReload(object sender, RoutedEventArgs e) => await RefreshAsync();

    private void OnExit(object sender, RoutedEventArgs e) => Close();

    private void OnOpenRequests(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Open report requests", Filter = "Report requests (requests.json)|*.json|All files (*.*)|*.*", CheckFileExists = true };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            if (new FileInfo(dlg.FileName).Length > RequestList.MaxBytes) { StatusText.Text = "That file is too large to be a list of requests."; return; }
            var entries = RequestList.Parse(File.ReadAllText(dlg.FileName), out var problem);
            if (entries is null) { StatusText.Text = problem ?? "That file could not be read."; return; }
            new Windows.RequestsWindow(dlg.FileName, entries, OpenFile) { Owner = this }.ShowDialog();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { StatusText.Text = "The file could not be read: " + ex.Message; }
    }

    private void OnAbout(object sender, RoutedEventArgs e) => new AboutWindow { Owner = this }.ShowDialog();

    // ---- print and PDF ----

    // ---- undo and redo of changes to the file, the reports list, the problem report ----

    private void UpdateEditMenu() { UndoMenu.IsEnabled = _undo.CanUndo; RedoMenu.IsEnabled = _undo.CanRedo; }

    private async void OnUndoFile(object sender, RoutedEventArgs e) => await ChangeFileAsync(_undo.Undo(), "Undone.");
    private async void OnRedoFile(object sender, RoutedEventArgs e) => await ChangeFileAsync(_undo.Redo(), "Redone.");

    private async Task ChangeFileAsync(string? text, string done)
    {
        if (text is null || _history is null || _lastSeen is null) { UpdateEditMenu(); return; }
        var result = _history.SaveEdit(text, _lastSeen.Hash, _lastSeen.Text, _lastSeen.Ok);
        StatusText.Text = result.Done ? done : result.Message;
        if (!result.Done)
        {
            _undo.Reset();                         // the file changed under us; start again from what is there now
            if (_lastSeen.Text is not null) _undo.Seen(_lastSeen.Text);
            await RefreshAsync();
            return;
        }
        await RefreshAsync();
        // the person asked for this version on purpose, so show it now instead of making them click the banner as well
        if (_state.HasPendingVersion && _state.Accept() is { } accepted) ShowPage(accepted.Html!, accepted);
        UpdateEditMenu();
    }

    private void OnToggleReports(object sender, RoutedEventArgs e)
    {
        ReportsPanel.Visibility = ReportsMenu.IsChecked ? Visibility.Visible : Visibility.Collapsed;
        if (ReportsMenu.IsChecked) FillReports();
    }

    private void FillReports()
    {
        ReportsList.Items.Clear();
        foreach (var r in ReportList.For(_path, _settings.RecentFiles))
            ReportsList.Items.Add(new ListBoxItem { Content = $"{r.Name}    ({r.Kind})", Tag = r.Path, ToolTip = r.Path });
    }

    private void OnReportsOpen(object sender, MouseButtonEventArgs e)
    {
        if (ReportsList.SelectedItem is ListBoxItem { Tag: string path } && File.Exists(path)) OpenFile(path);
    }

    private void OnReportsKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ReportsList.SelectedItem is ListBoxItem { Tag: string path } && File.Exists(path)) { OpenFile(path); e.Handled = true; }
    }

    private void OnCopyProblemReport(object sender, RoutedEventArgs e)
    {
        var version = (System.Reflection.Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion ?? "0.1").Split('+')[0];
        var problems = ErrorBar.Visibility == Visibility.Visible
            ? ErrorText.Text.Split(Environment.NewLine.ToCharArray(), StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(l => l.StartsWith('•')).ToList()
            : [];
        var text = ProblemReport.Build(version, $"{Environment.OSVersion.VersionString}, {System.Runtime.InteropServices.RuntimeInformation.OSArchitecture}",
            _env?.BrowserVersionString ?? "not started", _path, StatusChipText.Text, problems);
        StatusText.Text = CopyToClipboard(text) ? "Problem report copied. Add what you were trying to do and paste it into an email." : "It could not be copied. Try again.";
    }

    private void OnPrint(object sender, RoutedEventArgs e)
    {
        if (_webReady) Web.CoreWebView2.ShowPrintUI(CoreWebView2PrintDialogKind.Browser);
    }

    // ---- copy for email: the picture of the page plus the headline numbers, for Outlook ----

    /// <summary>Puts three things on the clipboard: the picture (for an app that wants an image), HTML (the title, the picture as a file Outlook pulls in, and the numbers as a table) and plain text.
    /// The picture file is kept in %LOCALAPPDATA%\Canvario\EmailPictures because the pasted HTML points at it; files older than two days are removed each time.</summary>
    private async Task<string?> CopyForEmailAsync()
    {
        if (_shownHtml is null) return "Open a report first.";
        if (await CapturePageAsync(0) is not { } shot) return "The picture could not be made.";
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Canvario", "EmailPictures");
        Directory.CreateDirectory(folder);
        EmailPictures.Purge(folder, DateTime.UtcNow, EmailPictures.KeepWhileOpen);
        var file = Path.Combine(folder, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".png");
        await File.WriteAllBytesAsync(file, shot.Png);

        await Cdp("DOM.enable");
        var tree = await Cdp("DOM.getDocument", """{"depth":-1,"pierce":false}""");
        var summary = EmailPaste.FromDocument(tree, Title.Split('—')[0].Trim() is { Length: > 0 } t ? t : "Report");

        var image = new System.Windows.Media.Imaging.BitmapImage();
        image.BeginInit();
        image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
        image.StreamSource = new MemoryStream(shot.Png);
        image.EndInit();
        var data = new DataObject();
        data.SetImage(image);
        data.SetData(DataFormats.Html, EmailPaste.CfHtml(EmailPaste.Html(summary, new Uri(file).AbsoluteUri)));
        data.SetText(EmailPaste.PlainText(summary));
        for (var attempt = 1; ; attempt++)
        {
            try { Clipboard.SetDataObject(data, copy: true); break; }
            catch (System.Runtime.InteropServices.ExternalException) when (attempt < 4) { await Task.Delay(150); }   // another program holds the clipboard for a moment
            catch (System.Runtime.InteropServices.ExternalException) { return "The clipboard is busy. Try again."; }
        }
        return null;
    }

    private async void OnCopyForEmail(object sender, RoutedEventArgs e)
    {
        var problem = await CopyForEmailAsync();
        StatusText.Text = problem ?? "Copied for email: paste it into a new Outlook message (a picture of the page, then the numbers)." + (_selection is not null ? "" : "");
    }

    private string? _emailTestOut, _noticeTestOut;   // --noticetest out.txt: writes the yellow bar's text and exits (smoke test for the export notice)

    /// <summary>--emailtest out.json: runs Copy for email in the real window and writes what is on the clipboard. Exits 0 when all three formats are there and the picture file is a real PNG.</summary>
    private async Task RunEmailTestAsync(string outPath)
    {
        var steps = new List<string>();
        var ok = false;
        try
        {
            if (_navDone is not null) await _navDone.Task;
            var problem = await CopyForEmailAsync();
            steps.Add("copy said: " + (problem ?? "ok"));
            var data = Clipboard.GetDataObject();
            var html = data?.GetData(DataFormats.Html) as string ?? "";
            var text = data?.GetData(DataFormats.UnicodeText) as string ?? "";
            var hasImage = data?.GetDataPresent(DataFormats.Bitmap) == true;
            var uri = System.Text.RegularExpressions.Regex.Match(html, "<img src=\"(file:[^\"]+)\"");
            var pngOk = false;
            if (uri.Success && Uri.TryCreate(System.Net.WebUtility.HtmlDecode(uri.Groups[1].Value), UriKind.Absolute, out var u) && File.Exists(u.LocalPath))
            {
                var head = File.ReadAllBytes(u.LocalPath).Take(4).ToArray();
                pngOk = head.Length == 4 && head[0] == 0x89 && head[1] == 'P' && head[2] == 'N' && head[3] == 'G';
            }
            steps.Add($"formats: picture {hasImage}, html {html.Length > 0}, text {text.Length > 0}; picture file is a PNG: {pngOk}");
            steps.Add("html header: " + string.Join(" ", html.Split(Environment.NewLine).Take(5)));
            steps.Add("html has the table of numbers: " + html.Contains("<table"));
            steps.Add("text: " + text.Replace(Environment.NewLine, " / "));
            ok = problem is null && hasImage && html.Contains("StartFragment:") && pngOk && text.Length > 0;
        }
        catch (Exception ex) { steps.Add("failed: " + ex.Message); }
        File.WriteAllText(outPath, System.Text.Json.JsonSerializer.Serialize(new { ok, steps }));
        Application.Current.Shutdown(ok ? 0 : 1);
    }

    private async void OnSavePdf(object sender, RoutedEventArgs e)
    {
        if (!_webReady) return;
        var name = string.Join("_", (Title.Split('—')[0].Trim() is { Length: > 0 } t ? t : "report").Split(Path.GetInvalidFileNameChars()));
        var dlg = new SaveFileDialog { Title = "Save as PDF", Filter = "PDF (*.pdf)|*.pdf", FileName = name + ".pdf", OverwritePrompt = true };
        if (dlg.ShowDialog(this) != true) return;
        var ok = await SavePdfAsync(dlg.FileName);
        StatusText.Text = ok ? "Saved " + dlg.FileName : "The PDF could not be saved.";
    }

    private async Task<bool> SavePdfAsync(string path)
    {
        if (!_webReady || _env is null) return false;
        if (_navDone is not null) await _navDone.Task;
        var settings = _env.CreatePrintSettings();
        settings.ShouldPrintBackgrounds = true;
        // a script (--pdf) always gets the default layout so it produces the same file every time; a person gets the layout they chose
        var layout = _pdfOut is not null ? PrintLayout.Default : PrintLayout.From(_settings.Landscape, _settings.PrintScale);
        settings.Orientation = layout.Landscape ? CoreWebView2PrintOrientation.Landscape : CoreWebView2PrintOrientation.Portrait;
        settings.ScaleFactor = layout.ScaleFactor;
        return await Web.CoreWebView2.PrintToPdfAsync(path, settings);
    }

    // ---- share: web page, picture, new report from an example; print layout; zoom and find ----

    private readonly UndoRedoStack _undo = new();

    private string? _shownHtml;   // the page as drawn, kept so Save as web page writes exactly what is on screen

    private void OnSaveWebPage(object sender, RoutedEventArgs e)
    {
        if (_shownHtml is null) { StatusText.Text = "Open a report first."; return; }
        var dlg = new SaveFileDialog { Title = "Save as web page", Filter = "Web page (*.html)|*.html", FileName = SafeTitle() + ".html", OverwritePrompt = true };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dlg.FileName, _shownHtml, new System.Text.UTF8Encoding(false));
            StatusText.Text = "Saved " + dlg.FileName;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { StatusText.Text = "The web page could not be saved: " + ex.Message; }
    }

    private string SafeTitle() => string.Join("_", (Title.Split('—')[0].Trim() is { Length: > 0 } t ? t : "report").Split(Path.GetInvalidFileNameChars()));

    /// <summary>A picture of the whole page. width 0 = the window's own width; otherwise the page is laid out at that width for the picture only. The selection outline is hidden for the shot.</summary>
    private async Task<(byte[] Png, bool Cut)?> CapturePageAsync(int width)
    {
        if (!_webReady || _shownHtml is null) return null;
        if (_navDone is not null) await _navDone.Task;
        var outlined = _selection is not null;
        try
        {
            if (outlined) await Cdp("Overlay.hideHighlight");
            if (width > 0)
            {
                await Cdp("Emulation.setDeviceMetricsOverride", $$"""{"width":{{width}},"height":900,"deviceScaleFactor":1,"mobile":false}""");
                await Task.Delay(350);   // let the page lay itself out at the new width
            }
            using var lm = System.Text.Json.JsonDocument.Parse(await Cdp("Page.getLayoutMetrics"));
            var size = lm.RootElement.GetProperty("cssContentSize");
            double w = Math.Ceiling(size.GetProperty("width").GetDouble()), h = Math.Ceiling(size.GetProperty("height").GetDouble());
            var cut = h > PngWidths.MaxHeight;
            h = Math.Min(h, PngWidths.MaxHeight);
            var clip = string.Create(System.Globalization.CultureInfo.InvariantCulture, $$$"""{"format":"png","captureBeyondViewport":true,"clip":{"x":0,"y":0,"width":{{{Math.Max(w, 1)}}},"height":{{{Math.Max(h, 1)}}},"scale":1}}""");
            using var shot = System.Text.Json.JsonDocument.Parse(await Cdp("Page.captureScreenshot", clip));
            return (Convert.FromBase64String(shot.RootElement.GetProperty("data").GetString() ?? ""), cut);
        }
        catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException or FormatException or System.Text.Json.JsonException)
        {
            StatusText.Text = "The picture could not be made: " + ex.Message;
            return null;
        }
        finally
        {
            if (width > 0) { try { await Cdp("Emulation.clearDeviceMetricsOverride"); } catch (Exception) { /* the page may be gone */ } }
            if (outlined && _selection is not null) { try { await Cdp("Overlay.highlightNode", $$"""{"highlightConfig":{{PickedStyle}},"backendNodeId":{{_selection.HighlightBackendNodeId}}}"""); } catch (Exception) { /* nothing to restore */ } }
        }
    }

    private async void OnCopyPagePicture(object sender, RoutedEventArgs e)
    {
        if (await CapturePageAsync(0) is not { } shot) return;
        try
        {
            var image = new System.Windows.Media.Imaging.BitmapImage();
            image.BeginInit();
            image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            image.StreamSource = new MemoryStream(shot.Png);
            image.EndInit();
            Clipboard.SetImage(image);
            StatusText.Text = shot.Cut ? $"Picture copied (cut at {PngWidths.MaxHeight} px high)." : "Picture of the page copied.";
        }
        catch (System.Runtime.InteropServices.ExternalException) { StatusText.Text = "The picture could not be copied. Try again."; }
    }

    private async void OnSavePng(int width)
    {
        if (_shownHtml is null) { StatusText.Text = "Open a report first."; return; }
        var dlg = new SaveFileDialog { Title = "Save as PNG", Filter = "PNG picture (*.png)|*.png", FileName = SafeTitle() + (width > 0 ? "-" + width : "") + ".png", OverwritePrompt = true };
        if (dlg.ShowDialog(this) != true) return;
        if (await CapturePageAsync(width) is not { } shot) return;
        try
        {
            File.WriteAllBytes(dlg.FileName, shot.Png);
            StatusText.Text = (shot.Cut ? $"Saved (cut at {PngWidths.MaxHeight} px high) " : "Saved ") + dlg.FileName;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { StatusText.Text = "The picture could not be saved: " + ex.Message; }
    }

    private void BuildShareMenus()
    {
        foreach (var width in PngWidths.All)
        {
            var w = width;
            var item = new MenuItem { Header = PngWidths.Label(width) };
            item.Click += (_, _) => OnSavePng(w);
            PngMenu.Items.Add(item);
        }

        var layout = PrintLayout.From(_settings.Landscape, _settings.PrintScale);
        var orientation = new List<MenuItem>();
        var scales = new List<MenuItem>();
        void Apply()
        {
            foreach (var m in orientation) m.IsChecked = (string)m.Tag == "landscape" == _settings.Landscape;
            foreach (var m in scales) m.IsChecked = (int)m.Tag == PrintLayout.From(_settings.Landscape, _settings.PrintScale).ScalePercent;
            _settings.Save();
        }
        foreach (var (name, landscape) in new[] { ("Portrait", false), ("Landscape", true) })
        {
            var item = new MenuItem { Header = name, Tag = landscape ? "landscape" : "portrait", IsCheckable = true };
            item.Click += (_, _) => { _settings = _settings with { Landscape = landscape }; Apply(); };
            orientation.Add(item);
            LayoutMenu.Items.Add(item);
        }
        LayoutMenu.Items.Add(new Separator());
        foreach (var scale in PrintLayout.Scales)
        {
            var s = scale;
            var item = new MenuItem { Header = s + "%", Tag = s, IsCheckable = true };
            item.Click += (_, _) => { _settings = _settings with { PrintScale = s }; Apply(); };
            scales.Add(item);
            LayoutMenu.Items.Add(item);
        }
        foreach (var m in orientation) m.IsChecked = (string)m.Tag == "landscape" == layout.Landscape;
        foreach (var m in scales) m.IsChecked = (int)m.Tag == layout.ScalePercent;

        var shipped = Path.Combine(AppContext.BaseDirectory, "examples");
        foreach (var file in ExampleLibrary.List(shipped))
        {
            var chosen = file;
            var item = new MenuItem { Header = Path.GetFileNameWithoutExtension(file).Replace("_", "__") };
            item.Click += (_, _) =>
            {
                var dlg = new SaveFileDialog { Title = "Save your new report as", Filter = "Report (*.json)|*.json", FileName = Path.GetFileName(chosen), OverwritePrompt = true };
                if (dlg.ShowDialog(this) != true) return;
                try { OpenFile(ExampleLibrary.StartFrom(shipped, chosen, dlg.FileName)); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowError("The new report could not be created: " + ex.Message); }
            };
            NewFromExampleMenu.Items.Add(item);
        }
        NewFromExampleMenu.IsEnabled = NewFromExampleMenu.Items.Count > 0;
    }

    private void OnZoomIn(object sender, RoutedEventArgs e) => SetZoom(ZoomSteps.Next(Web.ZoomFactor, +1));
    private void OnZoomOut(object sender, RoutedEventArgs e) => SetZoom(ZoomSteps.Next(Web.ZoomFactor, -1));
    private void OnZoomReset(object sender, RoutedEventArgs e) => SetZoom(1.0);
    private void SetZoom(double factor) { Web.ZoomFactor = factor; StatusText.Text = $"Zoom {factor * 100:0}%"; }

    private void OnFind(object sender, RoutedEventArgs e)
    {
        FindBar.Visibility = Visibility.Visible;
        FindBox.Focus();
        FindBox.SelectAll();
    }

    private void OnFindKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { _ = FindAsync(Keyboard.Modifiers == ModifierKeys.Shift ? -1 : +1); e.Handled = true; }
        else if (e.Key == Key.Escape) { OnFindClose(sender, e); e.Handled = true; }
    }

    private void OnFindNext(object sender, RoutedEventArgs e) => _ = FindAsync(+1);
    private void OnFindPrevious(object sender, RoutedEventArgs e) => _ = FindAsync(-1);

    private void OnFindClose(object sender, RoutedEventArgs e)
    {
        FindBar.Visibility = Visibility.Collapsed;
        FindCount.Text = "";
        _ = FindAsync(0);   // clears the highlight
    }

    private bool _findHooked;
    private string _findText = "";
    private string? _findTestOut, _findTestQueries;

    /// <summary>Find on the page through WebView2's own find: it searches the text that is VISIBLE (not tag names, class names or hidden markup), scrolls to the match and outlines every match. No page script is involved.
    /// direction +1 next, -1 previous, 0 clears. The count line follows the browser's own events.</summary>
    private async Task FindAsync(int direction)
    {
        if (!_webReady) return;
        try
        {
            var find = Web.CoreWebView2.Find;
            if (!_findHooked)
            {
                find.MatchCountChanged += (_, _) => Dispatcher.InvokeAsync(ShowFindCount);
                find.ActiveMatchIndexChanged += (_, _) => Dispatcher.InvokeAsync(ShowFindCount);
                _findHooked = true;
            }
            if (direction == 0 || FindBox.Text.Length == 0) { find.Stop(); _findText = ""; FindCount.Text = ""; return; }
            if (FindBox.Text != _findText)
            {
                _findText = FindBox.Text;
                var options = _env!.CreateFindOptions();
                options.FindTerm = _findText;
                options.ShouldHighlightAllMatches = true;
                options.SuppressDefaultFindDialog = true;
                await find.StartAsync(options);
            }
            else if (direction > 0) find.FindNext();
            else find.FindPrevious();
            ShowFindCount();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or NullReferenceException)
        {
            FindCount.Text = "Find is not available here";
        }
    }

    private void ShowFindCount()
    {
        try
        {
            var find = Web.CoreWebView2.Find;
            FindCount.Text = _findText.Length == 0 ? "" : find.MatchCount == 0 ? "Not found" : $"{Math.Clamp(find.ActiveMatchIndex, 1, find.MatchCount)} of {find.MatchCount}";
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { /* the page may be gone */ }
    }

    /// <summary>--findtest out.json "one|two": runs each search in the real window and writes what the Find bar said for each. Exits 0 when it ran.</summary>
    private async Task RunFindTestAsync(string outPath, string queries)
    {
        var results = new List<object>();
        try
        {
            if (_navDone is not null) await _navDone.Task;
            foreach (var q in queries.Split('|'))
            {
                FindBox.Text = q;
                await FindAsync(+1);
                await Task.Delay(700);   // the count arrives by the browser's events
                results.Add(new { query = q, said = FindCount.Text });
            }
            File.WriteAllText(outPath, System.Text.Json.JsonSerializer.Serialize(new { ok = true, results }));
            Application.Current.Shutdown(0);
        }
        catch (Exception ex)
        {
            File.WriteAllText(outPath, System.Text.Json.JsonSerializer.Serialize(new { ok = false, error = ex.Message, results }));
            Application.Current.Shutdown(1);
        }
    }

    private async Task ExportPictureAndExitAsync(string path, int width, bool isHtml)
    {
        var ok = false;
        try
        {
            if (isHtml) { if (_shownHtml is not null) { File.WriteAllText(path, _shownHtml, new System.Text.UTF8Encoding(false)); ok = true; } }
            else if (await CapturePageAsync(width) is { } shot) { File.WriteAllBytes(path, shot.Png); ok = true; }
        }
        catch (Exception) { /* reported by the exit code */ }
        Application.Current.Shutdown(ok ? 0 : 1);
    }

    private async Task ExportAndExitAsync(string path)
    {
        var ok = false;
        try { ok = await SavePdfAsync(path); } catch (Exception) { /* reported by the exit code */ }
        Application.Current.Shutdown(ok ? 0 : 1);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        var ctrl = Keyboard.Modifiers == ModifierKeys.Control;
        if (e.Key == Key.O && ctrl) { OnOpen(sender, e); e.Handled = true; }
        else if (e.Key == Key.P && ctrl) { OnPrint(sender, e); e.Handled = true; }
        else if (e.Key == Key.S && ctrl) { OnSavePdf(sender, e); e.Handled = true; }
        else if (e.Key == Key.K && ctrl) { SelectMenu.IsChecked = !SelectMenu.IsChecked; OnToggleSelect(sender, e); e.Handled = true; }
        else if (e.Key == Key.E && ctrl) { CodeMenu.IsChecked = !CodeMenu.IsChecked; OnToggleCode(sender, e); e.Handled = true; }
        else if (e.Key == Key.H && ctrl) { HistoryMenu.IsChecked = !HistoryMenu.IsChecked; OnToggleHistory(sender, e); e.Handled = true; }
        else if (e.Key == Key.L && ctrl) { ReportsMenu.IsChecked = !ReportsMenu.IsChecked; OnToggleReports(sender, e); e.Handled = true; }
        else if (e.Key == Key.F && ctrl) { OnFind(sender, e); e.Handled = true; }
        else if ((e.Key is Key.OemPlus or Key.Add) && ctrl) { OnZoomIn(sender, e); e.Handled = true; }
        else if ((e.Key is Key.OemMinus or Key.Subtract) && ctrl) { OnZoomOut(sender, e); e.Handled = true; }
        else if ((e.Key is Key.D0 or Key.NumPad0) && ctrl) { OnZoomReset(sender, e); e.Handled = true; }
        else if (e.Key == Key.F5) { _ = RefreshAsync(); e.Handled = true; }
    }

    private void SaveSettings()
    {
        _watcher?.Dispose();
        var b = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        _settings = _settings with { Width = b.Width, Height = b.Height, Left = b.Left, Top = b.Top };
        _settings.Save();
    }

    /// <summary>The welcome page in the colors of the current theme (the same light and dark as the window).</summary>
    private static string Welcome => !Canvario.Ui.Palette.Dark ? WelcomeLight : WelcomeLight
        .Replace("color:#333;background:#f5f5f5", "color:#EEEEEE;background:#202020")
        .Replace("#0b3f73", "#9CCBF5")
        .Replace("background:#fff;border:1px solid #e1e1e1", "background:#2D2D2D;border:1px solid #3D3D3D")
        .Replace(".sub{color:#666", ".sub{color:#B5B5B5")
        .Replace(".small{color:#666", ".small{color:#B5B5B5");

    private static string WelcomeLight =>
        "<!doctype html><html><head><meta charset=\"utf-8\"><title>Canvario – The Open Canvas Editor</title><style>"
        + "body{font-family:Segoe UI,sans-serif;color:#333;background:#f5f5f5;margin:0;padding:48px;max-width:760px}"
        + "h1{margin:0;color:#0b3f73;font-size:26px}.head{display:flex;align-items:center;gap:16px;margin:0 0 24px}p{line-height:1.5}.sub{color:#666;margin:0 0 24px}"
        + "ol{padding-left:0;list-style:none;counter-reset:s}li{counter-increment:s;background:#fff;border:1px solid #e1e1e1;border-radius:8px;padding:14px 16px 14px 56px;margin:0 0 12px;position:relative}"
        + "li::before{content:counter(s);position:absolute;left:16px;top:12px;width:28px;height:28px;border-radius:50%;background:#0f6cbd;color:#fff;text-align:center;line-height:28px;font-weight:600}"
        + "b{color:#0b3f73}.small{color:#666;font-size:13px}</style></head><body>"
        + "<div class=\"head\"><svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 96 96' width='56' height='56' style='flex:none'><rect width='96' height='96' rx='22' fill='#0F6CBD'/><rect x='20' y='46' width='13' height='26' rx='3' fill='#FFFFFF'/><rect x='39' y='32' width='13' height='40' rx='3' fill='#FFFFFF'/><rect x='58' y='18' width='13' height='54' rx='3' fill='#FFFFFF'/><circle cx='78' cy='18' r='5' fill='#9CCBF5'/><circle cx='72' cy='72' r='21' fill='#FFFFFF'/><circle cx='72' cy='72' r='17' fill='#0E8A7D'/><ellipse cx='72' cy='72' rx='10' ry='6.5' fill='none' stroke='#FFFFFF' stroke-width='2.4'/><circle cx='72' cy='72' r='3' fill='#FFFFFF'/></svg><div><h1>Canvario – The Open Canvas Editor</h1><p class=\"sub\" style=\"margin:4px 0 0\">Look at a report file, and keep looking as it changes.</p></div></div>"
        + "<ol>"
        + "<li><b>Open a report.</b> Choose <b>File &gt; Open example</b> to try one, or <b>File &gt; Open report</b> for your own file. You can also drag a .json file onto this window.</li>"
        + "<li><b>Point at what you mean.</b> Press <b>Select area</b> and click a bar, a row or a number. Your note and the selection go into the next step.</li>"
        + "<li><b>Ask an AI for the change.</b> Press <b>Copy for AI</b>, paste it into any AI, and say what you want. When the AI saves the file, a blue bar offers the new version. Nothing changes until you press <b>Load it</b>.</li>"
        + "</ol>"
        + "<p class=\"small\">Press <b>Ideas</b> for sentences to start from. Every version of the file is kept in <b>History</b>, and <b>Edit &gt; Undo</b> puts the last one back.</p>"
        + "</body></html>";
}
