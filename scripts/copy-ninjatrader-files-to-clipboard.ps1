#Requires -Version 5.1
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$files = @(
    'MBEdgeGuardModels.cs',
    'MBEdgeGuardAnalytics.cs',
    'MBEdgeGuardMultiTimeframe.cs',
    'MBEdgeGuardBridge.cs',
    'MBEdgeGuardResearchStrategy.cs'
)

Write-Host ''
Write-Host 'MB EdgeGuard — NinjaTrader manual compile pack'
Write-Host 'Do NOT auto-install. Paste each file into NinjaScript Editor and compile with F5.'
Write-Host ''

$combined = New-Object System.Text.StringBuilder
$i = 1
foreach ($name in $files) {
    $path = Join-Path $repoRoot "ninjatrader\$name"
    if (-not (Test-Path $path)) { Write-Error "Missing $path"; exit 1 }
    $content = Get-Content -LiteralPath $path -Raw -Encoding UTF8
    [void]$combined.AppendLine("========== FILE $i / $($files.Count): $name ==========")
    [void]$combined.AppendLine($content)
    [void]$combined.AppendLine("")
    Write-Host ("[{0}] Ready: {1}" -f $i, $name)
    $i++
}

Set-Clipboard -Value $combined.ToString()

Write-Host ''
Write-Host 'Copied all NinjaTrader sources to the clipboard (concatenated with headers).'
Write-Host ''
Write-Host 'Manual compile order inside NinjaTrader:'
Write-Host '  1) Create AddOn/class stubs as needed, paste MBEdgeGuardModels.cs'
Write-Host '  2) Paste MBEdgeGuardAnalytics.cs'
Write-Host '  3) Paste MBEdgeGuardMultiTimeframe.cs'
Write-Host '  4) Replace AddOn MBEdgeGuardBridge with MBEdgeGuardBridge.cs'
Write-Host '  5) Create Strategy MBEdgeGuardResearchStrategy and paste research strategy'
Write-Host '  6) Compile with F5 — fix errors in the bottom panel'
Write-Host '  7) Prefer Sim101 for all verification'
Write-Host ''
Write-Host 'Research strategy is ANALYZER-ONLY. Never enable it on a live chart/account.'
Write-Host ''
