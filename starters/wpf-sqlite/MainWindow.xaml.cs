using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using BPS.Canvario;
using Microsoft.Web.WebView2.Core;

namespace CanvarioStarterWpf;

/// <summary>One window: a locked-down WebView2 that shows the report, and a Refresh button.
/// The report is drawn by BPS.Canvario; the data comes from MyDatabase (the one file to change to use your own database).</summary>
public partial class MainWindow : Window
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };

    private readonly MyDatabase _db = MyDatabase.OpenSample(AppContext.BaseDirectory);
    private readonly string? _screenshotPath = ReadScreenshotArgument();
    private bool _ready;
    private bool _screenshotArmed;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) => await StartAsync();
        Web.NavigationCompleted += async (_, e) =>
        {
            // Proof mode: "CanvarioStarterWpf.exe --screenshot <file.png>" saves a picture of the page and closes.
            if (_screenshotPath is null || !_screenshotArmed || !e.IsSuccess) return;
            _screenshotArmed = false;
            await using (var file = File.Create(_screenshotPath))
                await Web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, file);
            Application.Current.Shutdown();
        };
    }

    private async Task StartAsync()
    {
        try
        {
            var dataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CanvarioStarterWpf", "WebView2");
            var env = await CoreWebView2Environment.CreateAsync(null, dataFolder);
            await Web.EnsureCoreWebView2Async(env);
            Lockdown.Apply(Web.CoreWebView2, env);   // no script, no links, no network, no downloads
            _ready = true;
            await ShowReportAsync();
        }
        catch (Exception ex)
        {
            Status.Text = "The web view could not start: " + ex.Message;
        }
    }

    private async Task ShowReportAsync()
    {
        try
        {
            Status.Text = "Drawing...";
            var recipe = JsonSerializer.Deserialize<CanvasRecipe>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "report.json")), JsonOptions)!;
            var problem = CanvasRecipeValidator.ValidateStructure(recipe.Blocks);
            if (problem is not null) { Status.Text = "This report is not valid: " + problem; return; }

            var html = await CanvasRecipeRenderer.RenderAsync(recipe, _db.QueryAsync, default, CanvasSqlDialect.Sqlite);
            _screenshotArmed = true;
            Web.NavigateToString(html);   // the web view takes up to 2 MB of page this way; a larger page needs a file instead
            Status.Text = "Drawn at " + DateTime.Now.ToString("HH:mm:ss");
        }
        catch (Exception ex)
        {
            Status.Text = "The report could not be drawn: " + ex.Message;
        }
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        if (_ready) await ShowReportAsync();
    }

    private static string? ReadScreenshotArgument()
    {
        var args = Environment.GetCommandLineArgs();
        var i = Array.IndexOf(args, "--screenshot");
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}
