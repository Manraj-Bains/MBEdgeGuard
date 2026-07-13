# MB EdgeGuard

Local Windows desktop decision-support dashboard for a NinjaTrader 8 workflow.

## Checkpoints

| Checkpoint | Status | What it proves |
| --- | --- | --- |
| **1** | Complete | Desktop shell, React UI, named pipe, **DEMO DATA** mock bridge |
| **2** | Complete (manual NT compile) | Read-only NinjaTrader AddOn source + dashboard support for `source: ninjatrader` |
| **3+** | Not implemented | Market regime / risk / research engines |

**Real NinjaTrader data does not equal validated trading advice.** Profitability has **not** been established. The bridge **cannot** place or modify orders.

## What it does now

- WPF + WebView2 host with React UI
- Local named pipe `MBEdgeGuard.Live.v1`
- Mock scenarios: WAIT / BLOCKED / READY (`source: mock`, **DEMO DATA**)
- Optional read-only NinjaTrader bridge (`source: ninjatrader`, **NINJATRADER DATA**)
- Reconnect + stale-data handling
- Neutral “LIVE DATA CONNECTED” state for NinjaTrader (analysis not enabled yet)

## What it does not do

- Submit, cancel, modify, or flatten orders
- Provide validated trading signals or profitability claims
- Calculate direction / activity / speed / regime for live NT data (Checkpoint 3+)
- Auto-install into NinjaTrader

## Required software

- Windows 10/11
- Node.js 20+ and npm
- .NET 10 SDK
- Microsoft Edge WebView2 Runtime
- NinjaTrader 8 (only for Checkpoint 2 live data)

## Install dependencies

```bash
npm run install:all
```

## Mock bridge (Checkpoint 1 — still supported)

```bash
npm run mock:wait
npm run dev
```

Also: `npm run mock:blocked` · `npm run mock:ready`

Stop the mock bridge before using the NinjaTrader AddOn (one pipe server at a time).

## NinjaTrader bridge (Checkpoint 2)

1. Stop any mock bridge.
2. Follow `ninjatrader/INSTALL.md` (compile inside NinjaTrader).
3. Copy source to clipboard:

```bash
npm run bridge:copy
```

4. Start **New → MB EdgeGuard Bridge**, select instrument + account (prefer **Sim101**), Start.
5. Run `npm run dev`.
6. Confirm badge **NINJATRADER DATA**.

## Typecheck, test, build, Checkpoint 2 verify

```bash
npm run typecheck
npm run test
npm run build
npm run checkpoint2:verify
```

## Troubleshoot

- WebView2: install the Evergreen WebView2 Runtime
- Named pipe: see `ninjatrader/TROUBLESHOOTING.md`
- Logs: `%LocalAppData%\MBEdgeGuard\logs\`
