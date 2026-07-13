using EdgeGuard.Analytics;

namespace EdgeGuard.Analytics.Tests;

/// <summary>
/// Fixture: effective market 2026-07-13T08:18:41Z.
/// Prior bug: CloseTime GetTime treated as OpenTime → latest completed showed 08:20 / 08:30.
/// </summary>
public class BarCompletionTests
{
    private static readonly DateTimeOffset Market = DateTimeOffset.Parse("2026-07-13T08:18:41Z");

    [Fact]
    public void Five_minute_bar_ending_0820_is_forming_at_081841()
    {
        var (start, end) = BarIntervalSemantics.IntervalFromSource(
            DateTimeOffset.Parse("2026-07-13T08:20:00Z"),
            TimeSpan.FromMinutes(5),
            BarsTimestampConvention.CloseTime);

        Assert.Equal(DateTimeOffset.Parse("2026-07-13T08:15:00Z"), start);
        Assert.Equal(DateTimeOffset.Parse("2026-07-13T08:20:00Z"), end);
        Assert.False(BarIntervalSemantics.IsCompleted(end, Market));
        Assert.True(BarIntervalSemantics.IsForming(start, end, Market));
    }

    [Fact]
    public void Fifteen_minute_bar_ending_0830_is_forming_at_081841()
    {
        var (start, end) = BarIntervalSemantics.IntervalFromSource(
            DateTimeOffset.Parse("2026-07-13T08:30:00Z"),
            TimeSpan.FromMinutes(15),
            BarsTimestampConvention.CloseTime);

        Assert.Equal(DateTimeOffset.Parse("2026-07-13T08:15:00Z"), start);
        Assert.Equal(DateTimeOffset.Parse("2026-07-13T08:30:00Z"), end);
        Assert.False(BarIntervalSemantics.IsCompleted(end, Market));
        Assert.True(BarIntervalSemantics.IsForming(start, end, Market));
    }

    [Fact]
    public void Latest_completed_5m_and_15m_are_0815_not_0820_or_0830()
    {
        var store5 = new CompletedFormingBarStore(5, capacity: 100, minimumBarsForHealthy: 2);
        var store15 = new CompletedFormingBarStore(15, capacity: 100, minimumBarsForHealthy: 2);

        // Prior completed closes (NT GetTime = end).
        store5.IngestFromSource(DateTimeOffset.Parse("2026-07-13T08:10:00Z"), 1, 2, 1, 1.5m, 10, Market);
        store5.IngestFromSource(DateTimeOffset.Parse("2026-07-13T08:15:00Z"), 1, 2, 1, 1.5m, 10, Market);
        // Forming 5m labeled 08:20 on chart.
        store5.IngestFromSource(DateTimeOffset.Parse("2026-07-13T08:20:00Z"), 1, 2, 1, 1.6m, 5, Market);

        store15.IngestFromSource(DateTimeOffset.Parse("2026-07-13T08:00:00Z"), 1, 2, 1, 1.5m, 10, Market);
        store15.IngestFromSource(DateTimeOffset.Parse("2026-07-13T08:15:00Z"), 1, 2, 1, 1.5m, 10, Market);
        store15.IngestFromSource(DateTimeOffset.Parse("2026-07-13T08:30:00Z"), 1, 2, 1, 1.6m, 5, Market);

        Assert.Equal(DateTimeOffset.Parse("2026-07-13T08:15:00Z"), store5.LatestCompletedBarUtc);
        Assert.Equal(DateTimeOffset.Parse("2026-07-13T08:20:00Z"), store5.CurrentFormingEndUtc);
        Assert.Equal(DateTimeOffset.Parse("2026-07-13T08:15:00Z"), store15.LatestCompletedBarUtc);
        Assert.Equal(DateTimeOffset.Parse("2026-07-13T08:30:00Z"), store15.CurrentFormingEndUtc);
        Assert.True(BarIntervalSemantics.LatestCompletedIsValid(store5.LatestCompletedBarUtc, Market));
        Assert.True(BarIntervalSemantics.LatestCompletedIsValid(store15.LatestCompletedBarUtc, Market));
    }

