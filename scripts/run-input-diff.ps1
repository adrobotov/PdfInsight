param(
    [string]$InputDir,
    [string]$OutputDir,
    [string]$Filter = '*.pdf',
    [switch]$Force,
    [int]$TimeoutSeconds = 3600,
    [int]$Dpi = 0
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'McpStdio.ps1')

# Batch-compares the text layer against the VLM reading of every example PDF in the
# input folder through diff_engines (stdio MCP server). Writes one per-file markdown
# with a per-page verdict table plus an aggregate report. Resumable: a PDF whose
# diff file already exists is skipped unless -Force is given.
#
# Requires a running llama-server: without VLM every page comes back as an error and
# the report shows vlm_available=false (the script still completes).

$RepoRoot = Split-Path $PSScriptRoot -Parent
if (-not $InputDir) { $InputDir = Join-Path $RepoRoot 'input' }
if (-not $OutputDir) { $OutputDir = Join-Path $RepoRoot 'output\input-diff' }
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

$environment = @{
    PDFINSIGHT_Vlm__MaxTokens            = '4096'
    PDFINSIGHT_Pipeline__MaxParallelVlm = '2'
}

Log "=== diff run started: files=$($pdfs.Count), output=$OutputDir ==="

$session = New-McpSession -RepoRoot $RepoRoot -ClientName 'input-diff' `
    -EnvironmentVariables $environment -StderrLog (Join-Path $OutputDir 'server-stderr.log')

$rows = New-Object System.Collections.Generic.List[object]
$ok = 0; $skipped = 0; $failed = 0

try {
    foreach ($pdf in $pdfs) {
        $outFile = Join-Path $OutputDir ($pdf.BaseName + '.diff.md')
        if ((Test-Path $outFile) -and -not $Force) {
            Log "skip $($pdf.Name): $outFile already exists (use -Force to redo)"
            $skipped++
            $rows.Add([pscustomobject]@{ file = $pdf.Name; status = 'skipped' })
            continue
        }

        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        try {
            $arguments = @{ path = $pdf.FullName }
            if ($Dpi -gt 0) { $arguments['dpi'] = $Dpi }

            $call = Invoke-McpTool -Session $session -Name 'diff_engines' -Arguments $arguments `
                -TimeoutMs ($TimeoutSeconds * 1000)
            $text = $call.result.content[0].text
            if ($call.result.isError) {
                Log "ERROR $($pdf.Name): $text"
                $failed++
                $rows.Add([pscustomobject]@{ file = $pdf.Name; status = 'error'; error = $text })
                continue
            }

            $diff = $text | ConvertFrom-Json
            if (-not $diff.vlm_available) {
                Log "WARNING $($pdf.Name): VLM unavailable, all pages will be errors"
            }

            $builder = New-Object System.Text.StringBuilder
            [void]$builder.AppendLine("# $($pdf.Name) - diff_engines")
            [void]$builder.AppendLine()
            [void]$builder.AppendLine("vlm_available: $($diff.vlm_available) | pages_total: $($diff.pages_total)")
            [void]$builder.AppendLine("summary: compared=$($diff.summary.pages_compared) agree=$($diff.summary.pages_agree) partial=$($diff.summary.pages_partial) disagree=$($diff.summary.pages_disagree) failed=$($diff.summary.pages_failed) mean_similarity=$($diff.summary.mean_similarity)")
            [void]$builder.AppendLine()
            [void]$builder.AppendLine('| Page | Kind | Verdict | Similarity | Text tokens | VLM tokens | Error |')
            [void]$builder.AppendLine('|---|---|---|---|---|---|---|')
            foreach ($page in $diff.pages) {
                $error_ = [string]$page.error -replace '\|', '/'
                [void]$builder.AppendLine("| $($page.page) | $($page.kind) | $($page.verdict) | $($page.similarity) | $($page.text_layer_tokens) | $($page.vlm_tokens) | $error_ |")
            }
            Save-Utf8File $outFile $builder.ToString()

            $elapsed = [math]::Round($sw.Elapsed.TotalSeconds, 1)
            Log "ok $($pdf.Name) in ${elapsed}s (compared=$($diff.summary.pages_compared), mean_similarity=$($diff.summary.mean_similarity))"
            $ok++
            $rows.Add([pscustomobject]@{
                file            = $pdf.Name
                status          = 'ok'
                vlm_available = $diff.vlm_available
                pages_total   = $diff.pages_total
                pages_compared = $diff.summary.pages_compared
                pages_agree   = $diff.summary.pages_agree
                pages_partial = $diff.summary.pages_partial
                pages_disagree = $diff.summary.pages_disagree
                pages_failed  = $diff.summary.pages_failed
                mean_similarity = $diff.summary.mean_similarity
                seconds         = $elapsed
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
    files     = $pdfs.Count
    ok        = $ok
    skipped   = $skipped
    failed    = $failed
    results   = $rows
}
Save-Utf8File (Join-Path $OutputDir 'report.json') ($report | ConvertTo-Json -Depth 6)

$md = New-Object System.Text.StringBuilder
[void]$md.AppendLine('# diff_engines report')
[void]$md.AppendLine()
[void]$md.AppendLine("- Generated: $($report.generated)")
[void]$md.AppendLine("- Input: ``$InputDir``")
[void]$md.AppendLine("- Files: $($pdfs.Count) (ok: $ok, skipped: $skipped, failed: $failed)")
[void]$md.AppendLine()
[void]$md.AppendLine('| File | VLM | Pages | Compared | Agree | Partial | Disagree | Failed | Mean sim | Time, s |')
[void]$md.AppendLine('|---|---|---|---|---|---|---|---|---|---|')
foreach ($row in $rows) {
    if ($row.status -eq 'ok') {
        $vlm = if ($row.vlm_available) { 'yes' } else { 'no' }
        [void]$md.AppendLine("| $($row.file) | $vlm | $($row.pages_total) | $($row.pages_compared) | $($row.pages_agree) | $($row.pages_partial) | $($row.pages_disagree) | $($row.pages_failed) | $($row.mean_similarity) | $($row.seconds) |")
    } elseif ($row.status -eq 'skipped') {
        [void]$md.AppendLine("| $($row.file) | - | - | skipped | - | - | - | - | - | - |")
    } else {
        $error_ = [string]$row.error -replace '\|', '/'
        if ($error_.Length -gt 120) { $error_ = $error_.Substring(0, 120) }
        [void]$md.AppendLine("| $($row.file) | - | - | ERROR: $error_ | - | - | - | - | - | - |")
    }
}
Save-Utf8File (Join-Path $OutputDir 'report.md') $md.ToString()

Log "=== diff run finished: ok=$ok skipped=$skipped failed=$failed, report: $OutputDir\report.md ==="