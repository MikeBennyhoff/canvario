<#
  Builds the Canvario viewer so it runs on a Windows 11 PC with nothing else installed (self-contained, win-x64), and optionally the installer.

  Usage (PowerShell 7, .NET 10 SDK; for -Installer also Inno Setup 6):
    ./Publish-Viewer.ps1 -Out 'C:\full\path\to\empty-folder' [-Installer] [-Version 0.1.1]

  Result: <Out>\app\Canvario.exe and its files; with -Installer also <Out>\Canvario-Setup-<Version>.exe (signed only with -Sign: see docs/signing.md).
  It does not install anything, and signs only with -Sign.
#>
param(
  [Parameter(Mandatory)] [string] $Out,
  [string] $Version = '0.1.1',
  [switch] $Installer,
  [switch] $Sign,            # sign the exe and the installer with Azure Artifact Signing (see Sign-Release.ps1, docs/signing.md)
  [string] $SigningMetadata, # full path of the signing metadata json
  [string] $SigningDlib      # full path of Azure.CodeSigning.Dlib.dll
)
$ErrorActionPreference = 'Stop'
if ($Sign -and (-not $SigningMetadata -or -not $SigningDlib)) { throw '-Sign needs -SigningMetadata and -SigningDlib (full paths): see docs/signing.md.' }
if (-not [IO.Path]::IsPathRooted($Out)) { throw "Give a full path (starting with a drive letter): $Out" }
if ((Test-Path -LiteralPath $Out) -and (Get-ChildItem -LiteralPath $Out -Force | Select-Object -First 1)) { throw "The output folder is not empty: $Out" }
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$project = Join-Path $root 'src\Canvario.Viewer\Canvario.Viewer.csproj'
$app = Join-Path $Out 'app'
New-Item -ItemType Directory -Force -Path $app | Out-Null

# Programs are started by their full literal path, never a bare name or a path built from a variable.
if (-not (Test-Path -LiteralPath 'C:\Program Files\dotnet\dotnet.exe')) { throw 'The .NET SDK was not found at C:\Program Files\dotnet\dotnet.exe.' }
& 'C:\Program Files\dotnet\dotnet.exe' publish $project -c Release -r win-x64 --self-contained true -p:Version=$Version -p:DebugType=none -o $app --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
$exe = Join-Path $app 'Canvario.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw 'Canvario.exe was not produced' }
if ($Sign) { & (Join-Path $PSScriptRoot 'Sign-Release.ps1') -Files $exe -MetadataFile $SigningMetadata -Dlib $SigningDlib; if ($LASTEXITCODE -ne 0) { throw 'Signing the exe failed' } }
$mb = [math]::Round(((Get-ChildItem -LiteralPath $app -Recurse -File | Measure-Object Length -Sum).Sum) / 1MB, 1)
"Published: $exe ($mb MB in $((Get-ChildItem -LiteralPath $app -Recurse -File).Count) files)"

if ($Installer) {
  if (-not (Test-Path -LiteralPath 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe')) { throw 'Inno Setup 6 was not found at C:\Program Files (x86)\Inno Setup 6\ISCC.exe; install it or build without -Installer.' }
  $iss = Join-Path $root 'installer\Canvario.iss'
  & 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe' "/DAppVersion=$Version" "/DSourceDir=$app" "/DOutputDir=$Out" $iss | Select-Object -Last 4
  if ($LASTEXITCODE -ne 0) { throw 'Inno Setup failed' }
  "Installer: $(Join-Path $Out "Canvario-Setup-$Version.exe")"

  # Release hygiene: a checksum for the installer and the app, and the list of packages inside them, written beside the installer.
  # SHA256SUMS.txt lets anyone check a download; Canvario-packages.json is the resolved package list (name and version, with transitive packages) from NuGet, a plain bill of materials (not CycloneDX: that needs a tool installed).
  $setup = Join-Path $Out "Canvario-Setup-$Version.exe"
  if ($Sign) { & (Join-Path $PSScriptRoot 'Sign-Release.ps1') -Files $setup -MetadataFile $SigningMetadata -Dlib $SigningDlib; if ($LASTEXITCODE -ne 0) { throw 'Signing the installer failed' } }
  $sums = foreach ($f in @($setup, $exe)) { "{0}  {1}" -f (Get-FileHash -LiteralPath $f -Algorithm SHA256).Hash.ToLowerInvariant(), (Split-Path -Leaf $f) }
  Set-Content -LiteralPath (Join-Path $Out 'SHA256SUMS.txt') -Value $sums -Encoding ascii
  $sbom = & 'C:\Program Files\dotnet\dotnet.exe' list $project package --include-transitive --format json 2>&1 | Out-String
  if ($LASTEXITCODE -eq 0 -and $sbom.Trim().StartsWith('{')) {
    $sbom = $sbom -replace '"path":\s*"[^"]*[/\\]([^"/\\]+)"', '"path": "$1"'   # the file name only: a release file must not carry a path on the build machine
    Set-Content -LiteralPath (Join-Path $Out 'Canvario-packages.json') -Value $sbom -Encoding utf8
  } else { "Package list NOT written (dotnet list package failed); the checksums were." }
  "Checksums: $(Join-Path $Out 'SHA256SUMS.txt')"
}
