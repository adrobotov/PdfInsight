# Extracts a book to markdown via PdfInsight.McpWeb (parse_pdf, mode=fast).
# Batches pages so we do not push the whole document in one request, and writes
# a single .md with correct UTF-8 Cyrillic (bypasses the console).
#
# Usage:
#   .\tools\extract-book.ps1 -InPdf "D:\path\book.pdf" -OutMd "out.md" -Batch 50

param(
    [Parameter(Mandatory = $true)] [string]$InPdf,
    [Parameter(Mandatory = $true)] [string]$OutMd,
    [string]$Endpoint = "http://localhost:5198/mcp",
    [int]$Batch = 50,
    [string]$Container = "pdfinsight-mcp-web",
    [string]$ContainerPath = "/tmp/_extract_src.pdf"
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path $InPdf)) { throw "PDF not found: $InPdf" }

# Copy the PDF into the container if it is running in Docker.
$useContainer = $false
if ($Container) {
    # docker inspect returns a non-zero exit code when the container is absent,
    # so we just try it and ignore errors. No --format templating (PowerShell
    # would mangle the {{ }} braces).
    docker inspect $Container 2>$null | Out-Null
    if ($LASTEXITCODE -eq 0) { $useContainer = $true }
}

if ($useContainer) {
    Write-Host "Copying PDF into container $Container ..."
    docker cp $InPdf "${Container}:$ContainerPath"
    $pdfArg = $ContainerPath
} else {
    $pdfArg = ($InPdf -replace '\\', '/')
}

function Invoke-Tool([string]$name, [hashtable]$toolArgs) {
    $body = @{
        jsonrpc = "2.0"; id = 1; method = "tools/call"
        params  = @{ name = $name; arguments = $toolArgs }
    } | ConvertTo-Json -Depth 10 -Compress

    $resp = Invoke-WebRequest -Uri $Endpoint -Method Post -Body $body `
        -ContentType "application/json; charset=utf-8" `
        -Headers @{ Accept = "application/json, text/event-stream" } -TimeoutSec 600

    $bytes = $resp.RawContentStream.ToArray()
    $text  = [System.Text.Encoding]::UTF8.GetString($bytes)
    $m = [regex]::Match($text, 'data: (.+)')
    $envelope = $m.Groups[1].Value | ConvertFrom-Json
    if ($envelope.result.isError) { throw "Tool $name errored: $($envelope.result.content[0].text)" }
    return $envelope.result.content[0].text | ConvertFrom-Json
}

Write-Host "Detecting page count..."
$first = Invoke-Tool "parse_pdf" @{ path = $pdfArg; mode = "fast"; pages = "1" }
$total = $first.pages_total
Write-Host "Total pages: $total"

$sb = [System.Text.StringBuilder]::new()
[void]$sb.AppendLine("# Extracted via PdfInsight (mode=fast)")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("> Source: ``$InPdf`` - $total pages.")
[void]$sb.AppendLine("")

$sw = [System.Diagnostics.Stopwatch]::StartNew()
for ($start = 1; $start -le $total; $start += $Batch) {
    $end = [Math]::Min($start + $Batch - 1, $total)
    $range = "$start-$end"
    $res = Invoke-Tool "parse_pdf" @{ path = $pdfArg; mode = "fast"; pages = $range }

    foreach ($page in $res.pages) {
        [void]$sb.AppendLine("<!-- page $($page.page) -->")
        [void]$sb.AppendLine("")
        [void]$sb.AppendLine($page.markdown)
        [void]$sb.AppendLine("")
    }
    $secs = [math]::Round($sw.Elapsed.TotalSeconds)
    Write-Host ("  pages {0}  ({1}s elapsed)" -f $range, $secs)
}

[System.IO.File]::WriteAllText($OutMd, $sb.ToString(), (New-Object System.Text.UTF8Encoding $false))
$sw.Stop()
$kb = [math]::Round((Get-Item $OutMd).Length / 1KB, 1)
$secs2 = [math]::Round($sw.Elapsed.TotalSeconds)
Write-Host "Done: $OutMd ($kb KB, $secs2 s)"
