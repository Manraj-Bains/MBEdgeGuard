# Validation gates

A research report is **not** validated merely because net P&L is positive.

Automated gates (`EdgeGuard.Validation`) require:

1. Valid schema
2. Out-of-sample range present
3. Fees/slippage included
4. Minimum sample size
5. Walk-forward/rolling results present
6. Strategy + analytics versions match the live engine
7. Instrument settings match

Then separately:

8. Human checks “I reviewed this research report”
9. Explicit evidence-gated guidance enable

Changing strategy parameters invalidates activation.
