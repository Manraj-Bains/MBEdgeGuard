# NinjaTrader integration

Checkpoint 1 does **not** include a NinjaTrader bridge.

- Nothing should be installed into NinjaTrader during Checkpoint 1
- Use `EdgeGuard.MockBridge` for local demo data only
- The future bridge will be **read-only** initially
- Time-sensitive market and account calculations will remain inside NinjaTrader
- The named-pipe protocol (`MBEdgeGuard.Live.v1`) will stay compatible so the desktop host and UI can switch from mock → NT8 without redesigning the renderer
