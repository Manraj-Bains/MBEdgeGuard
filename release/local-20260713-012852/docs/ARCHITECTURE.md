# Architecture

## Components

### EdgeGuard.Host (WPF, .NET 10)

- WebView2 host
- Named-pipe **client** to `MBEdgeGuard.Live.v1`
- Validates NDJSON (size, schema version, sequence, timestamps, `mock`/`ninjatrader` sources)
- Rejects `ready` decisions from `source: ninjatrader` (Checkpoint 2 policy)
- Computes offline / live / stale
- Forwards envelopes to React; accepts settings-only messages back

### EdgeGuard.UI (React)

- Renders bridge-provided decisions (does not calculate trading advice)
- **DEMO DATA** vs **NINJATRADER DATA** badges by source
- For NinjaTrader: neutral wait card, “Not calculated yet” beginner tiles, Live market data card, read-only banner

### EdgeGuard.MockBridge (.NET 10)

- Named-pipe **server** for demo scenarios (`wait` / `blocked` / `ready`)
- Remains fully supported alongside Checkpoint 2

### NinjaTrader AddOn (`ninjatrader/MBEdgeGuardBridge.cs`)

- NinjaScript AddOn for NinjaTrader 8 (.NET Framework 4.8 syntax)
- Named-pipe **server** on the same pipe name
- Read-only observation of market/account/connection events
- Coalesced snapshots ≤ 10/sec + heartbeats
- Compiled **inside NinjaTrader**, not by this solution

## Data flow

```
MockBridge OR NinjaTrader AddOn (server)
        ↓  named pipe MBEdgeGuard.Live.v1
EdgeGuard.Host (client)
        ↓  PostWebMessageAsJson
React UI
```

## Why trading calculations stay in NinjaTrader later

- Market timing and account truth are authoritative on the NT side
- UI remains a narrow renderer/coaching surface
- Checkpoint 2 only connects data; regime/risk/strategy engines come later
