using EdgeGuard.Analytics;

namespace EdgeGuard.Opportunity.FrozenLiveDebug;

/// <summary>
/// Align MES completed 1m bars to MNQ the same way research MesAligner does:
/// never treat a future MES bar as "stale age", and never use MES EndUtc &gt; MNQ EndUtc
/// as confirmation for that MNQ minute.
/// </summary>
public static class FrozenMesAlignment
{
    public sealed class Result
    {
        public DateTimeOffset? MesEndUtc { get; init; }
        public string? Health { get; init; }
        public string CoverageState { get; init; } = FrozenLiveDebugConstants.MesState.MissingMes;
        /// <summary>Seconds MNQ is ahead of MES when MES &lt;= MNQ; null when MES is in the future or missing.</summary>
        public int? AgeSeconds { get; init; }
        public bool ExactMinute { get; init; }
        public bool PriorMinute { get; init; }
        /// <summary>True when MES EndUtc is strictly after MNQ EndUtc (usually MNQ completed cursor lagging).</summary>
        public bool MesIsFutureRelativeToMnq { get; init; }
        /// <summary>Seconds MNQ LatestCompleted lags effective market time (when provided).</summary>
        public int? MnqLagBehindMarketSeconds { get; init; }
    }

    public static Result Resolve(
        DateTimeOffset? mnqBarUtc,
        DateTimeOffset? mesBarUtc,
        string? mesHealth,
        DateTimeOffset? effectiveMarketTimeUtc = null)
    {
        int? mnqLag = null;
        if (mnqBarUtc is not null && effectiveMarketTimeUtc is not null)
        {
            var lag = (effectiveMarketTimeUtc.Value - mnqBarUtc.Value).TotalSeconds;
            if (lag > 0)
                mnqLag = (int)lag;
        }

        if (mesBarUtc is null)
        {
            return new Result
            {
                MesEndUtc = null,
                Health = mesHealth,
                CoverageState = string.Equals(mesHealth, "notConfigured", StringComparison.OrdinalIgnoreCase)
                    ? FrozenLiveDebugConstants.MesState.MissingMes
                    : FrozenLiveDebugConstants.MesState.ConfirmationAgreementOnly,
                AgeSeconds = null,
                ExactMinute = false,
                PriorMinute = false,
                MesIsFutureRelativeToMnq = false,
                MnqLagBehindMarketSeconds = mnqLag
            };
        }

        if (mnqBarUtc is null)
        {
            return new Result
            {
                MesEndUtc = mesBarUtc,
                Health = mesHealth,
                CoverageState = FrozenLiveDebugConstants.MesState.DegradedMesCoverage,
                AgeSeconds = null,
                ExactMinute = false,
                PriorMinute = false,
                MesIsFutureRelativeToMnq = false,
                MnqLagBehindMarketSeconds = mnqLag
            };
        }

        var deltaSec = (mnqBarUtc.Value - mesBarUtc.Value).TotalSeconds;
        var mesInFuture = mesBarUtc.Value > mnqBarUtc.Value;
        var exact = Math.Abs(deltaSec) <= 1;
        var prior = !exact && !mesInFuture
                    && deltaSec > 0
                    && deltaSec <= FrozenLiveDebugConstants.MesAlignToleranceSeconds;

        // Age is only defined when MES is at or before MNQ (MesAligner never uses future MES).
        int? age = mesInFuture ? null : (int)Math.Max(0, deltaSec);

        string state;
        if (mesInFuture || (mnqLag is > FrozenLiveDebugConstants.MnqCompletedLagStaleSeconds))
        {
            // MNQ completed cursor behind market/MES — not "MES stale".
            state = FrozenLiveDebugConstants.MesState.MnqCompletedBarLagging;
        }
        else if (age is > FrozenLiveDebugConstants.MesStaleAgeSeconds
                 || string.Equals(mesHealth, "stale", StringComparison.OrdinalIgnoreCase))
        {
            state = FrozenLiveDebugConstants.MesState.StaleMes;
        }
        else if (exact || prior)
        {
            state = FrozenLiveDebugConstants.MesState.Healthy;
        }
        else if (Math.Abs(deltaSec) > FrozenLiveDebugConstants.MesAlignToleranceSeconds)
        {
            state = FrozenLiveDebugConstants.MesState.MisalignedMes;
        }
        else
        {
            state = FrozenLiveDebugConstants.MesState.DegradedMesCoverage;
        }

        return new Result
        {
            MesEndUtc = mesBarUtc,
            Health = mesHealth,
            CoverageState = state,
            AgeSeconds = age,
            ExactMinute = exact,
            PriorMinute = prior,
            MesIsFutureRelativeToMnq = mesInFuture,
            MnqLagBehindMarketSeconds = mnqLag
        };
    }
}
