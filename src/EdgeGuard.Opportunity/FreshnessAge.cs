namespace EdgeGuard.Opportunity;

public enum FreshnessAgeDiagnosis
{
    Ok,
    WithinClockSkewTolerance,
    InvalidFutureTimestamp,
    MissingAnchor
}

/// <summary>
/// Display freshness ages must never be negative.
/// Prefer update receipt vs effective market time; forming-bar end alone is not used as age anchor.
/// </summary>
public static class FreshnessAge
{
    public static double ComputeDisplayAgeMinutes(
        DateTimeOffset effectiveMarketTimeUtc,
        DateTimeOffset? lastUpdateOrReceiptUtc,
        DateTimeOffset? formingBarEndUtc,
        TimeSpan futureTolerance,
        out double rawDeltaMinutes,
        out FreshnessAgeDiagnosis diagnosis)
    {
        _ = formingBarEndUtc; // documented: not used as age anchor
        rawDeltaMinutes = 0;
        if (lastUpdateOrReceiptUtc is null)
        {
            diagnosis = FreshnessAgeDiagnosis.MissingAnchor;
            return 0;
        }

        var market = effectiveMarketTimeUtc.ToUniversalTime();
        var anchor = lastUpdateOrReceiptUtc.Value.ToUniversalTime();
        rawDeltaMinutes = (market - anchor).TotalMinutes;

        if (rawDeltaMinutes >= 0)
        {
            diagnosis = FreshnessAgeDiagnosis.Ok;
            return rawDeltaMinutes;
        }

        var skew = TimeSpan.FromMinutes(-rawDeltaMinutes);
        if (skew <= futureTolerance)
        {
            diagnosis = FreshnessAgeDiagnosis.WithinClockSkewTolerance;
            return 0;
        }

        diagnosis = FreshnessAgeDiagnosis.InvalidFutureTimestamp;
        return 0;
    }
}
