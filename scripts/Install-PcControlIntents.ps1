[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$components = Join-Path $root 'homeassistant\custom_components'
$stage = Join-Path $env:LOCALAPPDATA ('Temp\opencode\pccontrol-intents-install-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stage -Force | Out-Null

# Keep upstream components outside Git; install the reviewed, pinned versions.
$releases = @(
    @{
        Domain = 'yandex_station_intents'; Version = '0.7.1'
        Url = 'https://github.com/dext0r/ha-yandex-station-intents/releases/download/v0.7.1/yandex_station_intents.zip'
        Sha256 = '2ccb4ebce9e63dd98cfccb63325402a2399209c5af57eeab6bccd55857e60702'
        RelativeSource = '.'
    },
    @{
        Domain = 'yandex_station'; Version = '3.22.3'
        Url = 'https://codeload.github.com/AlexxIT/YandexStation/zip/refs/tags/v3.22.3'
        Sha256 = '3673c5128d731bd02141007e8e25f811368563602efe10c178b65feb437e5b74'
        RelativeSource = 'YandexStation-3.22.3\custom_components\yandex_station'
    }
)

foreach ($release in $releases) {
    $destination = Join-Path $components $release.Domain
    if (Test-Path -LiteralPath $destination) {
        $manifestPath = Join-Path $destination 'manifest.json'
        if (-not (Test-Path -LiteralPath $manifestPath)) { throw "Existing component has no manifest: $destination" }
        $manifest = [IO.File]::ReadAllText($manifestPath) | ConvertFrom-Json
        if ($manifest.domain -ne $release.Domain -or $manifest.version -ne $release.Version) {
            throw "Existing $($release.Domain) differs from pinned version $($release.Version); manage its update separately."
        }
        Write-Output "$($release.Domain) $($release.Version) is already installed."
        continue
    }

    $archive = Join-Path $stage ($release.Domain + '.zip')
    Invoke-WebRequest -UseBasicParsing -Uri $release.Url -OutFile $archive -TimeoutSec 60
    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant() -ne $release.Sha256) {
        throw "Checksum mismatch: $($release.Domain)"
    }
    $extracted = Join-Path $stage $release.Domain
    Expand-Archive -LiteralPath $archive -DestinationPath $extracted
    $source = Join-Path $extracted $release.RelativeSource
    $manifest = [IO.File]::ReadAllText((Join-Path $source 'manifest.json')) | ConvertFrom-Json
    if ($manifest.domain -ne $release.Domain -or $manifest.version -ne $release.Version) {
        throw "Unexpected component manifest: $($release.Domain)"
    }
    New-Item -ItemType Directory -Path $components -Force | Out-Null
    Copy-Item -LiteralPath $source -Destination $destination -Recurse
    Write-Output "Installed $($release.Domain) $($release.Version)."
}

Write-Output 'Restart Home Assistant, then authenticate YandexStation and Yandex.Station Intents. See ALICE_INTENTS.md.'
