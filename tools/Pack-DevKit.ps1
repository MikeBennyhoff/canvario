<#
.SYNOPSIS
  Builds the two NuGet packages of the Canvario developer kit into a local folder feed. Publishes nothing.
.DESCRIPTION
  BPS.Canvario       the renderer library (Hierarchy\ left out)
  BPS.Canvario.Tool  canvasctl as a .NET tool
  Run from anywhere. -Out is the folder that becomes the feed (created if missing); the default is canvario\artifacts\feed, which the starters' nuget.config reads.
  To use it:  dotnet add package BPS.Canvario --source <Out>      and      dotnet tool install BPS.Canvario.Tool --add-source <Out> --tool-path <folder>
#>
param(
    [string]$Out = [System.IO.Path]::GetFullPath([System.IO.Path]::Combine($PSScriptRoot, '..', 'artifacts', 'feed')),
    [string]$Configuration = 'Release',
    # The public repository address. Give it for a release build so the packages carry it; a local build leaves it out.
    [string]$RepoUrl = ''
)
$ErrorActionPreference = 'Stop'
# $kit is the folder that holds tools\: the canvario folder in the private repository, the repository root in the public one.
$kit = [System.IO.Path]::GetFullPath([System.IO.Path]::Combine($PSScriptRoot, '..'))
$publicLib = [System.IO.Path]::Combine($kit, 'src', 'BPS.Canvario', 'BPS.Canvario.csproj')
$lib = if (Test-Path -LiteralPath $publicLib) { $publicLib } else { [System.IO.Path]::GetFullPath([System.IO.Path]::Combine($kit, '..', 'src', 'DataBridge.Canvas', 'BPS.Canvario.csproj')) }
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path

$projects = @($lib, [System.IO.Path]::Combine($kit, 'src', 'Canvario.Cli', 'Canvario.Cli.csproj'))
$repoProps = if ($RepoUrl) { @("-p:RepositoryUrl=$RepoUrl", "-p:PackageProjectUrl=$RepoUrl", '-p:RepositoryType=git') } else { @() }
foreach ($p in $projects) {
    & 'C:\Program Files\dotnet\dotnet.exe' pack $p -c $Configuration -o $Out -p:OpenPackage=true @repoProps --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "pack failed for $p" }
}
Get-ChildItem $Out -Include '*.nupkg' -Recurse | ForEach-Object { '{0}  {1:N1} MB' -f $_.Name, ($_.Length / 1MB) }
