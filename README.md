# MB EdgeGuard

Local Windows desktop decision-support dashboard for a future NinjaTrader 8 workflow.

**Checkpoint 1** proves the desktop shell, React UI, named-pipe transport, and demo market updates. It uses **DEMO DATA only**.

## What it does now

- Opens as a normal WPF desktop application hosting a React UI in WebView2
- Connects to a local named pipe (`MBEdgeGuard.Live.v1`)
- Displays simulated MNQ DEMO prices and decision states: READY, WAIT, BLOCKED, OFFLINE, STALE
- Reconnects automatically when the mock bridge restarts
- Persists local UI settings

## What it does not do yet

- Does **not** connect to NinjaTrader
- Does **not** connect to a brokerage or prop account
- Does **not** submit, cancel, or modify orders
- Does **not** provide real trading advice
- Does **not** implement a validated trading strategy
- Does **not** claim profitability — profitability has **not** been established

Every market message is marked `source: "mock"` and the UI always shows a **DEMO DATA** badge.

## Required software

- Windows 10/11
- Node.js 20+ and npm
- .NET 10 SDK
- Microsoft Edge WebView2 Runtime
- Git (optional, for version control)

## Install dependencies

```bash
npm run install:all
```

This installs UI npm packages and restores .NET packages.

## Run the wait scenario (mock bridge)

In one terminal:

```bash
npm run mock:wait
```

Equivalent:

```bash
dotnet run --project tools/EdgeGuard.MockBridge -- wait
```

## Run the dashboard

In another terminal:

```bash
npm run dev
```

This starts the Vite UI at `http://localhost:5173` and launches the WPF host in development mode (`EDGEGUARD_DEV=1`).

The mock bridge is **not** started by `npm run dev` — start it separately.

## Test blocked and ready scenarios

```bash
npm run mock:blocked
npm run mock:ready
```

READY clearly displays: **DEMO — NOT VALIDATED TRADING ADVICE**.

## Test disconnect and reconnect

1. Start `npm run mock:wait` and `npm run dev`
2. Confirm prices move and the bridge shows LIVE
3. Stop the mock bridge (Ctrl+C) — dashboard should show **OFFLINE**
4. Start the mock bridge again — dashboard should reconnect automatically

## Typecheck, test, and build

```bash
npm run typecheck
npm run test
npm run build
```

`npm run build` builds the React production assets, builds the .NET solution, and copies UI files into the WPF output `ui/` folder for offline WebView2 loading.

## Troubleshoot WebView2

- Install the [Evergreen WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)
- If the host shows the native fallback panel, restart after installing the runtime
- Development mode needs Vite on port 5173
- Production mode needs `src/EdgeGuard.UI/dist` (created by `npm run build`)

## Troubleshoot the named-pipe connection

- Confirm the mock bridge is running and listening on `MBEdgeGuard.Live.v1`
- Only one bridge instance should own the pipe at a time
- Check `%LocalAppData%\MBEdgeGuard\logs\` for JSONL connection events
- Firewall is not involved — this is a local named pipe, not TCP

## Project layout

See `docs/ARCHITECTURE.md` for component roles and the future NinjaTrader path.
