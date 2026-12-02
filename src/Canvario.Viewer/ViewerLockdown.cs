using Microsoft.Web.WebView2.Core;

namespace Canvario.Viewer.Windows;

/// <summary>Locks the page viewer down, because the recipe that produced the page is untrusted.
/// INVARIANT: no script, no developer tools, no menus, no downloads, no permissions; only the page itself may load, never a link, a frame or a network address.
/// SEE: docs/threat-model.md; `Canvario --selftest` proves these in the running window.</summary>
internal static class ViewerLockdown
{
    public static bool IsOwnPage(string uri) =>
        uri.StartsWith("data:text/html", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("about:blank", StringComparison.OrdinalIgnoreCase);

    public static bool IsNetwork(string uri) =>
        uri.StartsWith("http:", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("https:", StringComparison.OrdinalIgnoreCase)
        || uri.StartsWith("ftp:", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
        || uri.StartsWith("ws:", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("wss:", StringComparison.OrdinalIgnoreCase);

    public static void Apply(CoreWebView2 core, CoreWebView2Environment env)
    {
        var s = core.Settings;
        s.IsScriptEnabled = false;
        s.AreDefaultScriptDialogsEnabled = false;
        s.AreDevToolsEnabled = false;
        s.AreDefaultContextMenusEnabled = false;
        s.AreBrowserAcceleratorKeysEnabled = false;
        s.IsStatusBarEnabled = false;
        s.IsGeneralAutofillEnabled = false;
        s.IsPasswordAutosaveEnabled = false;
        s.IsWebMessageEnabled = false;
        s.AreHostObjectsAllowed = false;

        // A link, a redirect or a meta refresh (top level) and any frame: only the page itself is allowed.
        core.NavigationStarting += (_, e) => { if (!IsOwnPage(e.Uri)) e.Cancel = true; };
        core.FrameNavigationStarting += (_, e) => { if (!IsOwnPage(e.Uri)) e.Cancel = true; };
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.DownloadStarting += (_, e) => e.Cancel = true;
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;

        // Nothing is fetched from a network address, whatever asks (an image, a style sheet, a frame).
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) =>
        {
            if (IsNetwork(e.Request.Uri)) e.Response = env.CreateWebResourceResponse(null, 403, "Blocked", "");
        };
    }
}
