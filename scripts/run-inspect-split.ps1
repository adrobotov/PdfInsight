$ErrorActionPreference = 'Stop'

# Second pass for dense pages: pages whose whole-page transcription was truncated at
# Vlm:MaxTokens are re-read in two regions via inspect_region (bbox from parse_pdf
# blocks, split along a free horizontal gap), recursively halving a region that is
# still too long. Results go to part-split.md, so a restart resumes.

$WorkDir = "$env:TEMP\pdfinsight-inspect"
$pdf = "C:\Users\User\Downloads\linalgebra (1).pdf"
$dll = "D:\Projects\AI\MCPserver01\src\PdfInsight.McpServer\bin\Release\net10.0\PdfInsight.McpServer.dll"
$partFile = Join-Path $WorkDir "part-split.md"
$logFile = Join-Path $WorkDir "progress-inspect-split.log"

$popplerDir = Split-Path (Get-Command pdftoppm).Source
$pdfInfo = Join-Path $popplerDir "pdfinfo.exe"

function Log($msg) {
  $line = "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] $msg"
  Add-Content -Path $logFile -Value $line -Encoding UTF8
}

# Anti-loop instruction: dense math pages make the small VLM repeat itself until it
# hits max_tokens. This extends the default region prompt with an explicit stop rule.
$AntiLoopInstruction = @"
You are an OCR engine. This cropped region of a page was extracted with low confidence, so re-read it from the image.

Rules:
1. Output only the corrected transcription of the region: no preamble or commentary.
2. Preserve the original language, exact wording, and line structure.
3. Render tables as Markdown tables (header row + "| --- |" separator) and formulas as LaTeX ($...$, $$...$$).
4. Do not invent or complete text that is not visible; transcribe only what you can read.
5. Transcribe each line exactly once. Never repeat a line, sentence, formula, or block you have already written. If you notice you are about to repeat content, stop immediately.
"@

# Pages already transcribed (by the workers) are not split again.
$done = @{}
foreach ($part in Get-ChildItem -Path $WorkDir -Filter 'part-*.md') {
  foreach ($match in [regex]::Matches((Get-Content $part.FullName -Raw), '(?m)^## Page (\d+)\r?$')) {
    $done[[int]$match.Groups[1].Value] = $true
  }
}

# Candidate pages: those reported as truncated in the worker logs. The worker log
# names are progress-inspect-<n>.log; the split log itself must be excluded.
$failed = @{}
foreach ($workerLog in Get-ChildItem -Path $WorkDir -Filter 'progress-inspect-*.log') {
  if ($workerLog.Name -eq 'progress-inspect-split.log') { continue }
  foreach ($match in [regex]::Matches((Get-Content $workerLog.FullName -Raw), 'page (\d+) ERROR')) {
    $failed[[int]$match.Groups[1].Value] = $true
  }
}
$todo = $failed.Keys | Where-Object { -not $done.ContainsKey($_) } | Sort-Object
Log "split pass started; candidates: $($todo -join ', ')"

