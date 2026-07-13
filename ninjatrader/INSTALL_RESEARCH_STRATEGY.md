# Install research strategy (Analyzer-only)

**WARNING:** Do not enable `MBEdgeGuardResearchStrategy` on a live chart or live/funded account.

1. `npm run nt:copy-all` (or copy `MBEdgeGuardResearchStrategy.cs` alone)
2. NinjaScript Editor → New Strategy → name `MBEdgeGuardResearchStrategy`
3. Paste file contents and compile with F5
4. Use **Strategy Analyzer** only
5. Realtime new entries are refused by code guard
