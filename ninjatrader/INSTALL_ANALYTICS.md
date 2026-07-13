# Install analytics files (NinjaTrader)

Manual only.

1. `npm run nt:copy-all`
2. In NinjaScript Editor, create/replace sources in this order:
   - `MBEdgeGuardModels.cs`
   - `MBEdgeGuardAnalytics.cs`
   - `MBEdgeGuardBridge.cs` (AddOn)
3. Compile with F5.
4. Do not claim compile success until NinjaTrader reports success.
