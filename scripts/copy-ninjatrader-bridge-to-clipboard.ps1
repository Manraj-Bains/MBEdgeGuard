#Requires -Version 5.1
<#
.SYNOPSIS
  Copies ninjatrader/MBEdgeGuardBridge.cs to the Windows clipboard for manual paste into NinjaTrader.

.DESCRIPTION
  Does not modify NinjaTrader files and does not require administrator access.
#>

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$bridgePath = Join-Path $repoRoot 'ninjatrader\MBEdgeGuardBridge.cs'

if (-not (Test-Path -LiteralPath $bridgePath)) {
    Write-Error "Bridge source not found: $bridgePath"
    exit 1
}

$content = Get-Content -LiteralPath $bridgePath -Raw -Encoding UTF8
Set-Clipboard -Value $content

Write-Host ''
Write-Host 'Copied MBEdgeGuardBridge.cs to the Windows clipboard.'
Write-Host ''
Write-Host 'Next steps:'
Write-Host '  1. Stop any running mock bridge (npm run mock:*).'
Write-Host '  2. Open NinjaTrader 8 > New > NinjaScript Editor.'
Write-Host '  3. Create or open AddOn: MBEdgeGuardBridge.'
Write-Host '  4. Select all generated source and paste (Ctrl+V).'
Write-Host '  5. Compile with F5 and fix any compile errors shown in NinjaTrader.'
Write-Host '  6. Open New > MB EdgeGuard Bridge, select instrument + account, Start.'
Write-Host '  7. From the repo root run: npm run dev'
Write-Host ''
Write-Host "Source file: $bridgePath"
Write-Host ''
