# Manual NinjaTrader verification

Profitability is **not** established. Runtime verification is **manual**.

## Files to replace (AddOns / Strategies)

Copy from repo `ninjatrader/` (do not auto-install):

1. `MBEdgeGuardModels.cs`
2. `MBEdgeGuardAnalytics.cs`
3. `MBEdgeGuardMultiTimeframe.cs`
4. `MBEdgeGuardBridge.cs`
5. `MBEdgeGuardResearchStrategy.cs` (Strategies folder; Analyzer-only)

Clipboard helper: `npm run nt:copy-all`

## Exact compile order

1. MBEdgeGuardModels.cs  
2. MBEdgeGuardAnalytics.cs  
3. MBEdgeGuardMultiTimeframe.cs  
4. MBEdgeGuardBridge.cs  
5. MBEdgeGuardResearchStrategy.cs  

## After compile — bar correctness check

At effective market time ≈ `T`:

- Latest completed primary 5m end ≤ `T` (example: at `08:18:41` expect **08:15**, not 08:20)
- Latest completed primary 15m end ≤ `T` (example: at `08:18:41` expect **08:15**, not 08:30)
- Forming 5m end = active interval end (e.g. 08:20)
- Forming 15m end = active interval end (e.g. 08:30)
- Confirmed ATR/VWAP/direction use completed bars only
- Tick last/bid/ask remain live

Convention: NT `GetTime` = **CloseTime** (chart label / bar end).

## Safety checks

- Bridge remains observational (no orders).
- Research strategy prints realtime entry refusal if enabled live.
- SETUP ELIGIBLE stays locked without reviewed activation.
