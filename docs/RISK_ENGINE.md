# Risk engine

Generic configurable profiles in `src/EdgeGuard.Risk`.

Unavailable account values remain **null** and are never treated as `$0`.

Suggested quantity uses floor division of max risk / (stop distance × point value) and **never creates an order**.

Quantity is refused when stop, point value, profile risk, instrument permission, lockouts, or required P&L are unavailable/stale.
