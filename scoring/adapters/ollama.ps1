<#
  Runs the Canvario scoring tasks against a model served by Ollama, then scores the answers.

  Example (PowerShell 7):
    ./ollama.ps1 -Canvasctl 'C:\tools\canvasctl.exe' -Root 'C:\canvario' -Model 'gemma3:27b' -Out 'C:\canvario\results\gemma3-27b'

  What it does: writes one prompt per task (canvasctl prompts), sends each to the model with temperature 0 and a context of -ContextTokens (default 8192), saves the raw reply as <task>.txt
  (a code fence or chatter around the recipe is fine), then runs canvasctl score. Re-running skips tasks that already have an answer, so a stopped run can resume.
  A 27B model can take a minute per task; the whole set can take half an hour. It runs one task at a time.
#>
param(
  [Parameter(Mandatory)] [string] $Canvasctl,
  [Parameter(Mandatory)] [string] $Root,
  [Parameter(Mandatory)] [string] $Model,
  [Parameter(Mandatory)] [string] $Out,
  [string] $Url = 'http://localhost:11434',
  [int] $TimeoutSeconds = 300,
  [int] $ContextTokens = 8192,      # without this a small default context can silently cut a long prompt and lower the score unfairly
  [int] $MaxReplyTokens = 3000,     # a recipe is far shorter; the cap stops a runaway reply
  [string] $SetVersion = ''         # the Git commit of the scoring set, written to run.json so the result can be reported fairly
)
$ErrorActionPreference = 'Stop'
# canvasctl is the one program started here, by the full path the caller gave: it must be rooted, exist, and be canvasctl.exe (never a bare name).
if (-not [IO.Path]::IsPathRooted($Canvasctl) -or [IO.Path]::GetFileName($Canvasctl) -ne 'canvasctl.exe') { throw "-Canvasctl must be the full path of canvasctl.exe: $Canvasctl" }
if (-not (Test-Path -LiteralPath $Canvasctl)) { throw "canvasctl not found at $Canvasctl" }
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$prompts = Join-Path $Out 'prompts'
& $Canvasctl prompts --root $Root --out-dir $prompts | Out-Host

foreach ($file in Get-ChildItem -LiteralPath $prompts -Filter '*.txt' | Sort-Object Name) {
  $id = [IO.Path]::GetFileNameWithoutExtension($file.Name)
  $answer = Join-Path $Out "$id.txt"
  if (Test-Path -LiteralPath $answer) { "skip  $id (already answered)"; continue }
  $body = @{ model = $Model; prompt = (Get-Content -Raw -LiteralPath $file.FullName); stream = $false; options = @{ temperature = 0; num_ctx = $ContextTokens; num_predict = $MaxReplyTokens } } | ConvertTo-Json -Depth 5
  $sw = [Diagnostics.Stopwatch]::StartNew()
  try {
    $r = Invoke-RestMethod -Uri "$Url/api/generate" -Method Post -Body $body -ContentType 'application/json' -TimeoutSec $TimeoutSeconds
    Set-Content -LiteralPath $answer -Value $r.response -Encoding utf8
    "done  $id ($([int]$sw.Elapsed.TotalSeconds)s)"
  } catch {
    "FAILED $id : $($_.Exception.Message)"
  }
}
@{ model = $Model; temperature = 0; contextTokens = $ContextTokens; maxReplyTokens = $MaxReplyTokens; setVersion = $SetVersion; finishedUtc = [DateTime]::UtcNow.ToString('o') } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Out 'run.json') -Encoding utf8
& $Canvasctl score --root $Root --answers $Out | Tee-Object -FilePath (Join-Path $Out 'score.md')
