using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Canvario.Viewer.Windows;

/// <summary>Read-only list of report requests from a requests.json written by Data-Studio-MCP. Pick one to read the ask and open its report file in the viewer to start the edit.
/// INVARIANT: opens only the report file named beside the list; starts no program; changes no request.</summary>
public partial class RequestsWindow : Window
{
    private readonly string _folder;
    private readonly Action<string> _open;

    public RequestsWindow(string listFile, IReadOnlyList<RequestList.Entry> entries, Action<string> openReport)
    {
        InitializeComponent();
        _folder = Path.GetDirectoryName(Path.GetFullPath(listFile))!;
        _open = openReport;
        HeadText.Text = $"{entries.Count} request(s) in {listFile}. This is a read-only copy: close or answer a request in Data-Studio-MCP.";
        foreach (var e in entries) RequestsList.Items.Add(new ListBoxItem { Content = RequestList.Row(e), Tag = e });
        if (entries.Count > 0) RequestsList.SelectedIndex = 0;
        else DetailText.Text = "There are no requests in this file.";
    }

    private RequestList.Entry? Current => (RequestsList.SelectedItem as ListBoxItem)?.Tag as RequestList.Entry;

    private void OnSelect(object sender, SelectionChangedEventArgs e)
    {
        if (Current is not { } entry) { OpenButton.IsEnabled = false; return; }
        DetailText.Text = RequestList.Detail(entry);
        OpenButton.IsEnabled = File.Exists(Path.Combine(_folder, entry.File));
    }

    private void OnOpenReport(object sender, RoutedEventArgs e)
    {
        if (Current is not { } entry) return;
        var path = Path.Combine(_folder, entry.File);
        if (!File.Exists(path)) { DetailText.Text = "The report file for this request is not beside the list: " + entry.File; return; }
        _open(path);
        Close();
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
