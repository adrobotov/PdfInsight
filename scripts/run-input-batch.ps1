param(
    [string]$InputDir,
    [string]$OutputDir,
    [ValidateSet('fast', 'hybrid', 'vlm')]
    [string]$Mode = 'fast',
    [string]$Filter = '*.pdf',
    [switch]$Force,
    [int]$TimeoutSeconds = 1800,
    [int]$Dpi = 0
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'McpStdio.ps1')

# Batch-parses every example PDF in the input folder through parse_pdf (stdio MCP
# server) and writes one markdown file per PDF plus an aggregate report. Runs are
# resumable: a PDF whose markdown already exists is skipped unless -Force is given;
# the server-side parse cache makes re-runs of finished files nearly free anyway.

$RepoRoot = Split-Path $PSScriptRoot -Parent
if (-not $InputDir) { $InputDir = Join-Path $RepoRoot 'input' }
if (-not $OutputDir) { $OutputDir = Join-Path $RepoRoot "output\input-batch\$Mode" }
New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null

$logFile = Join-Path $OutputDir 'progress.log'
function Log($msg) {
    $line = "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] $msg"
    Add-Content -Path $logFile -Value $line -Encoding UTF8
    Write-Host $line
}

$pdfs = @(Get-ChildItem -Path $InputDir -Filter $Filter -File | Sort-Object Name)
if ($pdfs.Count -eq 0) {
    throw "No PDF files matching '$Filter' found in $InputDir"
}

# hybrid/vlm read pages through the VLM: dense pages need more than the 2048-token
# default, and two in-flight full-page requests stay under the server's KV cache.
$environment = @{}
if ($Mode -ne 'fast') {
    $environment['PDFINSIGHT_Vlm__MaxTokens'] = '4096'
    $environment['PDFINSIGHT_Pipeline__MaxParallelVlm'] = '2'
}

Log "=== batch run started: mode=$Mode, files=$($pdfs.Count), output=$OutputDir ==="

$session = New-McpSession -RepoRoot $RepoRoot -ClientName "input-batch-$Mode" `
    -EnvironmentVariables $environment -StderrLog (Join-Path $OutputDir 'server-stderr.log')

$rows = New-Object System.Collections.Generic.List[object]
$ok = 0; $skipped = 0; $failed = 0

try {
    foreach ($pdf in $pdfs) {
        $outFile = Join-Path $OutputDir ($pdf.BaseName + '.md')
        if ((Test-Path $outFile) -and -not $Force) {
            Log "skip $($pdf.Name): $outFile already exists (use -Force to redo)"
            $skipped++
            $rows.Add([pscustomobject]@{ file = $pdf.Name; status = 'skipped' })
            continue
        }

        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        try {
            $arguments = @{
                path                   = $pdf.FullName
                mode                   = $Mode
                include_blocks         = $false
                include_markdown       = $true
                include_resource_links = $false
            }
            if ($Dpi -gt 0) { $arguments['dpi'] = $Dpi }

            $call = Invoke-McpTool -Session $session -Name 'parse_pdf' -Arguments $arguments `
                -TimeoutMs ($TimeoutSeconds * 1000)
            $text = $call.result.content[0].text
            if ($call.result.isError) {
                Log "ERROR $($pdf.Name): $text"
                $failed++
                $rows.Add([pscustomobject]@{ file = $pdf.Name; status = 'error'; error = $text })
                continue
            }

            $parsed = $text | ConvertFrom-Json
            $builder = New-Object System.Text.StringBuilder
            [void]$builder.AppendLine("# $($pdf.Name)")
            [void]$builder.AppendLine()
            [void]$builder.AppendLine("Mode: $Mode | pages_total: $($parsed.pages_total) | ok: $($parsed.summary.pages_ok) | repaired: $($parsed.summary.pages_repaired) | failed: $($parsed.summary.pages_failed)")
            [void]$builder.AppendLine()

            $chars = 0
            foreach ($page in $parsed.pages) {
                $markdown = [string]$page.markdown
                [void]$builder.AppendLine("## Page $($page.page)")
                [void]$builder.AppendLine($markdown)
                [void]$builder.AppendLine()
                $chars += $markdown.Length
            }
            Save-Utf8File $outFile $builder.ToString()

            $elapsed = [math]::Round($sw.Elapsed.TotalSeconds, 1)
            Log "ok $($pdf.Name) in ${elapsed}s (pages=$($parsed.pages.Count), chars=$chars)"
            $ok++
            $rows.Add([pscustomobject]@{
                file           = $pdf.Name
                status         = 'ok'
                pages_total    = $parsed.pages_total
                pages_ok       = $parsed.summary.pages_ok
                pages_repaired = $parsed.summary.pages_repaired
                pages_failed   = $parsed.summary.pages_failed
                chars          = $chars
                seconds        = $elapsed
            })
        } catch {
            Log "FAILED $($pdf.Name): $($_.Exception.Message)"
            $failed++
            $rows.Add([pscustomobject]@{ file = $pdf.Name; status = 'error'; error = $_.Exception.Message })
        }
    }
} finally {
    Close-McpSession $session
}

$report = [pscustomobject]@{
    generated = Get-Date -Format 'yyyy-MM-dd HH:mm:ss'
    input     = $InputDir
    mode      = $Mode
    files     = $pdfs.Count
    ok        = $ok
    skipped   = $skipped
    failed    = $failed
    results   = $rows
}
Save-Utf8File (Join-Path $OutputDir 'report.json') ($report | ConvertTo-Json -Depth 6)

$md = New-Object System.Text.StringBuilder
[void]$md.AppendLine("# Parse report - mode: $Mode")
[void]$md.AppendLine()
[void]$md.AppendLine("- Generated: $($report.generated)")
[void]$md.AppendLine("- Input: ``$InputDir``")
[void]$md.AppendLine("- Files: $($pdfs.Count) (ok: $ok, skipped: $skipped, failed: $failed)")
[void]$md.AppendLine()
[void]$md.AppendLine('| File | Pages | Ok | Repaired | Failed | Chars | Time, s |')
[void]$md.AppendLine('|---|---|---|---|---|---|---|')
foreach ($row in $rows) {
    if ($row.status -eq 'ok') {
        [void]$md.AppendLine("| $($row.file) | $($row.pages_total) | $($row.pages_ok) | $($row.pages_repaired) | $($row.pages_failed) | $($row.chars) | $($row.seconds) |")
    } elseif ($row.status -eq 'skipped') {
        [void]$md.AppendLine("| $($row.file) | - | skipped | - | - | - | - |")
    } else {
        $error_ = [string]$row.error -replace '\|', '/'
        if ($error_.Length -gt 120) { $error_ = $error_.Substring(0, 120) }
        [void]$md.AppendLine("| $($row.file) | - | ERROR: $error_ | - | - | - | - |")
    }
}
Save-Utf8File (Join-Path $OutputDir 'report.md') $md.ToString()

Log "=== batch run finished: ok=$ok skipped=$skipped failed=$failed, report: $OutputDir\report.md ==="