# Shared JSON-RPC/stdio plumbing for the PdfInsight batch scripts.
# Dot-source it from a script:  . (Join-Path $PSScriptRoot 'McpStdio.ps1')
#
# The helpers start the stdio MCP server (PdfInsight.McpServer) as a child process
# and speak JSON-RPC over its stdin/stdout, the same way any MCP client does.

function New-McpSession {
    param(
        [Parameter(Mandatory = $true)][string]$RepoRoot,
        [string]$ClientName = 'pdfinsight-script',
        [hashtable]$EnvironmentVariables = @{},
        [string]$StderrLog
    )

    $dll = Join-Path $RepoRoot 'src\PdfInsight.McpServer\bin\Release\net10.0\PdfInsight.McpServer.dll'
    if (-not (Test-Path $dll)) {
        throw "McpServer assembly not found: $dll - build the solution first: dotnet build PdfInsight.slnx -c Release"
    }

    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = 'dotnet'
    $psi.Arguments = "`"$dll`""
    $psi.RedirectStandardInput = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.WorkingDirectory = $RepoRoot
    foreach ($key in $EnvironmentVariables.Keys) {
        $psi.EnvironmentVariables[$key] = $EnvironmentVariables[$key]
    }

    $proc = [System.Diagnostics.Process]::Start($psi)

    # The server logs to stderr; drain it into a file in the background so a full
    # pipe buffer can never block the server. The task completes when the process exits.
    $stderrTask = $null
    if ($StderrLog) {
        $stderrTask = $proc.StandardError.ReadToEndAsync()
    }

    $session = [pscustomobject]@{
        Process    = $proc
        Stdin      = $proc.StandardInput
        Stdout     = $proc.StandardOutput
        RequestId  = 0
        ClientName = $ClientName
        StderrTask = $stderrTask
        StderrLog  = $StderrLog
    }

    $null = Invoke-McpRequest $session @{
        jsonrpc = '2.0'
        method  = 'initialize'
        params  = @{
            protocolVersion = '2025-06-18'
            capabilities    = @{}
            clientInfo      = @{ name = $ClientName; version = '1.0' }
        }
    } 60000
    Send-McpMessage $session @{ jsonrpc = '2.0'; method = 'notifications/initialized' }

    return $session
}

function Send-McpMessage {
    param(
        $Session,
        [Parameter(Mandatory = $true)][object]$Message
    )
    $Session.Stdin.WriteLine(($Message | ConvertTo-Json -Depth 12 -Compress))
    $Session.Stdin.Flush()
}

function Receive-McpResponse {
    param(
        $Session,
        [Parameter(Mandatory = $true)][int]$Id,
        [int]$TimeoutMs = 120000
    )
    while ($true) {
        $task = $Session.Stdout.ReadLineAsync()
        if (-not $task.Wait($TimeoutMs)) {
            throw "timeout waiting for response id $Id"
        }
        $line = $task.Result
        if ($null -eq $line) {
            throw "server closed stdout while waiting for id $Id"
        }
        # Notifications and non-JSON chatter are skipped; only the matching id matters.
        try { $msg = $line | ConvertFrom-Json } catch { continue }
        if ($msg.id -eq $Id) { return $msg }
    }
}

function Invoke-McpRequest {
    param(
        $Session,
        [Parameter(Mandatory = $true)][object]$Message,
        [int]$TimeoutMs = 120000
    )
    $Session.RequestId++
    $Message.id = $Session.RequestId
    Send-McpMessage $Session $Message
    return Receive-McpResponse $Session $Session.RequestId $TimeoutMs
}

function Invoke-McpTool {
    param(
        $Session,
        [Parameter(Mandatory = $true)][string]$Name,
        [hashtable]$Arguments = @{},
        [int]$TimeoutMs = 120000
    )
    return Invoke-McpRequest $Session @{
        jsonrpc = '2.0'
        method  = 'tools/call'
        params  = @{ name = $Name; arguments = $Arguments }
    } $TimeoutMs
}

function Close-McpSession {
    param($Session)
    if ($Session.Process -and -not $Session.Process.HasExited) {
        $Session.Process.Kill()
    }
    if ($Session.StderrTask -and $Session.StderrLog) {
        $null = $Session.StderrTask.Wait(10000)
        if ($Session.StderrTask.IsCompleted) {
            Save-Utf8File $Session.StderrLog $Session.StderrTask.Result
        }
    }
}

# Writes UTF-8 without BOM (the extract-book tool and the docs use the same convention).
function Save-Utf8File {
    param(
        [Parameter(Mandatory = $true)][string]$Path,
        [AllowEmptyString()][string]$Text = ''
    )
    [System.IO.File]::WriteAllText($Path, $Text, (New-Object System.Text.UTF8Encoding($false)))
}