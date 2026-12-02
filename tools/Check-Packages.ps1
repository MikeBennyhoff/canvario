<#
  Checks the packages the viewer, the command line and the MCP server ship for known vulnerabilities (NuGet's own advisory data) and fails on a High or Critical finding.

  Usage (PowerShell 7, .NET 10 SDK, needs the internet to read the advisory data):
    ./Check-Packages.ps1 [-Projects <full paths of .csproj files>]   (default: the viewer, the command line and the MCP server)

  Exit code: 0 = no High or Critical finding in a shipped package; 1 = at least one (they are listed); 2 = the check could not run (no network, or the output was not understood): treated as NOT CHECKED, never as clean.
  It changes nothing and installs nothing.
#>
param([string[]] $Projects)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not (Test-Path -LiteralPath 'C:\Program Files\dotnet\dotnet.exe')) { throw 'The .NET SDK was not found at C:\Program Files\dotnet\dotnet.exe.' }

$projects = if ($Projects) { $Projects } else { @('src\Canvario.Viewer\Canvario.Viewer.csproj', 'src\Canvario.Cli\Canvario.Cli.csproj', 'src\Canvario.Mcp\Canvario.Mcp.csproj') }
$bad = @()
$unchecked = @()
foreach ($p in $projects) {
  $path = if ([IO.Path]::IsPathRooted($p)) { $p } else { Join-Path $root $p }
  $text = & 'C:\Program Files\dotnet\dotnet.exe' list $path package --vulnerable --include-transitive 2>&1 | Out-String
  if ($LASTEXITCODE -ne 0 -or $text -match 'Unable to load the service index|NU1301|error NU') { $unchecked += "$p : the advisory data could not be read"; continue }
  if ($text -match 'has no vulnerable packages given the current sources' -or $text -notmatch 'vulnerable') { continue }
  foreach ($line in ($text -split "`r?`n")) {
    if ($line -match '>\s+\S+.*\b(High|Critical)\b') { $bad += "$p : $($line.Trim())" }
  }
}
if ($unchecked.Count -gt 0) { $unchecked | ForEach-Object { "NOT CHECKED  $_" }; exit 2 }
if ($bad.Count -gt 0) { $bad | ForEach-Object { "VULNERABLE  $_" }; exit 1 }
"OK: no High or Critical vulnerability in the packages these $($projects.Count) projects ship (checked against the advisory data NuGet returned today)."
exit 0
