# Local release packager for MB EdgeGuard.
# Does NOT install into NinjaTrader. Does NOT include credentials.

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

Write-Host 'Building production artifacts...'
npm run build
if ($LASTEXITCODE -ne 0) { throw 'build failed' }

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$out = Join-Path $root "release\local-$stamp"
New-Item -ItemType Directory -Force -Path $out | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $out 'host') | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $out 'ninjatrader') | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $out 'docs') | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $out 'config') | Out-Null

$hostOut = Join-Path $root 'src\EdgeGuard.Host\bin\Release\net10.0-windows'
if (-not (Test-Path $hostOut)) {
  # Fallback: find newest Release host output
  $hostOut = Get-ChildItem -Path (Join-Path $root 'src\EdgeGuard.Host\bin') -Recurse -Filter 'EdgeGuard.Host.exe' -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match '\\Release\\' } |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1 -ExpandProperty DirectoryName
}
if (-not $hostOut -or -not (Test-Path $hostOut)) {
  throw "Host Release output not found under src/EdgeGuard.Host/bin"
}

Copy-Item -Path (Join-Path $hostOut '*') -Destination (Join-Path $out 'host') -Recurse -Force
Copy-Item -Path (Join-Path $root 'ninjatrader\*.cs') -Destination (Join-Path $out 'ninjatrader') -Force
Copy-Item -Path (Join-Path $root 'ninjatrader\README.md') -Destination (Join-Path $out 'ninjatrader') -Force -ErrorAction SilentlyContinue
Copy-Item -Path (Join-Path $root 'docs\*.md') -Destination (Join-Path $out 'docs') -Force
Copy-Item -Path (Join-Path $root 'config\research-run-manifest.template.json') -Destination (Join-Path $out 'config') -Force -ErrorAction SilentlyContinue

$installOrder = @"
MB EdgeGuard — local release
============================

1. Run host\EdgeGuard.Host.exe (WebView2 required).
2. Manually copy ninjatrader\*.cs into NinjaTrader folders (do not auto-install).
3. Compile order:
   - MBEdgeGuardModels.cs
   - MBEdgeGuardAnalytics.cs
   - MBEdgeGuardMultiTimeframe.cs
   - MBEdgeGuardBridge.cs
   - MBEdgeGuardResearchStrategy.cs (Strategies; Analyzer-only)
4. Clipboard helper from repo: npm run nt:copy-all
5. Complete manual metric validation (docs\METRIC_VALIDATION.md).
6. Strategy Analyzer research remains required (docs\FINAL_RESEARCH_STEPS.md).

Safety:
- Live bridge is read-only.
- Research strategy refuses realtime entries.
- SETUP ELIGIBLE locked without reviewed activation.
- Profitability is not established.
- NinjaTrader runtime verification is still manual.
"@
Set-Content -Path (Join-Path $out 'README.txt') -Value $installOrder -Encoding UTF8

$files = Get-ChildItem -Path $out -Recurse -File
$manifest = [ordered]@{
  schemaVersion = 1
  createdAtUtc = (Get-Date).ToUniversalTime().ToString('o')
  appVersion = (Get-Content (Join-Path $root 'package.json') | ConvertFrom-Json).version
  analyticsVersion = 'analytics-1.1.0'
  strategyVersion = 'strategy-tcp-1.0.0'
  barsTimestampConvention = 'CloseTime'
  files = @()
}
foreach ($f in $files) {
  $hash = (Get-FileHash -Algorithm SHA256 -Path $f.FullName).Hash
  $rel = $f.FullName.Substring($out.Length).TrimStart('\','/')
  $manifest.files += [ordered]@{ path = $rel; sha256 = $hash; bytes = $f.Length }
}
$manifest | ConvertTo-Json -Depth 6 | Set-Content -Path (Join-Path $out 'VERSION_MANIFEST.json') -Encoding UTF8

Write-Host "Release written to $out"
Write-Host 'DONE release:local'
