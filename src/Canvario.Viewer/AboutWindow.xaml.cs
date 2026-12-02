using System.Reflection;
using System.Windows;

namespace Canvario.Viewer.Windows;

/// <summary>The About box: what Canvario is, who made it, the website address and the licence.
/// INVARIANT: the viewer starts no other program. The address is shown as text with a Copy button, never opened through the shell (a bare address makes Windows ask which program to use).</summary>
public partial class AboutWindow : Window
{
    public AboutWindow()
    {
        InitializeComponent();
        var v = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.1";
        VersionText.Text = $"Version {v.Split('+')[0]} (draft)";
    }

    private void OnCopyLink(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(SiteText.Text); }
        catch (System.Runtime.InteropServices.COMException) { SiteText.SelectAll(); SiteText.Focus(); } // another program holds the clipboard: leave it selected so Ctrl+C works
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
