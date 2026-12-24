param(
  [Parameter(Mandatory = $true)][int]$WorkerIndex,
  [Parameter(Mandatory = $true)][int]$WorkerCount,
  [Parameter(Mandatory = $true)][int]$TotalPages,
  [Parameter(Mandatory = $true)][string]$PdfPath,
  [Parameter(Mandatory = $true)][string]$WorkDir
)

$ErrorActionPreference = 'Stop'

# One worker of the whole-book inspect_region run: renders each of its pages to PNG
# and asks the local VLM to transcribe it. Results are appended to part-<k>.md, so an
# interrupted run resumes from the pages already present in that file.

$partFile = Join-Path $WorkDir "part-$WorkerIndex.md"
$logFile = Join-Path $WorkDir "progress-inspect-$WorkerIndex.log"
$dll = "D:\Projects\AI\MCPserver01\src\PdfInsight.McpServer\bin\Release\net10.0\PdfInsight.McpServer.dll"

function Log($msg) {
  $line = "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] $msg"
  Add-Content -Path $logFile -Value $line -Encoding UTF8
}

# Resume: pages already transcribed are the ones whose header is in the part file.
$done = @{}
if (Test-Path $partFile) {
  foreach ($match in [regex]::Matches((Get-Content $partFile -Raw), '(?m)^## Page (\d+)\r?$')) {
    $done[[int]$match.Groups[1].Value] = $true
  }
}

Log "worker $WorkerIndex started; already done: $($done.Count)"

$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = "dotnet"
$psi.Arguments = "`"$dll`""
$psi.RedirectStandardInput = $true
$psi.RedirectStandardOutput = $true
$psi.RedirectStandardError = $true
$psi.UseShellExecute = $false
$psi.CreateNoWindow = $true
$psi.WorkingDirectory = "D:\Projects\AI\MCPserver01"
$psi.EnvironmentVariables["PDFINSIGHT_Pipeline__MaxParallelVlm"] = "2"
# Dense pages need more than the 2048-token default; the server runs with -c 16384 -np 2.
$psi.EnvironmentVariables["PDFINSIGHT_Vlm__MaxTokens"] = "4096"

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

$requestId = 1
try {
  $requestId++
  Send @{ jsonrpc="2.0"; id=$requestId; method="initialize"; params=@{ protocolVersion="2025-06-18"; capabilities=@{}; clientInfo=@{ name="inspect-worker-$WorkerIndex"; version="1.0" } } }
  $null = Recv $requestId 60000
  Send @{ jsonrpc="2.0"; method="notifications/initialized" }

  for ($page = $WorkerIndex + 1; $page -le $TotalPages; $page += $WorkerCount) {
    if ($done.ContainsKey($page)) { continue }

    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $requestId++
    try {
      Send @{ jsonrpc="2.0"; id=$requestId; method="tools/call"; params=@{ name="inspect_region"; arguments=@{ path=$PdfPath; page=$page } } }
      $call = Recv $requestId 600000
      $text = $call.result.content[0].text

      if ($call.result.isError) {
        Log "page $page ERROR: $text"
        continue
      }

      $inspection = $text | ConvertFrom-Json
      Add-Content -Path $partFile -Value "## Page $page`n$($inspection.markdown)`n" -Encoding UTF8
      Log "page $page ok in $([math]::Round($sw.Elapsed.TotalSeconds,1))s ($($inspection.markdown.Length) chars)"
    } catch {
      Log "page $page FAILED: $($_.Exception.Message)"
    }
  }

  Log "worker $WorkerIndex finished"
} finally {
  if (-not $proc.HasExited) { $proc.Kill() }
}