# MB EdgeGuard

Local Windows desktop decision-support platform for NinjaTrader 8 workflows.

**Real data ≠ validated advice. Profitability has not been established. The live bridge cannot place trades.**

## Quick start (mock)

```bash
npm run install:all
npm run mock:wait
npm run dev
```

## Complete verify

```bash
npm run complete:verify
```

## NinjaTrader files (manual compile)

```bash
npm run nt:copy-all
```

Compile order: Models → Analytics → MultiTimeframe → Bridge → ResearchStrategy (Analyzer-only).

Prefer **Sim101**. Never enable the research strategy on a live chart/account.

If Live Coach shows Missing analytics while Level 1 quotes work, see `ninjatrader/BARSREQUEST_REPAIR.md`.

## Still locked by design

- Live `SETUP ELIGIBLE` without imported + human-reviewed + explicitly activated research
- Any profitability claim
- Automatic NinjaTrader install/compile or Strategy Analyzer runs
- Order submission (live bridge remains read-only)