    [Fact]
    public void Same_timestamp_updates_only_update_forming_bar()
    {
        var store = new CompletedFormingBarStore(5, capacity: 100, minimumBarsForHealthy: 2);
        store.IngestFromSource(DateTimeOffset.Parse("2026-07-13T08:15:00Z"), 1, 2, 1, 1.5m, 10, Market);
        store.IngestFromSource(DateTimeOffset.Parse("2026-07-13T08:20:00Z"), 10, 11, 9, 10.5m, 1, Market);
        store.IngestFromSource(DateTimeOffset.Parse("2026-07-13T08:20:00Z"), 10, 12, 9, 11m, 3, Market);

        Assert.Equal(1, store.CompletedBars.Count);
        Assert.NotNull(store.CurrentFormingBar);
        Assert.Equal(12m, store.CurrentFormingBar!.High);
        Assert.Equal(11m, store.CurrentFormingBar.Close);
        Assert.Equal(3, store.CurrentFormingBar.Volume);
    }

    [Fact]
    public void New_timestamp_finalizes_prior_forming_exactly_once()
    {
        var store = new CompletedFormingBarStore(5, capacity: 100, minimumBarsForHealthy: 2);
        var t1 = DateTimeOffset.Parse("2026-07-13T08:18:41Z");
        store.IngestFromSource(DateTimeOffset.Parse("2026-07-13T08:15:00Z"), 1, 2, 1, 1.5m, 10, t1);
        store.IngestFromSource(DateTimeOffset.Parse("2026-07-13T08:20:00Z"), 10, 11, 9, 10.5m, 2, t1);
        Assert.Equal(1, store.CompletedBars.Count);

        var t2 = DateTimeOffset.Parse("2026-07-13T08:20:00Z");
        Assert.True(store.IngestFromSource(DateTimeOffset.Parse("2026-07-13T08:20:00Z"), 10, 12, 9, 11m, 4, t2));
        Assert.False(store.IngestFromSource(DateTimeOffset.Parse("2026-07-13T08:20:00Z"), 10, 12, 9, 11m, 4, t2));
        Assert.Equal(2, store.CompletedBars.Count);
        Assert.Equal(DateTimeOffset.Parse("2026-07-13T08:20:00Z"), store.LatestCompletedBarUtc);
    }

    [Fact]
    public void Historical_bootstrap_separates_final_active_bar_and_preserves_completed()
    {
        var store = new CompletedFormingBarStore(5, capacity: 500, minimumBarsForHealthy: 3);
        var market = Market;
        // Chart close labels: 08:05, 08:10, 08:15 completed; 08:20 still forming at 08:18:41.
        foreach (var end in new[]
                 {
                     DateTimeOffset.Parse("2026-07-13T08:05:00Z"),
                     DateTimeOffset.Parse("2026-07-13T08:10:00Z"),
                     DateTimeOffset.Parse("2026-07-13T08:15:00Z"),
                     DateTimeOffset.Parse("2026-07-13T08:20:00Z"),
                 })
        {
            store.IngestFromSource(end, 1, 2, 1, 1.5m, 10, market);
        }

        store.MarkBootstrapComplete();
        Assert.Equal(3, store.CompletedBars.Count);
        Assert.Equal(DateTimeOffset.Parse("2026-07-13T08:15:00Z"), store.LatestCompletedBarUtc);
        Assert.Equal(DateTimeOffset.Parse("2026-07-13T08:20:00Z"), store.CurrentFormingEndUtc);
        Assert.True(store.LatestCompletedBarUtc <= market);
    }

    [Fact]
    public void Duplicate_updates_do_not_duplicate_completed_bars()
    {
        var store = new CompletedFormingBarStore(1, capacity: 100, minimumBarsForHealthy: 2);
        var end = DateTimeOffset.Parse("2026-07-13T08:18:00Z");
        Assert.True(store.IngestFromSource(end, 1, 1, 1, 1, 1, Market));
        Assert.False(store.IngestFromSource(end, 1, 1, 1, 1, 1, Market));
        Assert.Equal(1, store.CompletedBars.Count);
    }

    [Fact]
    public void Out_of_order_completed_bar_is_rejected()
    {
        var store = new CompletedFormingBarStore(5, capacity: 100, minimumBarsForHealthy: 2);
        store.IngestFromSource(DateTimeOffset.Parse("2026-07-13T08:15:00Z"), 1, 2, 1, 1, 1, Market);
        Assert.False(store.IngestFromSource(DateTimeOffset.Parse("2026-07-13T08:10:00Z"), 1, 2, 1, 1, 1, Market));
        Assert.Equal(SeriesHealth.Error, store.Health);
    }

