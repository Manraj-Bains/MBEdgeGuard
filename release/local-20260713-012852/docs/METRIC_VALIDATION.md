# Metric validation

Use **Research → Metric Validation** (advanced/research workflow) to compare EdgeGuard to NinjaTrader **manually**.

## Rules

- Nothing auto-passes.
- Missing comparisons remain `not_checked`.
- Export is local JSON only (no cloud upload).
- Forming bars are labeled separately from latest completed.

## Checklist

- Primary 1m / 5m / 15m timestamps
- VWAP, ATR 1/5/15
- Session reset, overnight/session levels
- Confirmation
- DST / session timezone

## Export fields

App/bridge/analytics versions, instruments, timestamps, parameters, displayed values, manual references, pass/fail/not_checked, notes.

## Expected timestamp example

At effective market `2026-07-13T08:18:41Z` (CloseTime):

| Series | Latest completed end | Forming end |
| --- | --- | --- |
| Primary 5m | 08:15 | 08:20 |
| Primary 15m | 08:15 | 08:30 |
