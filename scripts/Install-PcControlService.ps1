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

if (Get-Service -Name $serviceName -ErrorAction SilentlyContinue) {
    Stop-Service -Name $serviceName -Force -ErrorAction SilentlyContinue
}

dotnet publish $project `
    --configuration $Configuration `
    --runtime $Runtime `
    --self-contained false `
    --output $publishDirectory

if (-not (Test-Path $serviceExecutable)) {
    throw "Published service executable was not found: $serviceExecutable"
}

$binaryPath = '"{0}"' -f $serviceExecutable
if (Get-Service -Name $serviceName -ErrorAction SilentlyContinue) {
    sc.exe config $serviceName binPath= $binaryPath start= auto | Out-Host
} else {
    New-Service `
        -Name $serviceName `
        -BinaryPathName $binaryPath `
        -DisplayName 'PcControl Service' `
        -Description 'Local PC control service for Home Assistant.' `
        -StartupType Automatic | Out-Null
}

sc.exe failure $serviceName reset= 86400 actions= restart/60000/restart/60000/restart/60000 | Out-Host
Start-Service -Name $serviceName
Get-Service -Name $serviceName
