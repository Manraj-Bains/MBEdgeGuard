# Run research (Strategy Analyzer)

1. Install strategy per `INSTALL_RESEARCH_STRATEGY.md`
2. Open Strategy Analyzer
3. Select instrument/date ranges; keep an untouched out-of-sample window
4. Set commission + slippage
5. Run baseline, then add one filter at a time
6. Export results into the research-report schema (`config/research-validation.example.json`)
7. `npm run research:validate -- path\to\report.json`
8. Human review + explicit activation still required

Never enable the strategy on a live chart/account.
