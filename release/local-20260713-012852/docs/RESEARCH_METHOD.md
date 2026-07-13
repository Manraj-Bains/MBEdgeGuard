# Research method

Candidate family: **trend continuation after a controlled pullback** (`strategy-tcp-1.0.0`).

This is a **hypothesis**, not a validated edge.

## Process

1. Record completed-bar observations (`EdgeGuard.Research` recorder).
2. Offline-label forward outcomes (`npm run data:label -- <file>`).
3. Install `MBEdgeGuardResearchStrategy` manually and run Strategy Analyzer.
4. Compare baseline vs single filters gradually (VWAP, time, volume, confirmation, news).
5. Keep an untouched out-of-sample window.
6. Export a versioned research report and validate (`npm run research:validate -- <report.json>`).
7. Human review + explicit activation are required before SETUP ELIGIBLE.

Historical results do not guarantee future results. Profitability has not been established.
