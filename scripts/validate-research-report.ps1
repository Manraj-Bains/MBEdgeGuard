#Requires -Version 5.1
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [string]$Path
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Path)) {
    Write-Error "Report not found: $Path"
    exit 2
}

$json = Get-Content -LiteralPath $Path -Raw -Encoding UTF8
$tmp = Join-Path $env:TEMP ("eg-report-" + [guid]::NewGuid().ToString('N') + ".json")
Set-Content -LiteralPath $tmp -Value $json -Encoding UTF8

# Lightweight schema checks in PowerShell (full gates are in EdgeGuard.Validation).
$obj = $json | ConvertFrom-Json
$failures = @()
if ($obj.schemaVersion -ne 1) { $failures += 'schemaVersion must be 1' }
if (-not $obj.strategyVersion) { $failures += 'missing strategyVersion' }
if (-not $obj.analyticsVersion) { $failures += 'missing analyticsVersion' }
if (-not $obj.outOfSampleRange) { $failures += 'missing outOfSampleRange' }
if (-not $obj.walkForwardConfiguration) { $failures += 'missing walkForwardConfiguration' }
if ([int]$obj.totalTrades -lt 1) { $failures += 'totalTrades missing/invalid' }

Write-Host "Report: $Path"
if ($failures.Count -gt 0) {
    Write-Host 'FAILED basic schema checks:'
    $failures | ForEach-Object { Write-Host " - $_" }
    Write-Host 'Note: Positive P&L alone never validates a strategy.'
    exit 1
}

Write-Host 'Basic schema checks passed.'
Write-Host 'Next: human review + explicit activation is still required before SETUP ELIGIBLE.'
Write-Host 'Use EdgeGuard.Validation in tests/host for full automated gates.'
exit 0
