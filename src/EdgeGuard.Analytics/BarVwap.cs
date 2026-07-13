namespace EdgeGuard.Analytics;

/// <summary>
/// Bar-based session VWAP using typical price * volume.
/// Formula: sum((H+L+C)/3 * V) / sum(V) over bars in the current session.
/// This is NOT claimed to match tick-based Order Flow VWAP.
/// </summary>
public static class BarVwap
{
    public static decimal? Compute(IReadOnlyList<OhlcvBar> sessionBars)
    {
        if (sessionBars.Count == 0)
            return null;

        decimal pv = 0m;
        long vol = 0;
        foreach (var bar in sessionBars)
        {
            if (!bar.IsComplete || bar.Volume <= 0)
                continue;
            var typical = (bar.High + bar.Low + bar.Close) / 3m;
            pv += typical * bar.Volume;
            vol += bar.Volume;
        }

        if (vol <= 0)
            return null;

        return pv / vol;
    }

    public static int CountMeaningfulCrossings(IReadOnlyList<OhlcvBar> bars, decimal vwap, decimal tickSize)
    {
        if (bars.Count < 2 || tickSize <= 0)
            return 0;

        var crossings = 0;
        var prevSide = Side(bars[0].Close, vwap, tickSize);
        for (var i = 1; i < bars.Count; i++)
        {
            var side = Side(bars[i].Close, vwap, tickSize);
            if (prevSide == 0)
            {
                prevSide = side;
                continue;
            }

            if (side != 0 && side != prevSide)
            {
                crossings++;
                prevSide = side;
            }
            else if (side != 0)
            {
                prevSide = side;
            }
        }

        return crossings;
    }

    private static int Side(decimal price, decimal vwap, decimal tickSize)
    {
        var delta = price - vwap;
        if (Math.Abs(delta) < tickSize)
            return 0;
        return delta > 0 ? 1 : -1;
    }
}
