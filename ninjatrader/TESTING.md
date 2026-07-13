# Testing the NinjaTrader bridge

## Before connecting live data

1. Confirm Checkpoint 1 still works:

```bash
npm run mock:wait
npm run dev
```

2. Stop the mock bridge before starting the NinjaTrader AddOn pipe server.

## Dashboard checks (Sim101 recommended)

1. Install and compile the AddOn per `INSTALL.md`.
2. Start **MB EdgeGuard Bridge** with a known instrument and **Sim101**.
3. Run `npm run dev`.
4. Confirm:
   - Badge: **NINJATRADER DATA**
   - Primary card: **LIVE DATA CONNECTED**
   - Explanation mentions trading analysis is not enabled yet
   - Beginner cards say **Not calculated yet**
   - Live market data card shows last/bid/ask when available
   - Read-only banner is visible
   - No READY coaching for NinjaTrader source
   - Unavailable P&L shows as unavailable, not `$0`

## Disconnect / reconnect

1. Stop the bridge (Stop button) or close NinjaTrader → dashboard should go OFFLINE/stale as appropriate.
2. Start the bridge again → dashboard should reconnect automatically.
3. Restart the dashboard while the bridge keeps running → bridge should accept the new client.

## Automated repository tests

```bash
npm run checkpoint2:verify
```

This runs typecheck, UI tests, .NET tests (including static safety scans of `MBEdgeGuardBridge.cs`), and build.

## Manual compile note

Passing `checkpoint2:verify` does **not** prove the AddOn compiled inside NinjaTrader. Always compile with F5 in the NinjaScript Editor.
