using System.Windows;
using Canvario.Ui;

namespace Canvario.Viewer.Windows;

/// <summary>The WPF application shell; the window does all the work. SEE: docs/decisions/canvario.md.
/// The theme is chosen here, before the first window: WPF's Fluent theme styles the stock controls, Canvario.Ui.Palette puts the shared colors in.</summary>
public partial class App : Application
{
#pragma warning disable WPF0001 // ThemeMode is marked experimental in .NET 10; it is the supported way to get Fluent controls with dark mode.
    protected override void OnStartup(StartupEventArgs e)
    {
        Palette.Choose(Environment.GetCommandLineArgs());
        ThemeMode = Palette.Dark ? ThemeMode.Dark : ThemeMode.Light;
        Palette.Apply(Resources);
        base.OnStartup(e);
    }
#pragma warning restore WPF0001
}
