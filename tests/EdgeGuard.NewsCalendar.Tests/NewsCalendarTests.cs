using EdgeGuard.NewsCalendar;

namespace EdgeGuard.NewsCalendar.Tests;

public class NewsCalendarTests
{
    private const string Sample = """
timestamp_utc,title,impact,currency,source,source_url,notes
2026-07-13T12:30:00Z,Demo CPI,High,USD,example,https://example.test,sample only
2026-07-13T18:00:00Z,Demo Speech,Medium,USD,example,https://example.test,sample only
""";

    [Fact]
    public void Missing_calendar_is_unavailable_not_clear()
    {
        var result = EconomicCalendar.Evaluate([], DateTimeOffset.UtcNow, new NewsProtectionSettings());
        Assert.Equal(Analytics.NewsProtectionStatus.Unavailable, result.Status);
        Assert.Contains("no current calendar", result.Explanation, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Stale_calendar_detected()
    {
        var imported = DateTimeOffset.UtcNow.AddDays(-30);
        var events = EconomicCalendar.ParseCsv(Sample, imported);
        var result = EconomicCalendar.Evaluate(events, DateTimeOffset.UtcNow, new NewsProtectionSettings
        {
            FreshnessThreshold = TimeSpan.FromDays(7)
        });
        Assert.Equal(Analytics.NewsProtectionStatus.Stale, result.Status);
    }

    [Fact]
    public void Nearby_high_impact_event_blocks()
    {
        var now = DateTimeOffset.Parse("2026-07-13T12:25:00Z");
        var events = EconomicCalendar.ParseCsv(Sample, now);
        var result = EconomicCalendar.Evaluate(events, now, new NewsProtectionSettings
        {
            PreEventBlackoutMinutes = 15,
            PostEventBlackoutMinutes = 15
        });
        Assert.Equal(Analytics.NewsProtectionStatus.Blocked, result.Status);
    }

    [Fact]
    public void Fresh_calendar_without_nearby_event_is_clear()
    {
        var now = DateTimeOffset.Parse("2026-07-12T12:00:00Z");
        var events = EconomicCalendar.ParseCsv(Sample, now);
        var result = EconomicCalendar.Evaluate(events, now, new NewsProtectionSettings());
        Assert.Equal(Analytics.NewsProtectionStatus.Clear, result.Status);
    }
}
