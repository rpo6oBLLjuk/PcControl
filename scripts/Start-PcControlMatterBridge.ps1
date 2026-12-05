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
    & $nodeExecutable --import $networkFixUrl $bridgeExecutable `
        --homedir (Join-Path $RuntimeDirectory 'data') `
        --bridge `
        --mdnsinterface $InterfaceName `
        --frontend 8283 `
        --bind 127.0.0.1 `
        --port 5540 `
        --novirtual `
        --no-ansi `
        --filelogger @diagnosticArguments
    $bridgeExitCode = $LASTEXITCODE
}
finally {
    if ($ownsMutex) { $mutex.ReleaseMutex() }
    $mutex.Dispose()
}

exit $bridgeExitCode
