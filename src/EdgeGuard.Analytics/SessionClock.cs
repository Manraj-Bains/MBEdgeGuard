namespace EdgeGuard.Analytics;

/// <summary>
/// Session clock using an explicit IANA-style timezone id.
/// Default market-analysis timezone: America/New_York.
/// Does not use the host machine local timezone for market calculations.
/// </summary>
public sealed class SessionClock
{
    public string TimeZoneId { get; }
    public TimeSpan RegularOpen { get; }
    public TimeSpan RegularClose { get; }
    public TimeSpan PremarketOpen { get; }
    public TimeSpan OvernightStart { get; }
    public TimeSpan LunchStart { get; }
    public TimeSpan LunchEnd { get; }
    public int OpeningRangeMinutes { get; }

    public SessionClock(
        string timeZoneId = "America/New_York",
        TimeSpan? regularOpen = null,
        TimeSpan? regularClose = null,
        TimeSpan? premarketOpen = null,
        TimeSpan? overnightStart = null,
        TimeSpan? lunchStart = null,
        TimeSpan? lunchEnd = null,
        int openingRangeMinutes = 30)
    {
        TimeZoneId = timeZoneId;
        RegularOpen = regularOpen ?? new TimeSpan(9, 30, 0);
        RegularClose = regularClose ?? new TimeSpan(16, 0, 0);
        PremarketOpen = premarketOpen ?? new TimeSpan(4, 0, 0);
        OvernightStart = overnightStart ?? new TimeSpan(18, 0, 0);
        LunchStart = lunchStart ?? new TimeSpan(12, 0, 0);
        LunchEnd = lunchEnd ?? new TimeSpan(13, 0, 0);
        OpeningRangeMinutes = Math.Clamp(openingRangeMinutes, 1, 240);
    }

    public DateTimeOffset ToMarketLocal(DateTimeOffset utc)
    {
        try
        {
            var tz = ResolveTimeZone();
            var local = TimeZoneInfo.ConvertTime(utc, tz);
            return local;
        }
        catch
        {
            // Fallback keeps calculations deterministic when TZ DB lacks the id.
            return utc.ToOffset(TimeSpan.FromHours(-5));
        }
    }

    public SessionSegment Classify(DateTimeOffset utc)
    {
        var local = ToMarketLocal(utc);
        var t = local.TimeOfDay;

        if (t >= RegularOpen && t < RegularClose)
        {
            if (t >= LunchStart && t < LunchEnd)
                return SessionSegment.Lunch;
            return SessionSegment.Regular;
        }

        if (t >= PremarketOpen && t < RegularOpen)
            return SessionSegment.Premarket;

        if (t >= RegularClose && t < OvernightStart)
            return SessionSegment.AfterHours;

        if (t >= OvernightStart || t < PremarketOpen)
            return SessionSegment.Overnight;

        return SessionSegment.Closed;
    }

    public DateTimeOffset SessionDateKey(DateTimeOffset utc)
    {
        var local = ToMarketLocal(utc);
        // RTH session date: before overnight start belongs to calendar day; after 18:00 belongs to next session date.
        var date = local.Date;
        if (local.TimeOfDay >= OvernightStart)
            date = date.AddDays(1);
        return new DateTimeOffset(date, local.Offset);
    }

    public bool IsNewSession(DateTimeOffset previousUtc, DateTimeOffset currentUtc) =>
        SessionDateKey(previousUtc) != SessionDateKey(currentUtc);

    private TimeZoneInfo ResolveTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            // Windows may use different ids; try common Eastern mapping.
            if (TimeZoneId is "America/New_York" or "US/Eastern")
                return TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
            throw;
        }
    }
}
