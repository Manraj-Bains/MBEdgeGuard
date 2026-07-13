# Complete platform testing

## Repository automated

```bash
npm run complete:verify
```

## Mock scenarios

```bash
npm run mock:wait
npm run mock:context
npm run mock:trend
npm run mock:range
npm run mock:news-blocked
npm run mock:risk-blocked
npm run mock:candidate
npm run mock:eligible
npm run dev
```

## NinjaTrader manual (not automated)

1. `npm run nt:copy-all`
2. Paste/compile Models → Analytics → Bridge → ResearchStrategy (F5)
3. Prefer Sim101
4. Research strategy is Analyzer-only — never enable on live chart/account

## Intentionally locked until activation

- Real NinjaTrader `SETUP ELIGIBLE` / READY coaching
- Any profitability claim
- Order submission (bridge remains read-only forever for live data)
