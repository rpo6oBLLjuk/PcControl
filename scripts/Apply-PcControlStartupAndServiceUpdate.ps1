#requires -RunAsAdministrator
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PublishedDirectory,
    [Parameter(Mandatory)][string]$ResultPath,
    [Parameter(Mandatory)][string]$UserId,
    [string]$InterfaceName = 'Ethernet'
)

$ErrorActionPreference = 'Stop'
$result = [ordered]@{ Success = $false; StartupConfigured = $false; ServiceUpdated = $false }
$serviceStopped = $false
$backup = $null
try {
    $root = Split-Path -Parent $PSScriptRoot
    $destination = Join-Path $root 'publish\PcControl.Service'
    $service = Get-CimInstance Win32_Service -Filter "Name='PcControl.Service'"
    if (-not $service -or $service.PathName.Trim('"') -ine (Join-Path $destination 'PcControl.Service.exe')) {
        throw 'The service executable is outside the expected project publication directory.'
    }
    if (-not (Test-Path -LiteralPath (Join-Path $PublishedDirectory 'PcControl.Service.exe'))) {
        throw 'The staged service publication is incomplete.'
    }
    & (Join-Path $PSScriptRoot 'Install-PcControlMatterBridgeStartup.ps1') -InterfaceName $InterfaceName -UserId $UserId | Out-Null
    $result.StartupConfigured = $true
    $backup = Join-Path (Split-Path -Parent $ResultPath) ('service-backup-' + (Get-Date -Format yyyyMMddHHmmss))
    New-Item -ItemType Directory -Path $backup -Force | Out-Null
    $files = @(Get-ChildItem -LiteralPath $PublishedDirectory -File | Where-Object { $_.Name -notlike 'appsettings*.json' })
    foreach ($file in $files) {
        $installed = Join-Path $destination $file.Name
        if (Test-Path -LiteralPath $installed) { Copy-Item -LiteralPath $installed -Destination $backup }
    }
    Stop-Service -Name 'PcControl.Service' -ErrorAction Stop
    (Get-Service 'PcControl.Service').WaitForStatus('Stopped', (New-TimeSpan -Seconds 30))
    $serviceStopped = $true
    $files | Copy-Item -Destination $destination -Force
    Set-Service -Name 'PcControl.Service' -StartupType Automatic
    Start-Service -Name 'PcControl.Service'
    (Get-Service 'PcControl.Service').WaitForStatus('Running', (New-TimeSpan -Seconds 30))
    $serviceStopped = $false
    $result.ServiceUpdated = $true
    Start-ScheduledTask -TaskName 'PcControl.Matterbridge'
    $result.Success = $true
}
catch {
    $result.Error = $_.Exception.Message
    if ($serviceStopped -and $backup) {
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
