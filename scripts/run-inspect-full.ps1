$ErrorActionPreference = 'Stop'

# Orchestrator for the whole-book inspect_region run: starts N parallel workers
# (one stdio MCP server each, matching the VLM server's slot count), waits for them
# and merges their part files into a single markdown ordered by page number.

$WorkDir = "$env:TEMP\pdfinsight-inspect"
New-Item -ItemType Directory -Path $WorkDir -Force | Out-Null
$orchestratorLog = "$WorkDir\progress-orchestrator.log"
$totalPages = 525
# The VLM server keeps a single unified KV cache (n_ctx=8192) shared by all slots, so
# more than two full-page requests in flight overflow it ("Context size has been
# exceeded"). Two workers stay safely under the limit.
$workers = 2
$pdf = "C:\Users\User\Downloads\linalgebra (1).pdf"
$scriptDir = "D:\Projects\AI\MCPserver01\scripts"

function Log($msg) {
  $line = "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] $msg"
  Add-Content -Path $orchestratorLog -Value $line -Encoding UTF8
}

Set-Content -Path $orchestratorLog -Value "=== inspect_region run started ===" -Encoding UTF8

$started = @()
for ($i = 0; $i -lt $workers; $i++) {
  $p = Start-Process -FilePath "powershell.exe" `
    -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "$scriptDir\run-inspect-worker.ps1",
      '-WorkerIndex', "$i", '-WorkerCount', "$workers", '-TotalPages', "$totalPages",
      '-PdfPath', "`"$pdf`"", '-WorkDir', "`"$WorkDir`"") `
    -RedirectStandardOutput "$WorkDir\stdout-$i.log" `
    -RedirectStandardError "$WorkDir\stderr-$i.log" `
    -WindowStyle Hidden -PassThru
  $started += $p
  Log "worker $i started (PID $($p.Id))"
}

foreach ($p in $started) {
  $p.WaitForExit()
  Log "worker $($p.Id) exited with code $($p.ExitCode)"
}

# Merge part files in page order.
$pages = @{}
foreach ($part in Get-ChildItem -Path $WorkDir -Filter 'part-*.md') {
  $text = Get-Content $part.FullName -Raw
  $headers = [regex]::Matches($text, '(?m)^## Page (\d+)\r?$')
  for ($i = 0; $i -lt $headers.Count; $i++) {
    $number = [int]$headers[$i].Groups[1].Value
    $start = $headers[$i].Index + $headers[$i].Length
    $length = if ($i + 1 -lt $headers.Count) { $headers[$i + 1].Index - $start } else { $text.Length - $start }
    $pages[$number] = $text.Substring($start, $length).Trim()
  }
}

$merged = "$WorkDir\full-inspect.md"
$builder = [System.Text.StringBuilder]::new()
foreach ($number in ($pages.Keys | Sort-Object)) {
  [void]$builder.AppendLine("## Page $number")
  [void]$builder.AppendLine($pages[$number])
  [void]$builder.AppendLine()
}
Set-Content -Path $merged -Value $builder.ToString() -Encoding UTF8

Log "merged $($pages.Count) pages into $merged"
Log "=== inspect_region run finished ==="