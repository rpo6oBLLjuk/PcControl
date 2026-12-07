[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$executable = Join-Path $root 'publish\PcControl.MediaAgent\PcControl.MediaAgent.exe'
if (-not (Test-Path -LiteralPath $executable)) { throw 'Install the updated PcControl.MediaAgent first.' }
$folder = Join-Path $env:LOCALAPPDATA 'PcControl\BrowserHost'
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$manifestPath = Join-Path $folder 'pccontrol.browser.json'
$manifest = [ordered]@{
    name = 'pccontrol.browser'
    description = 'PcControl local episode navigation'
    path = $executable
    type = 'stdio'
    allowed_origins = @('chrome-extension://fbgjbfkcfgggelkaiongecmafkjgcbgc/')
}
[IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 4), [Text.UTF8Encoding]::new($false))
foreach ($browser in @('Microsoft\Edge', 'Google\Chrome')) {
    $key = 'HKCU:\Software\' + $browser + '\NativeMessagingHosts\pccontrol.browser'
    New-Item -Path $key -Force | Out-Null
    Set-Item -LiteralPath $key -Value $manifestPath
}
$readback = [IO.File]::ReadAllText($manifestPath) | ConvertFrom-Json
if ($readback.path -ne $executable) { throw 'Native host manifest verification failed.' }
[pscustomobject]@{ NativeHostRegistered = $true; ExtensionDirectory = (Join-Path $root 'browser-extension'); ExtensionId = 'fbgjbfkcfgggelkaiongecmafkjgcbgc' }
