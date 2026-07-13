using EdgeGuard.Analytics;
using EdgeGuard.NewsCalendar;

namespace EdgeGuard.Research;

public sealed class CandidateSetupConfig
{
    public decimal MinTrendEfficiency15m { get; init; } = 0.55m;
    public decimal PullbackMaxDistanceToVwapAtr { get; init; } = 0.75m;
    public decimal MinConfirmationEfficiency5m { get; init; } = 0.40m;
    public bool RequireConfirmationAgreement { get; init; } = true;
    public bool ExcludeLunch { get; init; } = true;
    public decimal TargetR { get; init; } = 1.5m;
    public decimal MaxStopAtrMultiple { get; init; } = 1.25m;
    public decimal AssumedSlippageTicks { get; init; } = 1m;
    public decimal AssumedCommissionPerSide { get; init; } = 2.50m;
}

public sealed class CandidateEvaluation
{
    public bool IsCandidate { get; init; }
    public string Direction { get; init; } = "none";
    public List<string> ConditionsPassed { get; init; } = [];
    public List<string> ConditionsFailed { get; init; } = [];
    public List<string> UnavailableConditions { get; init; } = [];
    public List<string> Blockers { get; init; } = [];
    public decimal? CandidateEntry { get; init; }
    public decimal? Invalidation { get; init; }
    public decimal? Target { get; init; }
    public decimal? StopDistancePoints { get; init; }
    public decimal? TheoreticalRiskPoints { get; init; }
    public string Headline { get; init; } = "NO CANDIDATE";
    public string Explanation { get; init; } = string.Empty;
}

public static class TrendContinuationPullbackEngine
{
    public static CandidateEvaluation Evaluate(
        MarketDirectionObservation direction15m,
        decimal? efficiency15m,
        decimal? last,
        decimal? vwap,
        decimal? atr5m,
        MarketDirectionObservation confirmationDirection,
        ConfirmationAgreement confirmationAgreement,
        SessionSegment session,
        NewsProtectionStatus news,
        CandidateSetupConfig config)
    {
        var passed = new List<string>();
        var failed = new List<string>();
        var unavailable = new List<string>();
        var blockers = new List<string>();

        if (news is NewsProtectionStatus.Unavailable or NewsProtectionStatus.Stale or NewsProtectionStatus.Blocked)
            blockers.Add($"News protection: {news}");

        if (config.ExcludeLunch && session == SessionSegment.Lunch)
            blockers.Add("Lunch session excluded");

        if (efficiency15m is null)
            unavailable.Add("15m trend efficiency");
        else if (efficiency15m >= config.MinTrendEfficiency15m)
            passed.Add("15m trend efficiency");
        else
            failed.Add("15m trend efficiency");

        if (direction15m is MarketDirectionObservation.Unavailable)
            unavailable.Add("15m direction");
        else if (direction15m is MarketDirectionObservation.Upward or MarketDirectionObservation.Downward)
            passed.Add("15m direction");
        else
            failed.Add("15m direction");

        if (last is null || vwap is null || atr5m is null || atr5m <= 0)
        {
            unavailable.Add("pullback reference (last/vwap/atr)");
        }
        else
        {
            var distanceAtr = Math.Abs(last.Value - vwap.Value) / atr5m.Value;
            if (distanceAtr <= config.PullbackMaxDistanceToVwapAtr)
                passed.Add("controlled pullback toward VWAP");
            else
                failed.Add("controlled pullback toward VWAP");
        }

        if (config.RequireConfirmationAgreement)
        {
            if (confirmationAgreement == ConfirmationAgreement.Unavailable)
                unavailable.Add("confirmation agreement");
            else if (confirmationAgreement == ConfirmationAgreement.Agrees)
                passed.Add("confirmation agreement");
            else
                failed.Add("confirmation agreement");
        }

        var isCandidate = blockers.Count == 0 && failed.Count == 0 && unavailable.Count == 0
            && (direction15m is MarketDirectionObservation.Upward or MarketDirectionObservation.Downward);

        decimal? invalidation = null;
        decimal? target = null;
        decimal? stop = null;
        if (isCandidate && last is not null && atr5m is not null)
        {
            stop = atr5m.Value * config.MaxStopAtrMultiple;
            if (direction15m == MarketDirectionObservation.Upward)
            {
                invalidation = last - stop;
                target = last + (stop.Value * config.TargetR);
            }
            else
            {
                invalidation = last + stop;
                target = last - (stop.Value * config.TargetR);
            }
        }

        return new CandidateEvaluation
        {
            IsCandidate = isCandidate,
            Direction = direction15m.ToString().ToLowerInvariant(),
            ConditionsPassed = passed,
            ConditionsFailed = failed,
            UnavailableConditions = unavailable,
            Blockers = blockers,
            CandidateEntry = isCandidate ? last : null,
            Invalidation = invalidation,
            Target = target,
            StopDistancePoints = stop,
            TheoreticalRiskPoints = stop,
            Headline = isCandidate ? "CANDIDATE SETUP OBSERVED" : "NO CANDIDATE",
            Explanation = isCandidate
                ? "This setup is being recorded for research. Live trade guidance is not enabled."
                : "Candidate conditions are incomplete, failed, or blocked."
        };
    }
}
