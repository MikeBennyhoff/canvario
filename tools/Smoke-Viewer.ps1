<#
  Drives the real Canvario window end to end and prints PASS or FAIL for each step. Windows only; it opens the viewer on screen for about a minute.
  It reads the window through Windows UI Automation, edits a COPY of an example, and removes its work folder at the end.

  Usage (PowerShell 7):
    ./Smoke-Viewer.ps1 -Exe 'C:\full\path\to\Canvario.exe' -Examples 'C:\full\path\to\examples' -Work 'C:\some\empty\folder'

  Steps: opens a report; a valid edit raises the banner and does not change the page; a bad save shows the error and keeps the last good page;
  the History panel lists the versions; putting an old version back restores the file; the full path is shown and Copy path works; View code shows, edits and saves the file and refuses a save when the file changed underneath; the saved PDF is a real PDF; the built-in --selftest passes.
  Exit code: the number of FAILed steps (0 = all passed).
#>
param(
  [Parameter(Mandatory)] [string] $Exe,
  [Parameter(Mandatory)] [string] $Examples,
  [Parameter(Mandatory)] [string] $Work
)
$ErrorActionPreference = 'Stop'
foreach ($p in @($Exe, $Examples, $Work)) { if (-not [IO.Path]::IsPathRooted($p)) { throw "Give full paths (starting with a drive letter): $p" } }
if (-not (Test-Path -LiteralPath $Exe)) { throw "Viewer not found: $Exe" }
if ([IO.Path]::GetFileName($Exe) -ne 'Canvario.exe') { throw "-Exe must be the full path of Canvario.exe, not another program: $Exe" }

# The viewer is the one program this script starts, by the full path the caller gave (checked above), never a bare name:
# CreateProcess with a full path, no shell lookup, so Windows never asks "which program?".
function Launch([string[]]$Arguments) {
  $psi = New-Object Diagnostics.ProcessStartInfo
  $psi.FileName = $Exe
  $psi.UseShellExecute = $false
  foreach ($a in $Arguments) { [void]$psi.ArgumentList.Add($a) }
  [Diagnostics.Process]::Start($psi)
}
if ((Test-Path -LiteralPath $Work) -and (Get-ChildItem -LiteralPath $Work -Force | Select-Object -First 1)) { throw "The work folder is not empty: $Work" }
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes

$fails = 0
function Step($name, [bool]$ok, $detail = '') { if ($ok) { "PASS  $name" } else { "FAIL  $name  $detail"; $script:fails++ } }
function WaitFor([scriptblock]$cond, [int]$ms = 15000) { $sw = [Diagnostics.Stopwatch]::StartNew(); while ($sw.ElapsedMilliseconds -lt $ms) { if (& $cond) { return $true }; [Threading.Thread]::Sleep(250) }; return $false }

$recipe = Join-Path $Work 'recipe.json'
New-Item -ItemType Directory -Force -Path $Work | Out-Null
Copy-Item -LiteralPath (Join-Path $Examples '05-bar-by-stage.json') -Destination $recipe
Copy-Item -LiteralPath (Join-Path $Examples 'sources.json') -Destination $Work
Copy-Item -LiteralPath (Join-Path $Examples 'data') -Destination (Join-Path $Work 'data') -Recurse
$original = Get-Content -Raw -LiteralPath $recipe

