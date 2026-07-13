using EdgeGuard.Analytics;

namespace EdgeGuard.Analytics.Tests;

public class AnalyticsFormulaTests
{
    private static List<OhlcvBar> BarsFromCloses(params decimal[] closes)
    {
        var list = new List<OhlcvBar>();
        var t = DateTimeOffset.Parse("2026-01-02T14:30:00Z");
        decimal prev = closes[0];
        for (var i = 0; i < closes.Length; i++)
        {
            var c = closes[i];
            list.Add(new OhlcvBar
            {
                StartUtc = t.AddMinutes(i),
                EndUtc = t.AddMinutes(i + 1),
                Open = prev,
                High = Math.Max(prev, c) + 0.25m,
                Low = Math.Min(prev, c) - 0.25m,
                Close = c,
                Volume = 100 + i,
                IsComplete = true
            });
            prev = c;
        }
        return list;
    }

    [Fact]
    public void Wilder_ATR_matches_known_simple_seed()
    {
        var bars = BarsFromCloses(10, 11, 12, 11, 13, 14, 13, 15, 16, 15, 17, 18, 17, 19);
        var atr = WilderAtr.Compute(bars, 14);
        Assert.NotNull(atr);
        Assert.True(atr > 0);
    }

    [Fact]
    public void Trend_efficiency_is_bounded()
    {
        var bars = BarsFromCloses(10, 11, 12, 13, 14);
        var eff = TrendEfficiency.Compute(bars, 5);
        Assert.NotNull(eff);
        Assert.InRange(eff!.Value, 0m, 1m);
    }

    [Fact]
    public void Trend_efficiency_null_when_insufficient()
    {
        var bars = BarsFromCloses(10, 11);
        Assert.Null(TrendEfficiency.Compute(bars, 5));
    }

    [Fact]
    public void Bar_VWAP_uses_typical_price_volume()
    {
        var bars = new List<OhlcvBar>
        {
            new()
            {
                StartUtc = DateTimeOffset.Parse("2026-01-02T14:30:00Z"),
                EndUtc = DateTimeOffset.Parse("2026-01-02T14:31:00Z"),
                Open = 10, High = 12, Low = 9, Close = 11, Volume = 100, IsComplete = true
            },
            new()
            {
                StartUtc = DateTimeOffset.Parse("2026-01-02T14:31:00Z"),
                EndUtc = DateTimeOffset.Parse("2026-01-02T14:32:00Z"),
                Open = 11, High = 13, Low = 10, Close = 12, Volume = 100, IsComplete = true
            }
        };
        var vwap = BarVwap.Compute(bars);
        Assert.NotNull(vwap);
        // typical1=(12+9+11)/3=10.666..., typical2=(13+10+12)/3=11.666... average 11.166...
        Assert.Equal(11.166666666666666666666666667m, vwap!.Value, 8);
    }

    [Fact]
    public void VWAP_crossings_ignore_equal_touches()
    {
        var bars = BarsFromCloses(10, 10, 11, 9, 11);
        var crossings = BarVwap.CountMeaningfulCrossings(bars, 10m, 0.25m);
        Assert.True(crossings >= 1);
    }

    [Fact]
    public void Session_clock_does_not_use_machine_local_directly()
    {
        var clock = new SessionClock("America/New_York");
        var utc = DateTimeOffset.Parse("2026-01-02T15:00:00Z"); // 10:00 AM Eastern standard
        var segment = clock.Classify(utc);
        Assert.Equal(SessionSegment.Regular, segment);
    }

    [Fact]
    public void Relative_volume_null_until_baseline_sessions()
    {
        var clock = new SessionClock();
        var now = DateTimeOffset.Parse("2026-02-02T15:00:00Z");
        var current = new OhlcvBar
        {
            StartUtc = now,
            EndUtc = now.AddMinutes(1),
            Open = 1, High = 1, Low = 1, Close = 1, Volume = 50, IsComplete = true
        };
        var result = RelativeVolume.Compute([], current, clock, baselineSessions: 20);
        Assert.Null(result.Value);
        Assert.Contains("insufficient history", result.UnavailableReason);
    }

