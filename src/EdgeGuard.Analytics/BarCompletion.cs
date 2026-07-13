namespace EdgeGuard.Analytics;

/// <summary>
/// Timestamp convention for NinjaTrader minute BarsRequest / chart data box.
/// NT GetTime(i) returns the bar close/end timestamp (what the chart displays),
/// not the open. Interval start is End − period.
/// </summary>
public enum BarsTimestampConvention
{
    /// <summary>Source timestamp is bar open. End = Start + period.</summary>
    OpenTime = 0,

    /// <summary>
    /// Source timestamp is bar close/end (NinjaTrader GetTime / chart label).
    /// Start = End − period.
    /// </summary>
    CloseTime = 1
}

public static class BarIntervalSemantics
{
    /// <summary>NinjaTrader BarsRequest minute series use close-time stamps.</summary>
    public const BarsTimestampConvention NinjaTraderMinuteConvention = BarsTimestampConvention.CloseTime;

    public static DateTimeOffset NormalizeToUtc(DateTime value)
    {
        return value.Kind switch
        {
            DateTimeKind.Utc => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)),
            DateTimeKind.Local => new DateTimeOffset(value.ToUniversalTime()),
            // Unspecified from NT is exchange/local display time — convert via Local.
            _ => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Local).ToUniversalTime())
        };
    }

    public static DateTimeOffset NormalizeToUtc(DateTimeOffset value) => value.ToUniversalTime();

    public static (DateTimeOffset StartUtc, DateTimeOffset EndUtc) IntervalFromSource(
        DateTimeOffset sourceUtc,
        TimeSpan period,
        BarsTimestampConvention convention)
    {
        if (period <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(period));

        sourceUtc = sourceUtc.ToUniversalTime();
        return convention switch
        {
            BarsTimestampConvention.CloseTime => (sourceUtc - period, sourceUtc),
            BarsTimestampConvention.OpenTime => (sourceUtc, sourceUtc + period),
            _ => (sourceUtc, sourceUtc + period)
        };
    }

    /// <summary>
    /// Completed when the interval has fully elapsed: effectiveMarketTime &gt;= EndUtc.
    /// At 08:18:41 a 5m bar ending 08:20 is still forming; prior bar ending 08:15 is latest completed.
    /// </summary>
    public static bool IsCompleted(DateTimeOffset endUtc, DateTimeOffset effectiveMarketTimeUtc) =>
        effectiveMarketTimeUtc.ToUniversalTime() >= endUtc.ToUniversalTime();

    public static bool IsForming(DateTimeOffset startUtc, DateTimeOffset endUtc, DateTimeOffset effectiveMarketTimeUtc)
    {
        var t = effectiveMarketTimeUtc.ToUniversalTime();
        return t >= startUtc.ToUniversalTime() && t < endUtc.ToUniversalTime();
    }

    /// <summary>
    /// Invariant: a latest-completed end timestamp must never exceed effective market time.
    /// </summary>
    public static bool LatestCompletedIsValid(DateTimeOffset? latestCompletedEndUtc, DateTimeOffset effectiveMarketTimeUtc) =>
        latestCompletedEndUtc is null ||
        latestCompletedEndUtc.Value.ToUniversalTime() <= effectiveMarketTimeUtc.ToUniversalTime();
}

/// <summary>
/// Bounded store that never places the active forming bar into completed analytics.
/// </summary>
public sealed class CompletedFormingBarStore
{
    private readonly int _capacity;
    private readonly int _minimumBarsForHealthy;
    private readonly int _periodMinutes;
    private readonly BarsTimestampConvention _convention;
    private readonly List<OhlcvBar> _completed = new();

    public CompletedFormingBarStore(
        int periodMinutes,
        int capacity = 5000,
        int minimumBarsForHealthy = 20,
        BarsTimestampConvention convention = BarsTimestampConvention.CloseTime)
    {
        _periodMinutes = Math.Max(1, periodMinutes);
        _capacity = Math.Max(100, capacity);
        _minimumBarsForHealthy = Math.Max(2, minimumBarsForHealthy);
        _convention = convention;
    }