$proc = Launch @($recipe)
try {
  function Root { $proc.Refresh(); if ($proc.MainWindowHandle -eq 0) { return $null }; [Windows.Automation.AutomationElement]::FromHandle($proc.MainWindowHandle) }
  function Names { $r = Root; if (-not $r) { return @() }; $r.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name } | Where-Object { $_ } }
  function Has($pattern) { [bool]((Names) -match $pattern) }
  function Find($name) { $r = Root; if (-not $r) { return $null }; $r.FindFirst([Windows.Automation.TreeScope]::Descendants, (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, $name))) }

  Step 'the report opens' (WaitFor { $proc.Refresh(); $proc.MainWindowTitle -like 'Amount by stage*' } 60000) "title is [$($proc.MainWindowTitle)]"
  Step 'no banner or error at first' (-not (Has 'new version') -and -not (Has 'not valid JSON'))
  [Threading.Thread]::Sleep(1500)

  # a valid edit by "an AI": banner, page unchanged
  Set-Content -LiteralPath $recipe -Value ($original -replace '"title": "Amount by stage"', '"title": "Amount by stage, edited"') -NoNewline
  Step 'a valid edit raises the banner' (WaitFor { Has 'new version' })
  Step 'the banner says what changed' (WaitFor { Has 'title changed' } 6000) ((Names | Where-Object { $_ -match 'new version' }) -join ' | ')
  $proc.Refresh(); Step 'the page did not change by itself' ($proc.MainWindowTitle -like 'Amount by stage — *' -or $proc.MainWindowTitle -eq 'Amount by stage — Canvario') "title is [$($proc.MainWindowTitle)]"

  # a bad save: error, last good page kept
  Set-Content -LiteralPath $recipe -Value ($original -replace '"blocks"', '"blocks_broken"') -NoNewline
  Step 'a bad save shows what is wrong' (WaitFor { Has 'blocks' -and (Has 'last good version') })
  Step 'the last good page is kept' (Has 'Opportunity amount by stage')

  # the History panel
  # (the menu can take a moment to answer, so try a few times before calling it a failure)
  $opened = $false
  for ($try = 1; $try -le 5 -and -not $opened; $try++) {
    $view = Find 'View'
    if ($view) { try { $null = $view.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand() } catch { } }
    [Threading.Thread]::Sleep(600)
    $hist = Find 'History'
    if ($hist) { try { $hist.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() } catch { try { $hist.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle() } catch { } } }
    $opened = WaitFor { (Names | Where-Object { $_ -match 'good|had problems' -and $_ -match 'bytes' }).Count -ge 3 } 4000
  }
  Step 'the History panel opens and lists the versions' $opened ((Names | Where-Object { $_ -match 'bytes' }) -join ' | ')

  $historyDir = Join-Path $Work '.canvario\history\recipe.json'
  $files = @(Get-ChildItem -LiteralPath $historyDir -Filter '*.json' -ErrorAction SilentlyContinue)
  Step 'history files are kept beside the recipe, the bad one marked' ($files.Count -ge 3 -and (@($files | Where-Object Name -like '*_bad.json')).Count -ge 1) "found $($files.Count)"

  # put the oldest version (the original) back through the real window
  if ($opened) {
    $items = @((Names) | Where-Object { $_ -match 'bytes' })
    $r = Root
    $oldest = $r.FindAll([Windows.Automation.TreeScope]::Descendants, (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::NameProperty, ($items | Select-Object -Last 1))))
    $null = ($oldest | Select-Object -First 1).GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
    [Threading.Thread]::Sleep(300)
    (Find 'Put this version back').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Step 'putting the oldest version back restores the file' (WaitFor { (Get-Content -Raw -LiteralPath $recipe) -eq $original }) 'file content differs'
    Step 'the error message goes away after the revert' (WaitFor { -not (Has 'last good version') })
  } else {
    Step 'putting the oldest version back restores the file' $false 'skipped: the History panel did not open'
    Step 'the error message goes away after the revert' $false 'skipped: the History panel did not open'
  }

  # the full path at the bottom, and Copy path
  function FindId($id) { $r = Root; if (-not $r) { return $null }; $r.FindFirst([Windows.Automation.TreeScope]::Descendants, (New-Object Windows.Automation.PropertyCondition([Windows.Automation.AutomationElement]::AutomationIdProperty, $id))) }
  function ValueOf($el) { if ($el) { try { $el.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { $null } } }
  Step 'the full path of the file is shown at the bottom' (WaitFor { (ValueOf (FindId 'PathText')) -eq $recipe }) "shows [$(ValueOf (FindId 'PathText'))]"
  Set-Clipboard -Value 'not the path yet'
  $copy = Find 'Copy path'
  if ($copy) { $copy.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
  Step 'Copy path puts the full path on the clipboard' (WaitFor { (Get-Clipboard -Raw).Trim() -eq $recipe } 3000) "clipboard is [$(Get-Clipboard -Raw)]"

  # View code: opens with the file's text, an edit saves through the same safeguards, and the page follows
  $codeOpened = $false
  for ($try = 1; $try -le 5 -and -not $codeOpened; $try++) {
    $view = Find 'View'
    if ($view) { try { $null = $view.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand() } catch { } }
    [Threading.Thread]::Sleep(600)
    $cm = Find 'Report code'
    if ($cm) { try { $cm.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() } catch { try { $cm.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle() } catch { } } }
    $codeOpened = WaitFor { (ValueOf (FindId 'CodeBox')) -eq $original } 4000
  }
  Step 'View code shows the report file as text' $codeOpened "box has [$((ValueOf (FindId 'CodeBox')) | Out-String | ForEach-Object { $_.Length }) chars]"
  if ($codeOpened) {
    $edited = $original -replace '"title": "Amount by stage"', '"title": "Amount by stage, typed in the viewer"'
    (FindId 'CodeBox').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($edited)
    Step 'typing in the code box enables Save' (WaitFor { (Find 'Save').Current.IsEnabled } 3000)
    (Find 'Save').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Step 'Save writes the typed text to the file' (WaitFor { (Get-Content -Raw -LiteralPath $recipe) -eq $edited }) 'file content differs'
    Step 'the page follows a valid save at once' (WaitFor { $proc.Refresh(); $proc.MainWindowTitle -like '*typed in the viewer*' }) "title is [$($proc.MainWindowTitle)]"
    # an AI saves the file while the person is mid-edit: Save must be refused and the AI's text kept
    (FindId 'CodeBox').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($edited + ' ')
    Set-Content -LiteralPath $recipe -Value $original -NoNewline
    [Threading.Thread]::Sleep(1500)
    $s = Find 'Save'
    if ($s -and $s.Current.IsEnabled) { $s.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
    [Threading.Thread]::Sleep(800)
    Step 'Save is refused when the file changed underneath the editor' ((Get-Content -Raw -LiteralPath $recipe) -eq $original) 'the AI text was overwritten'

    # the toolbar: View code follows the menu, the live check speaks while typing, Copy AI instructions, Refresh, Copy for AI on the red bar
    $vc = Find 'View code'
    $state = if ($vc) { try { $vc.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Current.ToggleState } catch { 'none' } } else { 'missing' }
    Step 'the toolbar has Refresh, View code and Save, and View code follows the menu' ((Find 'Refresh') -and (Find 'Save') -and "$state" -eq 'On') "View code state: $state"
    (FindId 'CodeBox').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('{ "id": ')
    Step 'typing broken text shows the problem and its line under the code box' (WaitFor { (Has 'Not valid yet') -and (Has 'Line 1') } 10000) ((Names | Where-Object { $_ -match 'valid' }) -join ' | ')
    (FindId 'CodeBox').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($original)
    Step 'putting good text back says it looks valid' (WaitFor { Has 'Looks valid' } 10000)
    Set-Clipboard -Value 'nothing yet'
    $ai = Find 'Copy AI instructions'
    if ($ai) { $ai.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
    Step 'Copy AI instructions copies the rules with this file named first' (WaitFor { $c = Get-Clipboard -Raw; $c -like "Report file: $recipe*" -and $c -match 'highlights' } 3000) "clipboard starts [$((Get-Clipboard -Raw).Substring(0, [Math]::Min(60, (Get-Clipboard -Raw).Length)))]"
    $rf = Find 'Refresh'
    if ($rf) { $rf.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
    [Threading.Thread]::Sleep(800)
    Step 'Refresh leaves the window working' ((Root) -ne $null -and -not $proc.HasExited)
    Set-Content -LiteralPath $recipe -Value ($original -replace '"blocks"', '"blocks_broken"') -NoNewline
    Step 'a bad file shows the red bar again' (WaitFor { (Has 'last good version') } 8000)
    Set-Clipboard -Value 'nothing yet'
    $ce = Find 'Copy for AI'
    if ($ce) { $ce.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
    Step 'Copy for AI on the red bar copies the file and the problems' (WaitFor { $c = Get-Clipboard -Raw; $c -like "Report file: $recipe*" -and $c -match 'Problems:' -and $c -match 'blocks' } 3000) "clipboard is [$(Get-Clipboard -Raw)]"
    Set-Content -LiteralPath $recipe -Value $original -NoNewline
  }
} finally {
  if ($proc -and -not $proc.HasExited) { $null = $proc.CloseMainWindow(); if (-not $proc.WaitForExit(5000)) { Stop-Process -Id $proc.Id -Force } }
}

# Select an area: starts Select, clicks the first bar through the browser's own input path, checks what was selected, outlined and copied as a picture
$selOut = Join-Path $Work 'selecttest.json'
$p4 = Launch @('--selecttest', $selOut, $recipe)
$done4 = $p4.WaitForExit(60000)
$sel = if (Test-Path -LiteralPath $selOut) { Get-Content -Raw -LiteralPath $selOut | ConvertFrom-Json } else { $null }
Step 'Select an area picks a bar, outlines it and copies a picture' ($done4 -and $p4.ExitCode -eq 0 -and $sel -and $sel.ok) (($sel.steps) -join ' | ')

# PDF
$pdf = Join-Path $Work 'report.pdf'
$p2 = Launch @('--pdf', $pdf, $recipe)
$done = $p2.WaitForExit(60000)
Step 'save as PDF exits with 0' ($done -and $p2.ExitCode -eq 0) "exit $($p2.ExitCode)"
$bytes = if (Test-Path -LiteralPath $pdf) { [IO.File]::ReadAllBytes($pdf) } else { @() }
Step 'the PDF is a real PDF with content' ($bytes.Length -gt 2000 -and [Text.Encoding]::ASCII.GetString($bytes, 0, 4) -eq '%PDF') "size $($bytes.Length)"

# picture and web page
$png = Join-Path $Work 'page.png'
$p5 = Launch @('--png', $png, '--width', '1200', $recipe)
$done5 = $p5.WaitForExit(60000)
$pb = if (Test-Path -LiteralPath $png) { [IO.File]::ReadAllBytes($png) } else { @() }
$pngOk = $pb.Length -gt 3000 -and $pb[0] -eq 0x89 -and [Text.Encoding]::ASCII.GetString($pb, 1, 3) -eq 'PNG'
$pngWidth = if ($pb.Length -gt 24) { ([int]$pb[16] * 16777216) + ([int]$pb[17] * 65536) + ([int]$pb[18] * 256) + [int]$pb[19] } else { 0 }
Step 'Save as PNG at 1200 wide writes a real PNG of that width' ($done5 -and $p5.ExitCode -eq 0 -and $pngOk -and $pngWidth -eq 1200) "exit $($p5.ExitCode), size $($pb.Length), width $pngWidth"
$html = Join-Path $Work 'page.html'
$p6 = Launch @('--html', $html, $recipe)
$done6 = $p6.WaitForExit(60000)
$ht = if (Test-Path -LiteralPath $html) { Get-Content -Raw -LiteralPath $html } else { '' }
Step 'Save as web page writes one self-contained page' ($done6 -and $p6.ExitCode -eq 0 -and $ht.Length -gt 2000 -and $ht -match 'data-canvario-block' -and $ht -notmatch '(src|href)="https?:') "exit $($p6.ExitCode), size $($ht.Length)"

# find on the page: visible text only, never markup
$findOut = Join-Path $Work 'find.json'
$p7 = Launch @('--findtest', $findOut, 'Negotiation|rpt-chart|zzzz-nothing', $recipe)
$done7 = $p7.WaitForExit(60000)
$fj = if (Test-Path -LiteralPath $findOut) { Get-Content -Raw -LiteralPath $findOut | ConvertFrom-Json } else { $null }
$said = if ($fj -and $fj.ok) { @($fj.results | ForEach-Object { $_.said }) } else { @() }
Step 'Find on the page finds visible text, and not a class name or a word that is not there' ($done7 -and $p7.ExitCode -eq 0 -and $said.Count -eq 3 -and $said[0] -match '^1 of \d+$' -and $said[1] -eq 'Not found' -and $said[2] -eq 'Not found') "said: $($said -join ' | ')"

# copy for email: picture, html and text on the clipboard, and the picture file is a real PNG
$emailOut = Join-Path $Work 'email.json'
$p8 = Launch @('--emailtest', $emailOut, $recipe)
$done8 = $p8.WaitForExit(60000)
$ej = if (Test-Path -LiteralPath $emailOut) { Get-Content -Raw -LiteralPath $emailOut | ConvertFrom-Json } else { $null }
Step 'Copy for email puts the picture, the html and the text on the clipboard' ($done8 -and $p8.ExitCode -eq 0 -and $ej -and $ej.ok) (($ej.steps) -join ' | ')

# a saved page opens read only and says it is a past copy (the page written by "Save as web page" just above)
$pageNoteOut = Join-Path $Work 'pagenote.txt'
$p11 = Launch @('--noticetest', $pageNoteOut, $html)
$done11 = $p11.WaitForExit(60000)
$pn = if (Test-Path -LiteralPath $pageNoteOut) { Get-Content -Raw -LiteralPath $pageNoteOut } else { '' }
Step 'a saved page opens read only and says it is not live' ($done11 -and $p11.ExitCode -eq 0 -and $pn -match 'Saved page from' -and $pn -match 'not live') "notice: $pn"

# open report requests: the window builds from a list file, shows the ask and the part pointed at, and lists the right number
$reqDir = Join-Path $Work 'reqs'
New-Item -ItemType Directory -Force -Path $reqDir | Out-Null
$reqList = Join-Path $reqDir 'requests.json'
Set-Content -LiteralPath $reqList -Encoding UTF8 -Value '{ "kind": "canvario-requests", "requests": [ { "requestId": "r1", "title": "Yellow bar", "note": "Make it yellow. Selected part: bar Negotiation.", "status": "open", "file": "request-r1.json" }, { "requestId": "r2", "title": "Other", "status": "open", "file": "request-r2.json" } ] }'
$reqOut = Join-Path $Work 'requests.txt'
$p12 = Launch @('--requeststest', $reqOut, $reqList)
$done12 = $p12.WaitForExit(60000)
$rt = if (Test-Path -LiteralPath $reqOut) { Get-Content -Raw -LiteralPath $reqOut } else { '' }
Step 'Open report requests lists the requests with the ask and the selected part' ($done12 -and $p12.ExitCode -eq 0 -and $rt -match 'items=2' -and $rt -match 'Selected part') "window: $rt"

# the export notice: a folder with an expired export marker says so in the real window
$marker = Join-Path $Work '.canvario-export.json'
Set-Content -LiteralPath $marker -Value '{ "client": "Demo", "exportedUtc": "2026-01-01T00:00:00.0000000Z", "expiresUtc": "2026-01-15T00:00:00.0000000Z" }' -Encoding UTF8
$noticeOut = Join-Path $Work 'notice.txt'
$p9 = Launch @('--noticetest', $noticeOut, $recipe)
$done9 = $p9.WaitForExit(60000)
$nt = if (Test-Path -LiteralPath $noticeOut) { Get-Content -Raw -LiteralPath $noticeOut } else { '' }
Remove-Item -LiteralPath $marker -Force -ErrorAction SilentlyContinue
Step 'a report folder with an expired export says the data has expired' ($done9 -and $p9.ExitCode -eq 0 -and $nt -match 'EXPIRED') "notice: $nt"

# the checksum: data that no longer matches the marker is called out
Set-Content -LiteralPath $marker -Value '{ "client": "Demo", "exportedUtc": "2026-11-14T00:00:00.0000000Z", "expiresUtc": "2099-01-01T00:00:00.0000000Z", "tables": [ { "schema": "salesforce", "table": "Opportunity", "file": "data/salesforce/Opportunity.csv", "sha256": "0000000000000000000000000000000000000000000000000000000000000000" } ] }' -Encoding UTF8
$p10 = Launch @('--noticetest', $noticeOut, $recipe)
$done10 = $p10.WaitForExit(60000)
$nt2 = if (Test-Path -LiteralPath $noticeOut) { Get-Content -Raw -LiteralPath $noticeOut } else { '' }
Remove-Item -LiteralPath $marker -Force -ErrorAction SilentlyContinue
Step 'exported data that no longer matches its checksum is called out' ($done10 -and $p10.ExitCode -eq 0 -and $nt2 -match 'DATA CHANGED' -and $nt2 -match 'Opportunity.csv') "notice: $nt2"

# lockdown, in the running window
$result = Join-Path $Work 'selftest.json'
$p3 = Launch @('--selftest', $result)
$done3 = $p3.WaitForExit(90000)
$json = if (Test-Path -LiteralPath $result) { Get-Content -Raw -LiteralPath $result | ConvertFrom-Json } else { $null }
Step 'the live lockdown self-test passes' ($done3 -and $p3.ExitCode -eq 0 -and $json -and $json.ok) "exit $($p3.ExitCode)"

Remove-Item -LiteralPath $Work -Recurse -Force -ErrorAction SilentlyContinue
"$fails step(s) failed."
if ($fails -eq 0) { 'ALL PASSED' }
exit $fails
