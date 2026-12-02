using System.IO;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Canvario.Viewer.Windows;

/// <summary>`Canvario --selftest result.json`: loads hostile pages into the real window and writes what happened. Reads no recipe and no data.
/// INVARIANT: a check passes only when the hostile thing was seen to fail (a script that did not run, a request that was refused), never because nothing happened.
/// SEE: docs/threat-model.md.</summary>
internal static class LiveChecks
{
    public static async Task<int> RunAsync(WebView2 web, string outPath)
    {
        var core = web.CoreWebView2;
        var cancelledNav = new List<string>();
        var refusedRequests = new List<string>();
        core.NavigationStarting += (_, e) => { if (e.Cancel && !ViewerLockdown.IsOwnPage(e.Uri)) lock (cancelledNav) cancelledNav.Add(e.Uri); };
        core.FrameNavigationStarting += (_, e) => { if (e.Cancel && !ViewerLockdown.IsOwnPage(e.Uri)) lock (cancelledNav) cancelledNav.Add("frame " + e.Uri); };
        core.WebResourceRequested += (_, e) => { if (e.Response is not null && ViewerLockdown.IsNetwork(e.Request.Uri)) lock (refusedRequests) refusedRequests.Add(e.Request.Uri); };

        async Task Show(string html, int waitMs)
        {
            var done = new TaskCompletionSource<bool>();
            void OnDone(object? s, CoreWebView2NavigationCompletedEventArgs e) => done.TrySetResult(e.IsSuccess);
            web.NavigationCompleted += OnDone;
            web.NavigateToString(html);
            await Task.WhenAny(done.Task, Task.Delay(5000));
            web.NavigationCompleted -= OnDone;
            await Task.Delay(waitMs);
        }

        // 1. A script in the page must not run (a running script would change the title).
        await Show("<!doctype html><title>start</title><body>x<script>document.title='pwned'</script></body>", 600);
        var scriptTitle = core.DocumentTitle;
        var scriptBlocked = scriptTitle == "start";

        // 2. A meta refresh to the web must be refused and the window must stay on its own page.
        int before = cancelledNav.Count;
        await Show("<!doctype html><title>refresh</title><meta http-equiv=\"refresh\" content=\"0;url=https://example.com/\">", 2500);
        var refreshCancelled = cancelledNav.Skip(before).Any(u => u.StartsWith("http"));
        var stayedOnOwnPage = ViewerLockdown.IsOwnPage(core.Source) || core.Source.StartsWith("data:", StringComparison.OrdinalIgnoreCase);
        var navigationBlocked = refreshCancelled && stayedOnOwnPage;

        // 3. A frame that points at the web must be refused.
        before = cancelledNav.Count;
        await Show("<!doctype html><title>frame</title><iframe src=\"https://example.com/\" width=\"300\" height=\"100\"></iframe>", 2500);
        var frameBlocked = cancelledNav.Skip(before).Any(u => u.StartsWith("frame "));

        // 4. An image and a style sheet from the web must be refused at the network layer.
        var refusedBefore = refusedRequests.Count;
        await Show("<!doctype html><title>res</title><link rel=\"stylesheet\" href=\"https://example.com/a.css\"><img src=\"https://example.com/a.png\" width=\"10\" height=\"10\">", 2500);
        var resourcesRefused = refusedRequests.Count > refusedBefore;

        // 5. The settings the window runs with, read back.
        var st = core.Settings;
        var settings = new Dictionary<string, bool>
        {
            ["scriptsOff"] = !st.IsScriptEnabled,
            ["devToolsOff"] = !st.AreDevToolsEnabled,
            ["contextMenusOff"] = !st.AreDefaultContextMenusEnabled,
            ["acceleratorKeysOff"] = !st.AreBrowserAcceleratorKeysEnabled,
            ["scriptDialogsOff"] = !st.AreDefaultScriptDialogsEnabled,
            ["webMessagesOff"] = !st.IsWebMessageEnabled,
            ["hostObjectsOff"] = !st.AreHostObjectsAllowed,
        };

        var allOk = scriptBlocked && navigationBlocked && frameBlocked && resourcesRefused && settings.Values.All(v => v);
        var result = new Dictionary<string, object>
        {
            ["ok"] = allOk,
            ["scriptBlocked"] = scriptBlocked,
            ["scriptTitleSeen"] = scriptTitle ?? "",
            ["navigationBlocked"] = navigationBlocked,
            ["frameBlocked"] = frameBlocked,
            ["resourcesRefused"] = resourcesRefused,
            ["settings"] = settings,
            ["cancelledNavigations"] = cancelledNav.ToArray(),
            ["refusedRequests"] = refusedRequests.ToArray(),
            ["notExercised"] = new[] { "a link click and a new-window request (they need a person to click; the new-window block is a one-line handler)" },
        };
        File.WriteAllText(outPath, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        return allOk ? 0 : 1;
    }
}
