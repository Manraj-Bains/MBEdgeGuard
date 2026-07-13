namespace EdgeGuard.Analytics;

/// <summary>Wilder ATR. First ATR is simple average of TR; subsequent use Wilder smoothing.</summary>
public static class WilderAtr
{
    public static decimal TrueRange(OhlcvBar current, OhlcvBar? previous)
    {
        if (previous is null)
            return current.High - current.Low;

        var a = current.High - current.Low;
        var b = Math.Abs(current.High - previous.Close);
        var c = Math.Abs(current.Low - previous.Close);
        return Math.Max(a, Math.Max(b, c));
    }

    public static decimal? Compute(IReadOnlyList<OhlcvBar> bars, int period = 14)
    {
        if (period < 1 || bars.Count < period)
            return null;

        var trs = new List<decimal>(bars.Count);
        for (var i = 0; i < bars.Count; i++)
        {
            var prev = i == 0 ? null : bars[i - 1];
            trs.Add(TrueRange(bars[i], prev));
        }

        if (trs.Count < period)
            return null;

        decimal atr = 0m;
        for (var i = 0; i < period; i++)
            atr += trs[i];
        atr /= period;

        for (var i = period; i < trs.Count; i++)
            atr = ((atr * (period - 1)) + trs[i]) / period;

        return atr;
    }
}