    public IReadOnlyList<OhlcvBar> CompletedBars => _completed;
    public OhlcvBar? CurrentFormingBar { get; private set; }
    public SeriesHealth Health { get; private set; } = SeriesHealth.Loading;
    public string? LastError { get; private set; }
    public string? LastGapWarning { get; private set; }
    public int GapCount { get; private set; }
    public bool BootstrapCompleted { get; private set; }
    public DateTimeOffset? FirstCompletedBarUtc => _completed.Count == 0 ? null : _completed[0].EndUtc;
    public DateTimeOffset? LatestCompletedBarUtc => _completed.Count == 0 ? null : _completed[^1].EndUtc;
    public DateTimeOffset? CurrentFormingStartUtc => CurrentFormingBar?.StartUtc;
    public DateTimeOffset? CurrentFormingEndUtc => CurrentFormingBar?.EndUtc;
    public DateTimeOffset? LatestRealtimeUpdateUtc { get; private set; }
    public int BarsLoaded => _completed.Count;
    public int MinimumBarsRequired => _minimumBarsForHealthy;

    public void NoteRealtimeUpdate(DateTimeOffset utc) => LatestRealtimeUpdateUtc = utc.ToUniversalTime();

    /// <summary>
    /// Ingest a bar from a source timestamp (NT GetTime or open time depending on convention).
    /// Only appends to completed when EndUtc &lt;= effectiveMarketTimeUtc.
    /// </summary>
    public bool IngestFromSource(
        DateTimeOffset sourceUtc,
        decimal open,
        decimal high,
        decimal low,
        decimal close,
        long volume,
        DateTimeOffset effectiveMarketTimeUtc)
    {
        var period = TimeSpan.FromMinutes(_periodMinutes);
        var (start, end) = BarIntervalSemantics.IntervalFromSource(sourceUtc, period, _convention);
        var bar = new OhlcvBar
        {
            StartUtc = start,
            EndUtc = end,
            Open = open,
            High = high,
            Low = low,
            Close = close,
            Volume = volume,
            IsComplete = BarIntervalSemantics.IsCompleted(end, effectiveMarketTimeUtc)
        };
        return IngestNormalized(bar, effectiveMarketTimeUtc);
    }

    public bool IngestNormalized(OhlcvBar bar, DateTimeOffset effectiveMarketTimeUtc)
    {
        if (Health is SeriesHealth.Error)
            return false;

        effectiveMarketTimeUtc = effectiveMarketTimeUtc.ToUniversalTime();
        LatestRealtimeUpdateUtc = effectiveMarketTimeUtc;

        var complete = BarIntervalSemantics.IsCompleted(bar.EndUtc, effectiveMarketTimeUtc);
        bar = new OhlcvBar
        {
            StartUtc = bar.StartUtc.ToUniversalTime(),
            EndUtc = bar.EndUtc.ToUniversalTime(),
            Open = bar.Open,
            High = bar.High,
            Low = bar.Low,
            Close = bar.Close,
            Volume = bar.Volume,
            IsComplete = complete
        };

        if (!complete)
        {
            if (CurrentFormingBar is not null && CurrentFormingBar.StartUtc == bar.StartUtc)
            {
                CurrentFormingBar = MergeForming(CurrentFormingBar, bar);
            }
            else
            {
                if (CurrentFormingBar is not null &&
                    BarIntervalSemantics.IsCompleted(CurrentFormingBar.EndUtc, effectiveMarketTimeUtc))
                {
                    TryAppendCompleted(FinalizeForming(CurrentFormingBar), effectiveMarketTimeUtc);
                }

                CurrentFormingBar = bar;
            }

            RefreshHealth();
            return false;
        }

        // Completed bar — clear forming if same interval.
        if (CurrentFormingBar is not null && CurrentFormingBar.StartUtc == bar.StartUtc)
            CurrentFormingBar = null;
        else if (CurrentFormingBar is not null &&
                 BarIntervalSemantics.IsCompleted(CurrentFormingBar.EndUtc, effectiveMarketTimeUtc) &&
                 CurrentFormingBar.EndUtc <= bar.StartUtc)
        {
            TryAppendCompleted(FinalizeForming(CurrentFormingBar), effectiveMarketTimeUtc);
            CurrentFormingBar = null;
        }

        return TryAppendCompleted(bar, effectiveMarketTimeUtc);
    }

