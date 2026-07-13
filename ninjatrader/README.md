# NinjaTrader integration

## Checkpoint 1

Use `tools/EdgeGuard.MockBridge` for demo data. Nothing needs to be installed into NinjaTrader.

## Checkpoint 2

A read-only NinjaTrader 8 AddOn source lives in this folder:

- `MBEdgeGuardBridge.cs` — paste into NinjaScript Editor and compile inside NinjaTrader
- `INSTALL.md` — beginner installation steps
- `TESTING.md` — verification checklist
- `TROUBLESHOOTING.md` — common failures
- `bridge-settings.example.txt` — non-sensitive settings example

The AddOn is the named-pipe **server** on `MBEdgeGuard.Live.v1`. The existing WPF host remains the client.

### Rules for Checkpoint 2

- Read-only observation only (no order submission/cancel/change/flatten)
- Time-sensitive market callbacks stay lightweight; snapshots are coalesced and rate-limited
- Protocol stays compatible with the mock bridge
- Do not automatically copy files into the NinjaTrader installation from this repo

Use `npm run bridge:copy` to place the AddOn source on the clipboard for manual paste.
