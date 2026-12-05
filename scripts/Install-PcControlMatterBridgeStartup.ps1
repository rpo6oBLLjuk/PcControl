[CmdletBinding()]
param([string]$InterfaceName = 'Ethernet')

$ErrorActionPreference = 'Stop'
if ($InterfaceName -match '["\r\n]') { throw 'Invalid network interface name.' }
$startScript = Join-Path $PSScriptRoot 'Start-PcControlMatterBridge.ps1'
$powerShellExecutable = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
$startupCommand = '"{0}" -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File "{1}" -InterfaceName "{2}"' -f `
    $powerShellExecutable, $startScript, $InterfaceName
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$entryName = 'PcControl Matterbridge'
$startupEntries = Get-ItemProperty -LiteralPath $runKey
$existingProperty = $startupEntries.PSObject.Properties[$entryName]
$existing = if ($existingProperty) { $existingProperty.Value } else { $null }
if ($existing -and $existing -ne $startupCommand) {
    throw 'A different startup command already uses this name. Inspect it before changing it.'
}
New-ItemProperty -LiteralPath $runKey -Name $entryName -PropertyType String -Value $startupCommand -Force | Out-Null
if ((Get-ItemPropertyValue -LiteralPath $runKey -Name $entryName) -cne $startupCommand) {
    throw 'Startup registration verification failed.'
}
[pscustomobject]@{ StartupEnabled = $true; EntryName = $entryName; InterfaceName = $InterfaceName }