$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = "dotnet"
$psi.Arguments = "`"$dll`""
$psi.RedirectStandardInput = $true
$psi.RedirectStandardOutput = $true
$psi.RedirectStandardError = $true
$psi.UseShellExecute = $false
$psi.CreateNoWindow = $true
$psi.WorkingDirectory = "D:\Projects\AI\MCPserver01"
$psi.EnvironmentVariables["PDFINSIGHT_Vlm__MaxTokens"] = "4096"

$proc = [System.Diagnostics.Process]::Start($psi)
$stdin = $proc.StandardInput
$stdout = $proc.StandardOutput
$requestId = 1

function Send($o) { $stdin.WriteLine(($o | ConvertTo-Json -Depth 10 -Compress)); $stdin.Flush() }
function Recv($id, $ms) {
  while ($true) {
    $t = $stdout.ReadLineAsync()
    if (-not $t.Wait($ms)) { throw "timeout waiting id $id" }
    $line = $t.Result
    if ($null -eq $line) { throw "stdout closed" }
    try { $msg = $line | ConvertFrom-Json } catch { continue }
    if ($msg.id -eq $id) { return $msg }
  }
}

function Invoke-Tool($name, $arguments, $timeoutMs) {
  $script:requestId++
  Send @{ jsonrpc="2.0"; id=$script:requestId; method="tools/call"; params=@{ name=$name; arguments=$arguments } }
  return Recv $script:requestId $timeoutMs
}

function Get-PageSize($page) {
  $info = & $pdfInfo -f $page -l $page $pdf 2>&1 | Out-String
  $match = [regex]::Match($info, 'Page\s+' + $page + '\s+size:\s+([\d.]+)\s+x\s+([\d.]+)\s+pts')
  if (-not $match.Success) { throw "cannot read page size for page $page" }
  return [pscustomobject]@{ Width = [double]$match.Groups[1].Value; Height = [double]$match.Groups[2].Value }
}

function Get-SplitY($page, $height) {
  $call = Invoke-Tool "parse_pdf" @{ path=$pdf; mode="fast"; pages="$page"; include_blocks=$true; include_markdown=$false; include_resource_links=$false } 120000
  if ($call.result.isError) { return $height / 2 }
  $parsed = $call.result.content[0].text | ConvertFrom-Json
  $blocks = $parsed.pages[0].blocks
  if (-not $blocks -or $blocks.Count -eq 0) { return $height / 2 }

  # Build the free vertical gaps between the text blocks.
  $spans = $blocks | ForEach-Object { [pscustomobject]@{ Bottom = [double]$_.bbox.bottom; Top = [double]$_.bbox.top } } | Sort-Object Bottom
  $gaps = @()
  $cursor = 0.0
  foreach ($span in $spans) {
    if ($span.Bottom -gt $cursor + 2) { $gaps += [pscustomobject]@{ Low = $cursor; High = $span.Bottom } }
    if ($span.Top -gt $cursor) { $cursor = $span.Top }
  }
  if ($height -gt $cursor + 2) { $gaps += [pscustomobject]@{ Low = $cursor; High = $height } }
  if ($gaps.Count -eq 0) { return $height / 2 }

  $middle = $height / 2
  $best = $gaps | Sort-Object { [Math]::Abs((($_.Low + $_.High) / 2) - $middle) } | Select-Object -First 1
  $split = ($best.Low + $best.High) / 2
  if ($split -lt $height * 0.15 -or $split -gt $height * 0.85) { return $height / 2 }
  return $split
}

function Read-Region($page, $width, $y, $h, $depth) {
  $bbox = @(0, $y, $width, $h)
  $call = Invoke-Tool "inspect_region" @{ path=$pdf; page=$page; bbox=$bbox; instruction=$AntiLoopInstruction } 600000
  $text = $call.result.content[0].text

  if (-not $call.result.isError) {
    return ($text | ConvertFrom-Json).markdown
  }

  if ($text -match 'max_tokens' -and $depth -lt 3) {
    $half = $h / 2
    $top = Read-Region $page $width ($y + $half) $half ($depth + 1)
    $bottom = Read-Region $page $width $y $half ($depth + 1)
    return "$top`n`n$bottom"
  }

  throw "inspect_region failed for page $page region y=$y h=$($h): $text"
}

try {
  $requestId++
  Send @{ jsonrpc="2.0"; id=$requestId; method="initialize"; params=@{ protocolVersion="2025-06-18"; capabilities=@{}; clientInfo=@{ name="inspect-split"; version="1.0" } } }
  $null = Recv $requestId 60000
  Send @{ jsonrpc="2.0"; method="notifications/initialized" }

  foreach ($page in $todo) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    try {
      $size = Get-PageSize $page
      $split = Get-SplitY $page $size.Height
      Log "page $page size=$($size.Width)x$($size.Height) splitY=$([math]::Round($split,1))"
      $top = Read-Region $page $size.Width $split ($size.Height - $split) 0
      $bottom = Read-Region $page $size.Width 0 $split 0
      $markdown = "$top`n`n$bottom"
      Add-Content -Path $partFile -Value "## Page $page`n$markdown`n" -Encoding UTF8
      Log "page $page ok in $([math]::Round($sw.Elapsed.TotalSeconds,1))s ($($markdown.Length) chars)"
    } catch {
      Log "page $page FAILED: $($_.Exception.Message)"
    }
  }

  Log "split pass finished"
} finally {
  if (-not $proc.HasExited) { $proc.Kill() }
}
