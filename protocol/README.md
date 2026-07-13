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

The mock bridge is the named-pipe **server**. The WPF host is the named-pipe **client**.

## Message types

- `snapshot` — full market, decision, and risk state
- `heartbeat` — keep-alive without market updates
- `status` — informational, warning, or error notices

See `schema.json` for the authoritative JSON Schema.

## Decision states

`ready` · `wait` · `blocked` · `offline` · `stale`

## Sources (Checkpoint 1)

- `mock` — simulated demo data only

Unknown or unavailable account values must be `null`. Never invent account numbers or dollar amounts.