    public bool TryFinalizeForming(DateTimeOffset effectiveMarketTimeUtc)
    {
        if (CurrentFormingBar is null)
            return false;
        if (!BarIntervalSemantics.IsCompleted(CurrentFormingBar.EndUtc, effectiveMarketTimeUtc))
            return false;

        var done = FinalizeForming(CurrentFormingBar);
        CurrentFormingBar = null;
        return TryAppendCompleted(done, effectiveMarketTimeUtc);
    }

    public void MarkBootstrapComplete()
    {
        BootstrapCompleted = true;
        RefreshHealth();
    }

    public void MarkLoading()
    {
        Health = SeriesHealth.Loading;
        BootstrapCompleted = false;
        LastError = null;
    }

    public void MarkError(string error)
    {
        Health = SeriesHealth.Error;
        LastError = error;
        BootstrapCompleted = true;
    }

    public void MarkMissing(string reason)
    {
        Health = SeriesHealth.Missing;
        LastError = reason;
        BootstrapCompleted = true;
    }

    public void Clear()
    {
        _completed.Clear();
        CurrentFormingBar = null;
        Health = SeriesHealth.Loading;
        LastError = null;
        LastGapWarning = null;
        GapCount = 0;
        BootstrapCompleted = false;
        LatestRealtimeUpdateUtc = null;
    }

    private bool TryAppendCompleted(OhlcvBar bar, DateTimeOffset effectiveMarketTimeUtc)
    {
        if (!bar.IsComplete)
            return false;
        if (bar.EndUtc > effectiveMarketTimeUtc.ToUniversalTime())
            return false;

        if (_completed.Count > 0)
        {
            var last = _completed[^1];
            if (bar.EndUtc == last.EndUtc)
                return false;
            if (bar.EndUtc < last.EndUtc)
            {
                Health = SeriesHealth.Error;
                LastError = "out-of-order bar rejected";
                return false;
            }

            if (bar.EndUtc - last.EndUtc > TimeSpan.FromMinutes(Math.Max(30, _periodMinutes * 3)))
            {
                GapCount++;
                LastGapWarning = "data gap detected between completed bars (session/weekend gap is normal)";
            }
        }

        _completed.Add(bar);
        while (_completed.Count > _capacity)
            _completed.RemoveAt(0);

        RefreshHealth();
        return true;
    }

    private static OhlcvBar MergeForming(OhlcvBar existing, OhlcvBar incoming) => new()
    {
        StartUtc = existing.StartUtc,
        EndUtc = existing.EndUtc,
        Open = existing.Open,
        High = Math.Max(existing.High, incoming.High),
        Low = Math.Min(existing.Low, incoming.Low),
        Close = incoming.Close,
        Volume = incoming.Volume,
        IsComplete = false
    };

    private static OhlcvBar FinalizeForming(OhlcvBar forming) => new()
    {
        StartUtc = forming.StartUtc,
        EndUtc = forming.EndUtc,
        Open = forming.Open,
        High = forming.High,
        Low = forming.Low,
        Close = forming.Close,
        Volume = forming.Volume,
        IsComplete = true
    };

    private void RefreshHealth()
    {
        if (Health is SeriesHealth.Error)
            return;
        if (!BootstrapCompleted)
        {
            Health = SeriesHealth.Loading;
            return;
        }

        if (_completed.Count == 0)
        {
            Health = SeriesHealth.Missing;
            LastError = "no completed bars available after historical request";
            return;
        }

        if (_completed.Count < _minimumBarsForHealthy)
        {
            Health = SeriesHealth.Loading;
            LastError = $"insufficient completed bars ({_completed.Count}/{_minimumBarsForHealthy})";
            return;
        }

        Health = SeriesHealth.Healthy;
        if (LastError?.StartsWith("insufficient completed bars", StringComparison.Ordinal) == true)
            LastError = null;
    }
}