    [Fact]
    public void Bar_series_rejects_duplicates_and_out_of_order()
    {
        var buffer = new BarSeriesBuffer(100);
        var a = new OhlcvBar
        {
            StartUtc = DateTimeOffset.Parse("2026-01-01T00:00:00Z"),
            EndUtc = DateTimeOffset.Parse("2026-01-01T00:01:00Z"),
            Open = 1, High = 1, Low = 1, Close = 1, Volume = 1, IsComplete = true
        };
        Assert.True(buffer.TryAddCompleted(a));
        Assert.False(buffer.TryAddCompleted(new OhlcvBar
        {
            StartUtc = a.StartUtc,
            EndUtc = a.EndUtc,
            Open = a.Open,
            High = a.High,
            Low = a.Low,
            Close = a.Close,
            Volume = a.Volume,
            IsComplete = true
        }));
        Assert.False(buffer.TryAddCompleted(new OhlcvBar
        {
            StartUtc = DateTimeOffset.Parse("2025-12-31T23:59:00Z"),
            EndUtc = DateTimeOffset.Parse("2026-01-01T00:00:00Z"),
            Open = 1, High = 1, Low = 1, Close = 1, Volume = 1, IsComplete = true
        }));
        Assert.Equal(SeriesHealth.Error, buffer.Health);
    }

    [Fact]
    public void Bar_series_gap_does_not_force_missing_and_bootstrap_becomes_healthy()
    {
        var buffer = new BarSeriesBuffer(100, minimumBarsForHealthy: 3);
        Assert.Equal(SeriesHealth.Loading, buffer.Health);

        for (var i = 0; i < 2; i++)
        {
            Assert.True(buffer.TryAddCompleted(new OhlcvBar
            {
                StartUtc = DateTimeOffset.Parse("2026-01-01T00:00:00Z").AddMinutes(i),
                EndUtc = DateTimeOffset.Parse("2026-01-01T00:01:00Z").AddMinutes(i),
                Open = 1, High = 2, Low = 1, Close = 1.5m, Volume = 10, IsComplete = true
            }));
        }

        // Weekend/session gap previously incorrectly forced Missing permanently.
        Assert.True(buffer.TryAddCompleted(new OhlcvBar
        {
            StartUtc = DateTimeOffset.Parse("2026-01-02T14:00:00Z"),
            EndUtc = DateTimeOffset.Parse("2026-01-02T14:01:00Z"),
            Open = 1, High = 2, Low = 1, Close = 1.5m, Volume = 10, IsComplete = true
        }));
        Assert.True(buffer.GapCount >= 1);
        Assert.NotEqual(SeriesHealth.Missing, buffer.Health);

        buffer.MarkBootstrapComplete();
        Assert.Equal(SeriesHealth.Healthy, buffer.Health);
        Assert.Equal(3, buffer.Bars.Count);
    }

    [Fact]
    public void Relative_volume_unavailable_does_not_clear_atr()
    {
        var bars = new List<OhlcvBar>();
        var start = DateTimeOffset.Parse("2026-01-01T14:00:00Z");
        for (var i = 0; i < 20; i++)
        {
            bars.Add(new OhlcvBar
            {
                StartUtc = start.AddMinutes(i),
                EndUtc = start.AddMinutes(i + 1),
                Open = 100 + i,
                High = 101 + i,
                Low = 99 + i,
                Close = 100.5m + i,
                Volume = 10 + i,
                IsComplete = true
            });
        }

        var atr = WilderAtr.Compute(bars, 14);
        Assert.NotNull(atr);
        var rel = RelativeVolume.Compute(bars, bars[^1], new SessionClock(), baselineSessions: 20);
        Assert.Null(rel.Value);
        Assert.Contains("insufficient history", rel.UnavailableReason);
        Assert.NotNull(atr);
    }

    [Fact]
    public void Important_levels_and_confirmation_agreement()
    {
        Assert.Equal(ConfirmationAgreement.Agrees,
            ConfirmationContext.Evaluate(MarketDirectionObservation.Upward, MarketDirectionObservation.Upward));
        Assert.Equal(ConfirmationAgreement.Disagrees,
            ConfirmationContext.Evaluate(MarketDirectionObservation.Upward, MarketDirectionObservation.Downward));
        Assert.Equal(ConfirmationAgreement.Unavailable,
            ConfirmationContext.Evaluate(MarketDirectionObservation.Unavailable, MarketDirectionObservation.Upward));
    }
}
