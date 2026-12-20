<#
.SYNOPSIS
    Extracts text from PDF books using PdfInsight MCP server.

.DESCRIPTION
    Batch-extracts text from one or more PDF files, optionally using VLM mode
    for scanned documents. Outputs markdown files suitable for indexing.

.EXAMPLE
    .\extract-book.ps1 -InputPath "C:\Books\*.pdf" -OutputPath "C:\Output"
    .\extract-book.ps1 -InputPath "book.pdf" -OutputPath "output.md" -Mode vlm
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$InputPath,

    [Parameter(Mandatory = $true)]
    [string]$OutputPath,

    [ValidateSet('fast', 'vlm')]
    [string]$Mode = 'fast',

    [string]$ServerPath = $null
)

$ErrorActionPreference = 'Stop'

# Resolve input files
if (Test-Path $InputPath -PathType Leaf) {
    $files = @(Get-Item $InputPath)
} elseif (Test-Path $InputPath -PathType Container) {
    $files = @(Get-ChildItem $InputPath -Filter *.pdf -File)
} else {
    # Treat as wildcard pattern
    $files = @(Get-Item $InputPath -ErrorAction SilentlyContinue)
}

if ($files.Count -eq 0) {
    Write-Error "No PDF files found at: $InputPath"
    exit 1
}

# Create output directory if needed
if (Test-Path $OutputPath -PathType Container) {
    $outputDir = $OutputPath
} else {
    $outputDir = Split-Path $OutputPath -Parent
    if (-not (Test-Path $outputDir)) {
        New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
    }
}

Write-Host "Found $($files.Count) PDF file(s)" -ForegroundColor Cyan

foreach ($file in $files) {
    Write-Host "Processing: $($file.Name)" -ForegroundColor Yellow

    $outputFile = if (Test-Path $OutputPath -PathType Container) {
        Join-Path $outputDir "$($file.BaseName).md"
    } else {
        $OutputPath
    }

    try {
        # Build arguments for the extraction tool
        $toolArgs = @(
            'run', '--project', 'tools/extract-book/extract-book.csproj',
            '--',
            '--input', $file.FullName,
            '--output', $outputFile,
            '--mode', $Mode
        )

        if ($ServerPath) {
            $toolArgs += @('--server-path', $ServerPath)
        }

        # Run the extraction
        & dotnet @toolArgs

        if ($LASTEXITCODE -eq 0) {
            Write-Host "  ✓ Extracted to: $outputFile" -ForegroundColor Green
        } else {
            Write-Warning "  ✗ Failed with exit code: $LASTEXITCODE"
        }
    }
    catch {
        Write-Error "  ✗ Error: $_"
    }
}

Write-Host "Done." -ForegroundColor Cyan