#requires -RunAsAdministrator
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ServiceDirectory,
    [Parameter(Mandatory)][string]$AgentDirectory,
    [Parameter(Mandatory)][string]$TrayDirectory,
    [Parameter(Mandatory)][string]$UserId,
    [Parameter(Mandatory)][string]$ResultPath
)

$ErrorActionPreference = 'Stop'
$result = [ordered]@{ Success = $false; ServiceUpdated = $false; AgentInstalled = $false; TrayUpdated = $false }
$stopped = $false
$backup = $null
try {
    $root = Split-Path -Parent $PSScriptRoot
    $destination = Join-Path $root 'publish\PcControl.Service'
    $service = Get-CimInstance Win32_Service -Filter "Name='PcControl.Service'"
    if (-not $service -or $service.PathName.Trim('"') -ine (Join-Path $destination 'PcControl.Service.exe')) {
        throw 'The service executable is outside the expected project publication directory.'
    }
    foreach ($entry in @(
        @{ Directory = $ServiceDirectory; Exe = 'PcControl.Service.exe' },
        @{ Directory = $AgentDirectory; Exe = 'PcControl.MediaAgent.exe' },
        @{ Directory = $TrayDirectory; Exe = 'PcControl.Tray.exe' }
    )) {
        if (-not (Test-Path -LiteralPath (Join-Path $entry.Directory $entry.Exe))) { throw 'A staged publication is incomplete.' }
    }
    & (Join-Path $PSScriptRoot 'Install-PcControlMediaAgent.ps1') -PublishedDirectory $AgentDirectory -UserId $UserId | Out-Null
    $result.AgentInstalled = $true
    $backup = Join-Path (Split-Path -Parent $ResultPath) ('service-backup-' + (Get-Date -Format yyyyMMddHHmmss))
    New-Item -ItemType Directory -Path $backup -Force | Out-Null
    $files = @(Get-ChildItem -LiteralPath $ServiceDirectory -File | Where-Object { $_.Name -notlike 'appsettings*.json' })
    foreach ($file in $files) {
        $installed = Join-Path $destination $file.Name
        if (Test-Path -LiteralPath $installed) { Copy-Item -LiteralPath $installed -Destination $backup }
    }
    Stop-Service -Name 'PcControl.Service'
    (Get-Service 'PcControl.Service').WaitForStatus('Stopped', (New-TimeSpan -Seconds 30))
    $stopped = $true
    $files | Copy-Item -Destination $destination -Force
    Start-Service -Name 'PcControl.Service'
    (Get-Service 'PcControl.Service').WaitForStatus('Running', (New-TimeSpan -Seconds 30))
    $stopped = $false
    $result.ServiceUpdated = $true
    $trayDestination = Join-Path $root 'publish\PcControl.Tray'
    New-Item -ItemType Directory -Path $trayDestination -Force | Out-Null
    Get-ChildItem -LiteralPath $TrayDirectory -File | Copy-Item -Destination $trayDestination -Force
    $result.TrayUpdated = $true
    $result.Success = $true
}
catch {
    $result.Error = $_.Exception.Message
    if ($stopped -and $backup) {
        try {
            Get-ChildItem -LiteralPath $backup -File | Copy-Item -Destination $destination -Force
            Start-Service -Name 'PcControl.Service'
            $result.ServiceRolledBack = $true
        }
        catch { $result.RollbackError = $_.Exception.Message }
    }
}
finally {
    [IO.File]::WriteAllText($ResultPath, ($result | ConvertTo-Json), (New-Object Text.UTF8Encoding($false)))
}
if (-not $result.Success) { throw $result.Error }
