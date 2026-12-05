#requires -RunAsAdministrator
[CmdletBinding()]
param(
    [ValidateRange(10, 60)]
    [int]$DurationSeconds = 45,
    [string]$OutputDirectory = (Join-Path $env:LOCALAPPDATA 'Temp\opencode\pccontrol-matter-trace')
)

$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$sessionName = 'capture-' + (Get-Date -Format 'yyyyMMdd-HHmmss')
$packetFile = Join-Path $OutputDirectory ($sessionName + '.etl')
$textFile = Join-Path $OutputDirectory ($sessionName + '.txt')
$pcapFile = Join-Path $OutputDirectory ($sessionName + '.pcapng')
$resultPath = Join-Path $OutputDirectory 'result.json'
$result = [ordered]@{ Success = $false; Started = $false; PacketFile = $packetFile }
$filterNames = @(('PcControlMdns-' + $sessionName), ('PcControlMatter-' + $sessionName))
$addedFilters = @()
$capturing = $false
try {
    $traceSessions = (& logman.exe query -ets 2>&1 | Out-String)
    if ($traceSessions -match '(?i)\bPktMon\b') {
        throw 'An existing PktMon trace is active. Leave it running and inspect it separately.'
    }
    & pktmon.exe filter list | Set-Content (Join-Path $OutputDirectory ($sessionName + '-previous-filters.txt'))
    foreach ($index in 0..1) {
        $port = @(5353, 5540)[$index]
        & pktmon.exe filter add $filterNames[$index] -t UDP -p $port | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'Could not add a temporary packet filter.' }
        $addedFilters += $filterNames[$index]
    }
    & pktmon.exe start --capture --comp all --pkt-size 256 --file-size 16 --file-name $packetFile | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Could not start packet capture.' }
    $capturing = $true
    $result.Started = $true
    $result.StartedAt = (Get-Date -Format o)
    $result.DurationSeconds = $DurationSeconds
    $result | ConvertTo-Json | Set-Content $resultPath -Encoding UTF8
    Start-Sleep -Seconds $DurationSeconds
    & pktmon.exe stop | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Could not stop packet capture.' }
    $capturing = $false
    & pktmon.exe etl2txt $packetFile --out $textFile --verbose | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Could not format the packet trace.' }
    & pktmon.exe etl2pcap $packetFile --out $pcapFile | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Could not convert the packet trace.' }
    $result.TextFile = $textFile
    $result.PcapFile = $pcapFile
    $result.CompletedAt = (Get-Date -Format o)
    $result.Success = $true
}
catch { $result.Error = $_.Exception.Message }
finally {
    if ($capturing) { & pktmon.exe stop | Out-Null }
    foreach ($filterName in $addedFilters) { & pktmon.exe filter remove $filterName | Out-Null }
    $result | ConvertTo-Json | Set-Content $resultPath -Encoding UTF8
}
if (-not $result.Success) { throw $result.Error }
