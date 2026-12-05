[CmdletBinding()]
param(
    [string]$InterfaceName = 'Ethernet',
    [string]$UserId = ([Security.Principal.WindowsIdentity]::GetCurrent().User.Value)
)

$ErrorActionPreference = 'Stop'
if ($InterfaceName -match '["\r\n]') { throw 'Invalid network interface name.' }
$hiddenScript = Join-Path $PSScriptRoot 'Start-PcControlMatterBridgeHidden.vbs'
if (-not (Test-Path -LiteralPath $hiddenScript)) { throw 'The hidden Matterbridge launcher is missing.' }
$taskName = 'PcControl.Matterbridge'
$description = 'PcControl local Matterbridge without a console, started at user logon.'
$existingTask = Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
if ($existingTask -and $existingTask.Description -ne $description) {
    throw 'An unrelated scheduled task already uses the Matterbridge task name.'
}
$action = New-ScheduledTaskAction -Execute (Join-Path $env:SystemRoot 'System32\wscript.exe') `
    -Argument ('//B //Nologo "{0}" "{1}"' -f $hiddenScript, $InterfaceName) `
    -WorkingDirectory (Split-Path -Parent $PSScriptRoot)
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $UserId
$principal = New-ScheduledTaskPrincipal -UserId $UserId -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries `
    -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew -ExecutionTimeLimit ([TimeSpan]::Zero) `
    -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger `
    -Principal $principal -Settings $settings -Description $description -Force | Out-Null

# Migrate only our old Run entry after the replacement task is registered.
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$entryName = 'PcControl Matterbridge'
$startupEntries = Get-ItemProperty -LiteralPath $runKey
$existingProperty = $startupEntries.PSObject.Properties[$entryName]
$existing = if ($existingProperty) { $existingProperty.Value } else { $null }
if ($existing -and $existing -notmatch 'Start-PcControlMatterBridge\.ps1') {
    throw 'A different startup command already uses this name. Inspect it before changing it.'
}
if ($existing) { Remove-ItemProperty -LiteralPath $runKey -Name $entryName }

# Docker's Run entry is deferred by Windows. Start it from a logon task as well;
# leave Docker's own autostart setting and registry entry under Docker's control.
$dockerDesktop = Join-Path $env:ProgramFiles 'Docker\Docker\Docker Desktop.exe'
if (Test-Path -LiteralPath $dockerDesktop) {
    $dockerName = 'PcControl.DockerDesktop'
    $dockerDescription = 'PcControl starts Docker Desktop at user logon without the Run-key startup delay.'
    $dockerTask = Get-ScheduledTask -TaskName $dockerName -ErrorAction SilentlyContinue
    if ($dockerTask -and $dockerTask.Description -ne $dockerDescription) {
        throw 'An unrelated scheduled task already uses the Docker task name.'
    }
    $dockerAction = New-ScheduledTaskAction -Execute $dockerDesktop
    Register-ScheduledTask -TaskName $dockerName -Action $dockerAction -Trigger $trigger `
        -Principal $principal -Settings $settings -Description $dockerDescription -Force | Out-Null
}
$verified = Get-ScheduledTask -TaskName $taskName
if ($verified.Actions.Execute -notmatch 'wscript\.exe$') { throw 'Startup task verification failed.' }
[pscustomobject]@{ StartupEnabled = $true; TaskName = $taskName; InterfaceName = $InterfaceName; ConsoleWindow = $false }
