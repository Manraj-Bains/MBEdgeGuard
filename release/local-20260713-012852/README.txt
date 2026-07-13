MB EdgeGuard â€” local release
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
