#requires -RunAsAdministrator
[CmdletBinding()]
param(
    [string]$InterfaceName = 'Ethernet',
    [switch]$TrustHomeNetwork,
    [switch]$ConfigureServiceToken,
    [string]$ResultPath = (Join-Path $env:LOCALAPPDATA 'PcControl\Matterbridge\network-setup.json')
)

$ErrorActionPreference = 'Stop'
$result = [ordered]@{ Success = $false; InterfaceName = $InterfaceName }
try {
    $profile = Get-NetConnectionProfile -InterfaceAlias $InterfaceName
    $result.ProfileBefore = $profile.NetworkCategory.ToString()
    if ($profile.NetworkCategory -ne 'Private') {
        if (-not $TrustHomeNetwork) {
            throw 'The selected network is not Private. Use -TrustHomeNetwork only for your trusted home network.'
        }
        Set-NetConnectionProfile -InterfaceIndex $profile.InterfaceIndex -NetworkCategory Private
    }

    $nodePath = (Get-Command node.exe -ErrorAction Stop).Source
    $rules = @(
        @{ Name = 'PcControl.Matter.UDP'; Protocol = 'UDP'; Ports = @('5353', '5540') },
        @{ Name = 'PcControl.Matter.TCP'; Protocol = 'TCP'; Ports = @('5540') }
    )
    foreach ($rule in $rules) {
        if (Get-NetFirewallRule -Name $rule.Name -ErrorAction SilentlyContinue) {
            Set-NetFirewallRule -Name $rule.Name -Enabled True -Direction Inbound `
                -Action Allow -Profile Private -InterfaceAlias $InterfaceName `
                -Program $nodePath -Protocol $rule.Protocol -LocalPort $rule.Ports `
                -RemoteAddress LocalSubnet
        }
        else {
            New-NetFirewallRule -Name $rule.Name -DisplayName $rule.Name `
                -Group 'PcControl local Matter' -Enabled True -Direction Inbound `
                -Action Allow -Profile Private -InterfaceAlias $InterfaceName `
                -Program $nodePath -Protocol $rule.Protocol -LocalPort $rule.Ports `
                -RemoteAddress LocalSubnet | Out-Null
        }
    }

    if ($ConfigureServiceToken) {
        $projectRoot = Split-Path -Parent $PSScriptRoot
        $secretsPath = Join-Path $projectRoot 'homeassistant\secrets.yaml'
        $yaml = [IO.File]::ReadAllText($secretsPath, [Text.Encoding]::UTF8)
        $entry = [regex]::Match($yaml, '(?m)^pc_control_api_authorization\s*:\s*(.+?)\s*$')
        if (-not $entry.Success) { throw 'Home Assistant API authorization was not found.' }
        $authorization = $entry.Groups[1].Value.Trim()
        if ($authorization.StartsWith('"') -and $authorization.EndsWith('"')) {
            $authorization = $authorization | ConvertFrom-Json
        }
        elseif ($authorization.StartsWith("'") -and $authorization.EndsWith("'")) {
            $authorization = $authorization.Substring(1, $authorization.Length - 2).Replace("''", "'")
        }
        if ($authorization -cnotmatch '^Bearer [\x21-\x7e]+$') {
            throw 'Home Assistant API authorization must contain a valid Bearer token.'
        }
        $serviceKey = 'HKLM:\SYSTEM\CurrentControlSet\Services\PcControl.Service'
        $settings = Get-ItemProperty -LiteralPath $serviceKey
        $serviceEnvironment = @($settings.Environment | Where-Object {
            $_ -and $_ -notmatch '^(?i)PcControl__ApiToken='
        })
        $serviceEnvironment += 'PcControl__ApiToken=' + $authorization.Substring(7)
        New-ItemProperty -LiteralPath $serviceKey -Name Environment -PropertyType MultiString `
            -Value $serviceEnvironment -Force | Out-Null
        Restart-Service -Name 'PcControl.Service'
        $result.ServiceTokenConfigured = $true
    }

    $result.ProfileAfter = (Get-NetConnectionProfile -InterfaceAlias $InterfaceName).NetworkCategory.ToString()
    $result.FirewallRules = @($rules | ForEach-Object { $_.Name })
    $result.Success = $true
}
catch {
    $result.Error = $_.Exception.Message
}
finally {
    $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $ResultPath -Encoding UTF8
}

if (-not $result.Success) { throw $result.Error }
$result | ConvertTo-Json -Depth 4
