$ErrorActionPreference = 'Stop'

# Chains the three phases of the whole-book inspect_region run:
#   1. wait for the worker orchestrator to finish,
#   2. run the split pass for dense pages,
#   3. merge every part file into full-inspect.md.

$WorkDir = "$env:TEMP\pdfinsight-inspect"
$scriptDir = "D:\Projects\AI\MCPserver01\scripts"
$chainLog = Join-Path $WorkDir "progress-chain.log"

function Log($msg) {
  $line = "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] $msg"
  Add-Content -Path $chainLog -Value $line -Encoding UTF8
}

Set-Content -Path $chainLog -Value "=== chain started ===" -Encoding UTF8

# Phase 1: wait until the orchestrator reports completion.
$deadline = (Get-Date).AddHours(4)
while ((Get-Date) -lt $deadline) {
  $log = Join-Path $WorkDir "progress-orchestrator.log"
  if ((Test-Path $log) -and (Select-String -Path $log -Pattern 'inspect_region run finished' -Quiet)) {
    Log "orchestrator finished"
    break
  }
  Start-Sleep -Seconds 20
}

# Phase 2: split pass for pages truncated at max_tokens.
Log "starting split pass"
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $scriptDir "run-inspect-split.ps1") 2>&1 |
  ForEach-Object { Log "split: $_" }
Log "split pass done"

# Phase 3: merge everything.
Log "merging parts"
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $scriptDir "merge-inspect-parts.ps1") 2>&1 |
  ForEach-Object { Log "merge: $_" }
Log "=== chain finished ==="