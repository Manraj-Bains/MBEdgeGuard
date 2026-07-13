# MB EdgeGuard Live Protocol v1

Local-only communication between the desktop host and a market-data bridge.

## Transport

| Setting | Value |
| --- | --- |
| Pipe name | `MBEdgeGuard.Live.v1` |
| Framing | Newline-delimited JSON (NDJSON) |
| Encoding | UTF-8 |
| Max message size | 65,536 bytes |
| Max snapshot rate | 10 per second |

The bridge (mock or NinjaTrader AddOn) is the named-pipe **server**. The WPF host is the named-pipe **client**.

## Message types

- `snapshot` — full market, decision, risk, and optional bridge state
- `heartbeat` — keep-alive without market updates
- `status` — informational, warning, or error notices

See `schema.json` for the authoritative JSON Schema.

## Decision states

`ready` · `wait` · `blocked` · `offline` · `stale`

## Sources

- `mock` — simulated demo data (Checkpoint 1 scenarios)
- `ninjatrader` — read-only live observation from NinjaTrader 8 (Checkpoint 2)

Checkpoint 2 NinjaTrader snapshots always publish a neutral **wait** decision (analysis not enabled). `ready` is not used for `source: ninjatrader`.

## Nullable values

Unknown or unavailable market/account values must be `null`. Never invent prices, P&L, or account numbers. A real flat position may use quantity `0`; an unavailable value must not be shown as zero.
