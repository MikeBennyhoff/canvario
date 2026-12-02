using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace Canvario.Ui;

/// <summary>The one color set of the Canvario Editor and the Canvario Reader, light and dark, and the Windows 11 window frame. Both apps compile this file in (Link, like ViewerLockdown),
/// so a color or a key is changed in one place. Every use in XAML is a DynamicResource of one of these keys.
/// INVARIANT: only looks. Nothing here touches a report, a file, the server or the cache; a failure leaves the plain window.
/// SEE: docs/design.md.</summary>
internal static class Palette
{
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);
    [StructLayout(LayoutKind.Sequential)] private struct Margins { public int Left, Right, Top, Bottom; }
    private const int DarkTitleBar = 20, SystemBackdrop = 38, Mica = 2;

    /// <summary>True when this run uses the dark set (Windows is dark, or --theme dark).</summary>
    public static bool Dark { get; private set; }

    public static bool SystemIsDark()
    {
        try { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int v && v == 0; }
        catch { return false; }
    }

    /// <summary>Reads --theme light|dark from the command line; anything else follows Windows.</summary>
    public static void Choose(string[] args)
    {
        var i = Array.IndexOf(args, "--theme");
        var arg = i >= 0 && i + 1 < args.Length ? args[i + 1] : "";
        Dark = arg == "dark" || (arg != "light" && SystemIsDark());
    }

    private static readonly string[] Keys =
    {
        "BgWindow", "BgPanel", "BgHeader", "BgBar", "BgCard", "BgHover", "BgPressed", "BgSelected", "BgInput", "BgButton",
        "Line", "LineButton", "FgPrimary", "FgSecondary",
        "Accent", "AccentFg", "AccentHover", "AccentSolid", "AccentSolidHover", "AccentSolidOn",
        "PillBg", "PillWarnBg", "PillWarnFg", "ChipNoBg", "ChipNoFg",
        "InfoBg", "InfoIcon", "ErrorBg", "ErrorFg", "ErrorIcon", "WarnBg", "WarnFg", "SelectBg", "SelectLine",
    };

    private static readonly string[] LightValues =
    {
        "#FFF3F3F3", "#B3FFFFFF", "#80FFFFFF", "#FFF7F8FA", "#FFFFFFFF", "#FFF0F0F0", "#FFE3E3E3", "#FFE3EEF9", "#FFFFFFFF", "#FFFFFFFF",
        "#FFE0E0E0", "#FFD1D1D1", "#FF1B1B1B", "#FF5F5F5F",
        "#FF0F6CBD", "#FFFFFFFF", "#FF115EA3", "#FF0F6CBD", "#FF115EA3", "#FF0B4F8A",
        "#FFE9F1FA", "#FFFFF1CC", "#FF6B4B00", "#FFE9ECEF", "#FF495057",
        "#FFE7F1FB", "#FF0F6CBD", "#FFFDE7E7", "#FF8A1C1C", "#FFC50F1F", "#FFFFF6DD", "#FF6B4E00", "#FFFFF3D6", "#FFE0B040",
    };

    private static readonly string[] DarkValues =
    {
        "#FF202020", "#CC2B2B2B", "#99202020", "#FF2B2B2B", "#FF2D2D2D", "#FF383838", "#FF454545", "#FF1F3A55", "#FF2D2D2D", "#FF383838",
        "#FF3D3D3D", "#FF4A4A4A", "#FFFFFFFF", "#FFB5B5B5",
        "#FF60A5E6", "#FF0B1F33", "#FF7DB6EC", "#FF0F6CBD", "#FF115EA3", "#FF0B4F8A",
        "#FF2D2D2D", "#FF4A3A12", "#FFFFD27A", "#FF3A3A3A", "#FFD0D0D0",
        "#FF1F3A55", "#FF60A5E6", "#FF4A1F1F", "#FFFFB4B4", "#FFFF8A8A", "#FF4A3A12", "#FFFFD27A", "#FF4A3A12", "#FF8A6D1F",
    };

    private static SolidColorBrush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!; b.Freeze(); return b; }

    /// <summary>Puts the whole color set for this run (light or dark) into a ResourceDictionary: Application.Resources, or a window's.</summary>
    public static void Apply(ResourceDictionary resources)
    {
        var values = Dark ? DarkValues : LightValues;
        for (var i = 0; i < Keys.Length; i++) resources[Keys[i]] = B(values[i]);
    }

    /// <summary>One color by key for code that cannot use a DynamicResource.</summary>
    public static string Hex(string key) => (Dark ? DarkValues : LightValues)[Array.IndexOf(Keys, key)];

    /// <summary>The state chip or pill colors: (background, text). The same four states in both apps.</summary>
    public static (string Back, string Fore) Chip(string state) => state switch
    {
        "problems" => (Hex("ErrorBg"), Hex("ErrorFg")),
        "new" => (Hex("InfoBg"), Dark ? "#FF9CCBF5" : "#FF1B4F8A"),
        "ok" => Dark ? ("#FF1E3A25", "#FF8FD9A0") : ("#FFE3F4E7", "#FF1B6E2E"),
        "warn" => (Hex("PillWarnBg"), Hex("PillWarnFg")),
        _ => (Hex("ChipNoBg"), Hex("ChipNoFg")),
    };

    /// <summary>Dark title bar and Mica where Windows supports it. Needs a window handle: call it from SourceInitialized.</summary>
    public static void ApplyFrame(Window w, bool mica)
    {
        try
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) return;
            var d = Dark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DarkTitleBar, ref d, sizeof(int));
            if (!mica || Environment.OSVersion.Version.Build < 22621) return;
            var type = Mica;
            if (DwmSetWindowAttribute(hwnd, SystemBackdrop, ref type, sizeof(int)) != 0) return;
            var m = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            DwmExtendFrameIntoClientArea(hwnd, ref m);
            if (HwndSource.FromHwnd(hwnd)?.CompositionTarget is { } ct) ct.BackgroundColor = Colors.Transparent;
            w.Background = Brushes.Transparent;
        }
        catch { /* the plain window is fine */ }
    }
}
