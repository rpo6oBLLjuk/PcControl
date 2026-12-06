#requires -RunAsAdministrator
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [ValidateSet('win-x64')]
    [string]$Runtime = 'win-x64'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'PcControl.Service\PcControl.Service.csproj'
$publishDirectory = Join-Path $root "publish\PcControl.Service"
$serviceName = 'PcControl.Service'
$serviceExecutable = Join-Path $publishDirectory 'PcControl.Service.exe'

$stagingDirectory = Join-Path $env:LOCALAPPDATA ('Temp\opencode\pccontrol-service-' + [guid]::NewGuid().ToString('N'))
dotnet publish $project `
    --configuration $Configuration `
    --runtime $Runtime `
    --self-contained false `
    --output $stagingDirectory

if ($LASTEXITCODE -ne 0) { throw 'Service publication failed; the running service was left untouched.' }
if (-not (Test-Path (Join-Path $stagingDirectory 'PcControl.Service.exe'))) {
    throw 'Published service executable was not found in the staging directory.'
}
if (Get-Service -Name $serviceName -ErrorAction SilentlyContinue) {
    Stop-Service -Name $serviceName -ErrorAction Stop
    (Get-Service -Name $serviceName).WaitForStatus('Stopped', (New-TimeSpan -Seconds 30))
}
New-Item -ItemType Directory -Path $publishDirectory -Force | Out-Null
Get-ChildItem -LiteralPath $stagingDirectory -File | Where-Object {
    $_.Name -notlike 'appsettings*.json' -or -not (Test-Path (Join-Path $publishDirectory $_.Name))
} | Copy-Item -Destination $publishDirectory -Force

if (-not (Test-Path $serviceExecutable)) {
    throw "Published service executable was not found: $serviceExecutable"
}

$binaryPath = '"{0}"' -f $serviceExecutable
if (Get-Service -Name $serviceName -ErrorAction SilentlyContinue) {
    sc.exe config $serviceName binPath= $binaryPath start= auto | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Could not configure the Windows service.' }
} else {
    New-Service `
        -Name $serviceName `
        -BinaryPathName $binaryPath `
        -DisplayName 'PcControl Service' `
        -Description 'Local PC control service for Home Assistant.' `
        -StartupType Automatic | Out-Null
}

sc.exe failure $serviceName reset= 86400 actions= restart/60000/restart/60000/restart/60000 | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'Could not configure service recovery.' }
Start-Service -Name $serviceName
Get-Service -Name $serviceName

# Media controls require an agent in the interactive user's session.
& (Join-Path $PSScriptRoot 'Install-PcControlMediaAgent.ps1') -Configuration $Configuration
