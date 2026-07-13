namespace EdgeGuard.Analytics;

/// <summary>
/// Relative volume vs same time-of-day buckets from prior sessions.
/// Returns null with reason when insufficient history exists.
/// </summary>
public static class RelativeVolume
{
    public sealed record Result(decimal? Value, string? UnavailableReason);

    public static Result Compute(
        IReadOnlyList<OhlcvBar> history,
        OhlcvBar current,
        SessionClock clock,
        int baselineSessions = 20)
    {
        if (baselineSessions < 1)
            return new Result(null, "invalid baseline");

        var currentLocal = clock.ToMarketLocal(current.StartUtc);
        var bucket = new TimeSpan(currentLocal.Hour, currentLocal.Minute, 0);
        var currentSession = clock.SessionDateKey(current.StartUtc);

        var sessionVolumes = new Dictionary<DateTimeOffset, long>();
        foreach (var bar in history)
        {
            if (!bar.IsComplete)
                continue;
            var local = clock.ToMarketLocal(bar.StartUtc);
            var b = new TimeSpan(local.Hour, local.Minute, 0);
            if (b != bucket)
                continue;
            var session = clock.SessionDateKey(bar.StartUtc);
            if (session == currentSession)
                continue;
            sessionVolumes[session] = bar.Volume;
        }

        if (sessionVolumes.Count < baselineSessions)
            return new Result(null, $"insufficient history ({sessionVolumes.Count}/{baselineSessions} sessions)");

        var baseline = sessionVolumes.Values.OrderByDescending(x => x).Take(baselineSessions).Average(x => (decimal)x);
        if (baseline <= 0)
            return new Result(null, "baseline volume is zero");

        return new Result(current.Volume / baseline, null);
    }
}

public static class ImportantLevels
{
    public sealed record Levels(
        decimal? PreviousRthHigh,
        decimal? PreviousRthLow,
        decimal? PreviousRthClose,
        decimal? OvernightHigh,
        decimal? OvernightLow,
        decimal? OpeningRangeHigh,
        decimal? OpeningRangeLow);

    public static Levels Compute(IReadOnlyList<OhlcvBar> bars, SessionClock clock, DateTimeOffset asOfUtc)
    {
        var currentSession = clock.SessionDateKey(asOfUtc);
        var priorSession = currentSession.AddDays(-1);

        decimal? prevHigh = null, prevLow = null, prevClose = null;
        decimal? onHigh = null, onLow = null;
        decimal? orHigh = null, orLow = null;

        foreach (var bar in bars.Where(b => b.IsComplete))
        {
            var session = clock.SessionDateKey(bar.StartUtc);
            var segment = clock.Classify(bar.StartUtc);
            var local = clock.ToMarketLocal(bar.StartUtc);

            if (session.Date == priorSession.Date && segment == SessionSegment.Regular)
            {
                prevHigh = prevHigh is null ? bar.High : Math.Max(prevHigh.Value, bar.High);
                prevLow = prevLow is null ? bar.Low : Math.Min(prevLow.Value, bar.Low);
                prevClose = bar.Close;
            }

            if (session.Date == currentSession.Date &&
                (segment == SessionSegment.Overnight || segment == SessionSegment.Premarket))
            {
                onHigh = onHigh is null ? bar.High : Math.Max(onHigh.Value, bar.High);
                onLow = onLow is null ? bar.Low : Math.Min(onLow.Value, bar.Low);
            }

            if (session.Date == currentSession.Date && segment == SessionSegment.Regular)
            {
                var minutesFromOpen = (local.TimeOfDay - clock.RegularOpen).TotalMinutes;
                if (minutesFromOpen >= 0 && minutesFromOpen < clock.OpeningRangeMinutes)
                {
                    orHigh = orHigh is null ? bar.High : Math.Max(orHigh.Value, bar.High);
                    orLow = orLow is null ? bar.Low : Math.Min(orLow.Value, bar.Low);
                }
            }
        }

        return new Levels(prevHigh, prevLow, prevClose, onHigh, onLow, orHigh, orLow);
    }
}

/// <summary>Bounded completed-bar series with duplicate/out-of-order protection.</summary>
public sealed class BarSeriesBuffer
{
    private readonly int _capacity;
    private readonly List<OhlcvBar> _bars = new();

    public BarSeriesBuffer(int capacity = 5000)
    {
        _capacity = Math.Max(100, capacity);
    }

    public IReadOnlyList<OhlcvBar> Bars => _bars;
    public SeriesHealth Health { get; private set; } = SeriesHealth.Loading;
    public string? LastError { get; private set; }
    public DateTimeOffset? LastBarEndUtc => _bars.Count == 0 ? null : _bars[^1].EndUtc;

    public bool TryAddCompleted(OhlcvBar bar)
    {
        if (!bar.IsComplete)
            return false;

        if (_bars.Count > 0)
        {
            var last = _bars[^1];
            if (bar.EndUtc == last.EndUtc)
                return false; // duplicate
            if (bar.EndUtc < last.EndUtc)
            {
                Health = SeriesHealth.Error;
                LastError = "out-of-order bar rejected";
                return false;
            }

            var expectedGap = bar.EndUtc - last.EndUtc;
            if (expectedGap > TimeSpan.FromMinutes(30))
            {
                Health = SeriesHealth.Missing;
                LastError = "data gap detected";
            }
        }

        _bars.Add(bar);
        while (_bars.Count > _capacity)
            _bars.RemoveAt(0);

        if (Health is not SeriesHealth.Missing and not SeriesHealth.Error)
            Health = SeriesHealth.Healthy;
        return true;
    }

    public void MarkStale() => Health = SeriesHealth.Stale;
    public void MarkLoading() => Health = SeriesHealth.Loading;
    public void MarkError(string error)
    {
        Health = SeriesHealth.Error;
        LastError = error;
    }

    public void Clear()
    {
        _bars.Clear();
        Health = SeriesHealth.Loading;
        LastError = null;
    }
}

public static class ConfirmationContext
{
    public static ConfirmationAgreement Evaluate(
        MarketDirectionObservation primary,
        MarketDirectionObservation confirmation)
    {
        if (primary == MarketDirectionObservation.Unavailable ||
            confirmation == MarketDirectionObservation.Unavailable)
            return ConfirmationAgreement.Unavailable;

        if (primary == MarketDirectionObservation.Unclear ||
            confirmation == MarketDirectionObservation.Unclear)
            return ConfirmationAgreement.Mixed;

        return primary == confirmation
            ? ConfirmationAgreement.Agrees
            : ConfirmationAgreement.Disagrees;
    }
}

public static class AnalyticsVersions
{
    public const string AnalyticsVersion = "analytics-1.0.0";
    public const string StrategyFamily = "trend-continuation-pullback";
    public const string StrategyVersion = "strategy-tcp-1.0.0";
}
