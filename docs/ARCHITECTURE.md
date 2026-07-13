# Architecture — Checkpoint 1

## Components

### EdgeGuard.Host (WPF)

- .NET 10 Windows desktop application
- Hosts Microsoft WebView2
- Named-pipe **client** to `MBEdgeGuard.Live.v1`
- Validates NDJSON messages (size, schema version, sequence, timestamps)
- Computes effective connection state: **offline / live / stale**
- Forwards validated envelopes to React via `CoreWebView2.PostWebMessageAsJson`
- Accepts only safe settings updates from React (`postMessage`)
- Writes important events to local JSONL logs

### EdgeGuard.UI (React)

- TypeScript (strict), Vite, Zod, Vitest, modular CSS
- Renders decisions provided by the host/bridge
- Does **not** calculate trading decisions
- Loads from Vite in development; from local virtual-host mapped files in production

### EdgeGuard.MockBridge

- .NET 10 console named-pipe **server**
- Generates simulated MNQ DEMO market snapshots (≤ 10/sec)
- Scenarios: `wait`, `blocked`, `ready`
- Marks every message `source: "mock"`

### Protocol

Documented in `protocol/schema.json` and `protocol/README.md`.

Newline-delimited UTF-8 JSON, max 65,536 bytes per message.

## Data flow

```
MockBridge (server) --named pipe--> Host (client)
                                      |
                                      | PostWebMessageAsJson
                                      v
                                   React UI
                                      |
                                      | postMessage (settings only)
                                      v
                                     Host
```

## Future NinjaTrader replacement

Checkpoint 2 will replace the mock bridge with a **read-only** NinjaTrader 8 bridge that speaks the same named-pipe protocol.

Trading and time-sensitive calculations will remain **inside NinjaTrader**, not inside the React UI. The desktop app is a decision-support and coaching surface; the bridge owns market/account truth.

## Why calculations stay in NinjaTrader later

- Market data timing and account state are authoritative on the NinjaTrader side
- Avoids duplicated strategy logic drifting between processes
- Keeps the UI as a renderer and coaching surface with a narrow native interface
