# Final research steps (Strategy Analyzer)

Do **not** invent results. Do **not** claim profitability. Live SETUP ELIGIBLE stays locked until human-reviewed activation.

## Workflow

1. Baseline backtest (Analyzer-only strategy).
2. Apply commissions and slippage.
3. Define in-sample period.
4. Keep an untouched out-of-sample period.
5. Walk-forward testing.
6. Parameter sensitivity.
7. Separate long and short.
8. Separate sessions.
9. Separate volatility regimes.
10. Export results.
11. Create/import research report JSON into the Research page.
12. Manual human review checkbox.
13. Explicit activation (evidence-gated guidance).
14. Changing strategy-relevant parameters invalidates activation.

## Manifest template

Copy `config/research-run-manifest.template.json` for each real run. Do not commit fake completed manifests.

## Analyzer vs live

- Analyzer: `Calculate.OnBarClose` completed bars; realtime entries refused.
- Live: BarsRequest CloseTime + effective market time gate; completedBars vs currentFormingBar.
- Shared idea: never treat forming HTF bars as confirmed context.
