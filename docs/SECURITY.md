# Security — Checkpoint 1

## Local-only communication

- Transport is a Windows named pipe: `MBEdgeGuard.Live.v1`
- No cloud services, public ports, localhost TCP listeners, or external APIs
- No API keys or credentials are used or stored

## No order execution

- Checkpoint 1 cannot submit, cancel, or modify orders
- The React UI cannot reach order APIs
- The mock bridge only emits market/decision demo snapshots

## Bounded messages

- Maximum message size: 65,536 bytes
- Oversized and malformed payloads are rejected
- Duplicate and out-of-order sequences are ignored

## Limited WebView2 native interface

Exposed bridge surface is intentionally narrow:

- Host → UI: validated snapshot/connection envelopes
- UI → Host: settings only (mode, stale threshold, instrument, display prefs)

Not exposed:

- Arbitrary filesystem access
- Command or shell execution
- Credentials
- Unrestricted native APIs

## Logging

Logs are local JSONL files under `%LocalAppData%\MBEdgeGuard\logs\`.
They record connection and validation events, not credentials or tick spam.
