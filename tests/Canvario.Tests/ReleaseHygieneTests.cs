using System.Runtime.CompilerServices;

namespace Canvario.Tests;

/// <summary>Release hygiene (security plan S4): the CI runs the package vulnerability check, the publish script writes checksums and a package list, and the scripts start programs only by their full literal path.</summary>
public sealed class ReleaseHygieneTests
{
    private static string Canvario([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    [Fact]
    public void The_CI_fails_on_a_vulnerable_shipped_package_by_running_the_check_script()
    {
        var ci = File.ReadAllText(Path.Combine(Canvario(), ".github", "workflows", "ci.yml"));

        Assert.Contains("tools/Check-Packages.ps1", ci);
        Assert.Contains("pwsh", ci);
        Assert.True(File.Exists(Path.Combine(Canvario(), "tools", "Check-Packages.ps1")));
    }

    [Fact]
    public void The_check_script_covers_the_three_shipped_programs_and_treats_no_network_as_not_checked_never_as_clean()
    {
        var script = File.ReadAllText(Path.Combine(Canvario(), "tools", "Check-Packages.ps1"));

        foreach (var shipped in new[] { "Canvario.Viewer.csproj", "Canvario.Cli.csproj", "Canvario.Mcp.csproj" }) Assert.Contains(shipped, script);
        Assert.Contains("--vulnerable --include-transitive", script);
        Assert.Contains("NOT CHECKED", script);
        Assert.Contains("exit 2", script);
        Assert.Contains("exit 1", script);
    }

    [Fact]
    public void The_publish_script_writes_checksums_for_the_installer_and_the_app_and_a_package_list()
    {
        var script = File.ReadAllText(Path.Combine(Canvario(), "tools", "Publish-Viewer.ps1"));

        Assert.Contains("SHA256SUMS.txt", script);
        Assert.Contains("Get-FileHash", script);
        Assert.Contains("Canvario-packages.json", script);
        Assert.Contains("--include-transitive --format json", script);
        Assert.Contains("must not carry a path on the build machine", script);   // the package list is made public: no path of the build PC in it
    }

    [Fact]
    public void Every_script_starts_programs_by_their_full_literal_path()
    {
        foreach (var name in new[] { "Check-Packages.ps1", "Publish-Viewer.ps1" })
        {
            var script = File.ReadAllText(Path.Combine(Canvario(), "tools", name));
            Assert.DoesNotMatch(@"(?m)^\s*&\s+dotnet\b", script);               // never a bare name
            Assert.DoesNotMatch(@"&\s+\$env:", script);                          // never a path built from an environment variable
            Assert.Contains(@"'C:\Program Files\dotnet\dotnet.exe'", script);
        }
    }
}
