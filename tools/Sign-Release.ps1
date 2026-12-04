<#
  Signs Windows files (installers, exes) with Azure Artifact Signing (formerly Trusted Signing) and checks each signature.

  Usage (PowerShell 7, on the build PC):
    ./Sign-Release.ps1 -Files 'F:\full\path\Canvario-Setup-0.1.1.exe','F:\full\path\app\Canvario.exe' -MetadataFile 'F:\full\path\signing-metadata.json' -Dlib 'F:\full\path\Azure.CodeSigning.Dlib.dll'

  Needs (docs/signing.md has the one-time setup, mostly done by a person in the Azure portal):
    - the signing account, certificate profile and an identity that may sign (the "Artifact Signing Certificate Profile Signer" role)
    - a sign-in for that identity. In GitHub Actions: the azure/login step before this script (no secret). On a PC: AZURE_TENANT_ID,
      AZURE_CLIENT_ID, AZURE_CLIENT_SECRET in this session (a service principal made for signing only)
    - signtool.exe from the Windows SDK and Azure.CodeSigning.Dlib.dll from the Microsoft.ArtifactSigning.Client NuGet package
    - the metadata file: Endpoint, CodeSigningAccountName, CertificateProfileName (see tools/signing-metadata.example.json); it holds no secret
  Sign only the installer and the main exes, not every DLL: Basic allows 5,000 signatures a month and each signed file counts one.
  It never prints a secret, never signs a file that is already signed by the same publisher unless -Force, and exits non-zero if any file fails to sign or to verify.
#>
param(
  [Parameter(Mandatory)] [string[]] $Files,
  [Parameter(Mandatory)] [string] $MetadataFile,
  [Parameter(Mandatory)] [string] $Dlib,
  [string] $Timestamp = 'http://timestamp.acs.microsoft.com',
  [switch] $Force
)
$ErrorActionPreference = 'Stop'
foreach ($p in @($MetadataFile, $Dlib) + $Files) { if (-not [IO.Path]::IsPathRooted($p)) { throw "Give a full path (starting with a drive letter): $p" } }
foreach ($p in @($MetadataFile, $Dlib) + $Files) { if (-not (Test-Path -LiteralPath $p)) { throw "Not found: $p" } }

# signtool by full literal path: the newest x64 one in the Windows SDK
$signtool = Get-ChildItem -Path 'C:\Program Files (x86)\Windows Kits\10\bin\*\x64\signtool.exe' -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
if (-not $signtool) { throw 'signtool.exe was not found under C:\Program Files (x86)\Windows Kits\10\bin. Install the Windows SDK (Signing Tools for Desktop Apps).' }

# the metadata file must have the three fields and nothing that looks like a secret
$meta = Get-Content -LiteralPath $MetadataFile -Raw | ConvertFrom-Json
foreach ($f in 'Endpoint', 'CodeSigningAccountName', 'CertificateProfileName') { if (-not $meta.$f -or $meta.$f -like '<*') { throw "The metadata file has no value for $f (copy tools/signing-metadata.example.json and fill it in)." } }
if ((Get-Content -LiteralPath $MetadataFile -Raw) -match '(?i)secret|password|key"') { throw 'The metadata file must hold no secret: remove it. Sign-in comes from the AZURE_* environment variables.' }
# In GitHub Actions the azure/login step has already signed in. A PC's own Azure sign-in is never used by accident.
if ($env:GITHUB_ACTIONS -ne 'true') {
  foreach ($v in 'AZURE_TENANT_ID', 'AZURE_CLIENT_ID', 'AZURE_CLIENT_SECRET') {
    if (-not [Environment]::GetEnvironmentVariable($v)) { throw "$v is not set in this session. Set the three AZURE_* variables for the signing service principal (docs/signing.md)." }
  }
}

$fails = 0
foreach ($file in $Files) {
  $name = Split-Path -Leaf $file
  $sig = Get-AuthenticodeSignature -LiteralPath $file
  if ($sig.Status -eq 'Valid' -and -not $Force) { "SKIP  $name  already signed by $($sig.SignerCertificate.Subject)"; continue }
  & $signtool sign /v /fd SHA256 /tr $Timestamp /td SHA256 /dlib $Dlib /dmdf $MetadataFile $file 2>&1 | ForEach-Object { if ($_ -notmatch '(?i)secret|password') { $_ } } | Select-Object -Last 6
  if ($LASTEXITCODE -ne 0) { "FAIL  $name  signtool exit $LASTEXITCODE"; $fails++; continue }
  & $signtool verify /pa /q $file 2>&1 | Out-Null
  if ($LASTEXITCODE -ne 0) { "FAIL  $name  signed, but the signature does not verify"; $fails++; continue }
  $sig = Get-AuthenticodeSignature -LiteralPath $file
  "PASS  $name  signed by $($sig.SignerCertificate.Subject)"
}
if ($fails -eq 0) { 'ALL SIGNED' } else { "$fails FAILED" }
exit $fails
