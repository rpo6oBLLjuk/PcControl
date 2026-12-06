[CmdletBinding()]
param(
    [string]$InterfaceName = 'Ethernet',
    [string]$RuntimeDirectory = (Join-Path $env:LOCALAPPDATA 'PcControl\Matterbridge'),
    [switch]$Diagnostics
)

$ErrorActionPreference = 'Stop'
$bridgeExecutable = Join-Path $RuntimeDirectory 'node_modules\matterbridge\bin\matterbridge.js'
if (-not (Test-Path -LiteralPath $bridgeExecutable)) {
    throw 'Matterbridge is not installed. See ALICE_LOCAL.md.'
}

$nodeExecutable = (Get-Command node.exe -ErrorAction Stop).Source
$networkFix = Join-Path $PSScriptRoot 'PcControlMatterWindowsNetwork.mjs'
if (-not (Test-Path -LiteralPath $networkFix)) {
    throw 'The Windows Matter network compatibility module is missing.'
}
$networkFixUrl = ([System.Uri]$networkFix).AbsoluteUri
$stateSync = Join-Path $PSScriptRoot 'PcControlMatterState.mjs'
if (-not (Test-Path -LiteralPath $stateSync)) { throw 'The PcControl Matter state module is missing.' }
$stateSyncUrl = ([System.Uri]$stateSync).AbsoluteUri
$env:NPM_CONFIG_PREFIX = $RuntimeDirectory
$diagnosticArguments = @()
if ($Diagnostics) {
    $diagnosticArguments = @('--logger', 'debug', '--matterlogger', 'debug', '--matterfilelogger')
}
$mutex = New-Object Threading.Mutex($false, 'Local\PcControl.Matterbridge')
$ownsMutex = $false
try {
    try { $ownsMutex = $mutex.WaitOne(0) }
    catch [Threading.AbandonedMutexException] { $ownsMutex = $true }
    if (-not $ownsMutex) { exit 0 }
    $nodeArguments = @(
        '--import', $networkFixUrl, '--import', $stateSyncUrl, $bridgeExecutable,
        '--homedir', (Join-Path $RuntimeDirectory 'data'), '--bridge',
        '--mdnsinterface', $InterfaceName, '--frontend', '8283',
        '--bind', '127.0.0.1', '--port', '5540', '--novirtual',
        '--no-ansi', '--filelogger'
    ) + $diagnosticArguments
    $startInfo = New-Object Diagnostics.ProcessStartInfo
    $startInfo.FileName = $nodeExecutable
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $startInfo.WorkingDirectory = $RuntimeDirectory
    # Windows command-line quoting also handles spaces and trailing backslashes.
    $startInfo.Arguments = ($nodeArguments | ForEach-Object {
        $quoted = [regex]::Replace([string]$_, '(\\*)"', '$1$1\"')
        '"' + [regex]::Replace($quoted, '(\\+)$', '$1$1') + '"'
    }) -join ' '
    $stdout = [IO.File]::Open((Join-Path $RuntimeDirectory 'stdout.log'), 'Create', 'Write', 'ReadWrite')
    $stderr = [IO.File]::Open((Join-Path $RuntimeDirectory 'stderr.log'), 'Create', 'Write', 'ReadWrite')
    $process = New-Object Diagnostics.Process
    try {
        $process.StartInfo = $startInfo
        if (-not $process.Start()) { throw 'Could not start Matterbridge.' }
        $copyOutput = $process.StandardOutput.BaseStream.CopyToAsync($stdout)
        $copyError = $process.StandardError.BaseStream.CopyToAsync($stderr)
        $process.WaitForExit()
        [Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]]@($copyOutput, $copyError))
        $bridgeExitCode = $process.ExitCode
    }
    finally {
        $process.Dispose()
        $stdout.Dispose()
        $stderr.Dispose()
    }
}
finally {
    if ($ownsMutex) { $mutex.ReleaseMutex() }
    $mutex.Dispose()
}

exit $bridgeExitCode
