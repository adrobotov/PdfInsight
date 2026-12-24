$ErrorActionPreference = 'Stop'

# Full hybrid parse of the whole book, range by range, with cache-backed resume.
# Each range is a separate tools/call; already-cached ranges return instantly.
# Writes a combined markdown and a progress log.

$work = "$env:TEMP\pdfinsight-hybrid"
New-Item -ItemType Directory -Path $work -Force | Out-Null
$log = "$work\progress.log"
$full = "$work\full.md"
$dll = "D:\Projects\AI\MCPserver01\src\PdfInsight.McpServer\bin\Release\net10.0\PdfInsight.McpServer.dll"
$pdf = "C:\Users\User\Downloads\linalgebra (1).pdf"

function Log($msg) {
  $line = "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] $msg"
  Add-Content -Path $log -Value $line -Encoding UTF8
}

Set-Content -Path $log -Value "=== full hybrid run started ===" -Encoding UTF8
Set-Content -Path $full -Value "" -Encoding UTF8

$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = "dotnet"
$psi.Arguments = "`"$dll`""
$psi.RedirectStandardInput = $true
$psi.RedirectStandardOutput = $true
$psi.RedirectStandardError = $true
$psi.UseShellExecute = $false
$psi.CreateNoWindow = $true
$psi.WorkingDirectory = "D:\Projects\AI\MCPserver01"
$psi.EnvironmentVariables["PDFINSIGHT_Pipeline__MaxParallelVlm"] = "4"

$proc = [System.Diagnostics.Process]::Start($psi)
$stdin = $proc.StandardInput
$stdout = $proc.StandardOutput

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

try {
  Send @{ jsonrpc="2.0"; id=1; method="initialize"; params=@{ protocolVersion="2025-06-18"; capabilities=@{}; clientInfo=@{ name="hybrid-run"; version="1.0" } } }
  $init = Recv 1 60000
  Log "initialize ok"
  Send @{ jsonrpc="2.0"; method="notifications/initialized" }

  $total = 525
  $size = 30
  for ($start = 1; $start -le $total; $start += $size) {
    $end = [Math]::Min($start + $size - 1, $total)
    $range = "$start-$end"
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    try {
      Send @{ jsonrpc="2.0"; id=2; method="tools/call"; params=@{ name="parse_pdf"; arguments=@{ path=$pdf; mode="hybrid"; pages=$range; include_blocks=$false; include_markdown=$true; include_resource_links=$false } } }
      $call = Recv 2 900000
      $text = $call.result.content[0].text
      if ($call.result.isError) {
        Log "range $range ERROR: $text"
      } else {
        $j = $text | ConvertFrom-Json
        $md = ($j.pages | ForEach-Object { "## Page $($_.page)`n$($_.markdown)" }) -join "`n`n"
        Add-Content -Path $full -Value $md -Encoding UTF8
        Log "range $range ok in $([math]::Round($sw.Elapsed.TotalSeconds,1))s, pages=$($j.pages.Count), summary=$($j.summary | ConvertTo-Json -Compress)"
      }
    } catch {
      Log "range $range FAILED: $($_.Exception.Message)"
    }
  }
  Log "=== full hybrid run finished ==="
} finally {
  if (-not $proc.HasExited) { $proc.Kill() }
}