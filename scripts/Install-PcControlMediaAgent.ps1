[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release',
    [string]$UserId = ([Security.Principal.WindowsIdentity]::GetCurrent().User.Value),
    [string]$PublishedDirectory
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$destination = Join-Path $root 'publish\PcControl.MediaAgent'
if (-not $PublishedDirectory) {
    $PublishedDirectory = Join-Path $env:LOCALAPPDATA ('Temp\opencode\pccontrol-media-' + [guid]::NewGuid().ToString('N'))
    dotnet publish (Join-Path $root 'PcControl.MediaAgent\PcControl.MediaAgent.csproj') `
        --configuration $Configuration --runtime win-x64 --self-contained false --output $PublishedDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Media agent publication failed.' }
}
if (-not (Test-Path -LiteralPath (Join-Path $PublishedDirectory 'PcControl.MediaAgent.exe'))) {
    throw 'The media agent publication is incomplete.'
}
$taskName = 'PcControl.MediaAgent'
$description = 'PcControl media commands for the logged-in Windows user without a console.'
$existing = Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
if ($existing -and $existing.Description -ne $description) { throw 'An unrelated task uses the media agent task name.' }
# Capture process handles before stopping the task: task termination is asynchronous.
# Stop only this project's agent, never a different installed copy.
$agents = @(Get-CimInstance Win32_Process -Filter "Name='PcControl.MediaAgent.exe'" | Where-Object {
    $_.ExecutablePath -ieq (Join-Path $destination 'PcControl.MediaAgent.exe')
} | ForEach-Object { Get-Process -Id $_.ProcessId -ErrorAction SilentlyContinue })
try {
    if ($existing -and $existing.State -eq 'Running') { Stop-ScheduledTask -TaskName $taskName }
    foreach ($agent in $agents) {
        if (-not $agent.HasExited) { Stop-Process -InputObject $agent -ErrorAction Stop }
        if (-not $agent.WaitForExit(15000)) { throw 'The installed media agent did not stop in time.' }
    }
}
finally { foreach ($agent in $agents) { $agent.Dispose() } }
New-Item -ItemType Directory -Path $destination -Force | Out-Null
Get-ChildItem -LiteralPath $PublishedDirectory -File | Where-Object {
    $_.Name -ne 'monitor-settings.json' -or -not (Test-Path -LiteralPath (Join-Path $destination $_.Name))
} | Copy-Item -Destination $destination -Force
$action = New-ScheduledTaskAction -Execute (Join-Path $destination 'PcControl.MediaAgent.exe') -WorkingDirectory $destination
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $UserId
$principal = New-ScheduledTaskPrincipal -UserId $UserId -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries `
    -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew -ExecutionTimeLimit ([TimeSpan]::Zero) `
    -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1)
Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Principal $principal `
    -Settings $settings -Description $description -Force | Out-Null
Start-ScheduledTask -TaskName $taskName
[pscustomobject]@{ TaskName = $taskName; Executable = $action.Execute; UserId = $UserId; ConsoleWindow = $false }