    [Fact]
    public void Latest_completed_cannot_exceed_effective_market_time()
    {
        var store = new CompletedFormingBarStore(5, capacity: 100, minimumBarsForHealthy: 1);
        // Attempt to force a "completed" bar ending in the future — must stay forming.
        store.IngestFromSource(DateTimeOffset.Parse("2026-07-13T08:20:00Z"), 1, 2, 1, 1, 1, Market);
        Assert.Empty(store.CompletedBars);
        Assert.NotNull(store.CurrentFormingBar);
        Assert.True(BarIntervalSemantics.LatestCompletedIsValid(store.LatestCompletedBarUtc, Market));
    }

    [Fact]
    public void Wrong_open_time_convention_reproduces_prior_bug_and_close_time_fixes_it()
    {
        // Prior bug path: treat GetTime=08:15 (actually close) as open → End=08:20.
        var (badStart, badEnd) = BarIntervalSemantics.IntervalFromSource(
            DateTimeOffset.Parse("2026-07-13T08:15:00Z"),
            TimeSpan.FromMinutes(5),
            BarsTimestampConvention.OpenTime);
        Assert.Equal(DateTimeOffset.Parse("2026-07-13T08:20:00Z"), badEnd);

        var (goodStart, goodEnd) = BarIntervalSemantics.IntervalFromSource(
            DateTimeOffset.Parse("2026-07-13T08:15:00Z"),
            TimeSpan.FromMinutes(5),
            BarsTimestampConvention.CloseTime);
        Assert.Equal(DateTimeOffset.Parse("2026-07-13T08:10:00Z"), goodStart);
        Assert.Equal(DateTimeOffset.Parse("2026-07-13T08:15:00Z"), goodEnd);
        Assert.True(BarIntervalSemantics.IsCompleted(goodEnd, Market));
    }

    [Fact]
    public void DateTime_Kind_normalization_converts_local_and_unspecified()
    {
        var utc = new DateTime(2026, 7, 13, 8, 15, 0, DateTimeKind.Utc);
        var local = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Local);
        var unspecified = new DateTime(2026, 7, 13, 8, 15, 0, DateTimeKind.Unspecified);

        Assert.Equal(TimeSpan.Zero, BarIntervalSemantics.NormalizeToUtc(utc).Offset);
        Assert.Equal(TimeSpan.Zero, BarIntervalSemantics.NormalizeToUtc(local).Offset);
        Assert.Equal(TimeSpan.Zero, BarIntervalSemantics.NormalizeToUtc(unspecified).Offset);
    }

    [Fact]
    public void Weekend_gap_does_not_wipe_completed_history()
    {
        var store = new CompletedFormingBarStore(5, capacity: 100, minimumBarsForHealthy: 2);
        var friday = DateTimeOffset.Parse("2026-07-10T20:00:00Z");
        var monday = DateTimeOffset.Parse("2026-07-13T08:15:00Z");
        var market = DateTimeOffset.Parse("2026-07-13T08:18:41Z");
        Assert.True(store.IngestFromSource(friday, 1, 2, 1, 1, 1, market));
        Assert.True(store.IngestFromSource(monday, 1, 2, 1, 1, 1, market));
        Assert.True(store.GapCount >= 1);
        Assert.Equal(2, store.CompletedBars.Count);
    }

    [Fact]
    public void Analytics_ignore_forming_bar_for_atr_direction_inputs()
    {
        var store = new CompletedFormingBarStore(5, capacity: 100, minimumBarsForHealthy: 2);
        for (var i = 0; i < 16; i++)
        {
            var end = DateTimeOffset.Parse("2026-07-13T07:00:00Z").AddMinutes(5 * (i + 1));
            store.IngestFromSource(end, 100 + i, 101 + i, 99 + i, 100.5m + i, 10, Market);
        }
        // Forming
        store.IngestFromSource(DateTimeOffset.Parse("2026-07-13T08:20:00Z"), 999, 1000, 998, 999.5m, 99, Market);

        Assert.All(store.CompletedBars, b => Assert.True(b.IsComplete));
        Assert.DoesNotContain(store.CompletedBars, b => b.Close == 999.5m);
        var atr = WilderAtr.Compute(store.CompletedBars.ToList(), 14);
        Assert.NotNull(atr);
    }
}
