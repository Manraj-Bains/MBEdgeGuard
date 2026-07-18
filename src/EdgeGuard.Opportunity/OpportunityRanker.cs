namespace EdgeGuard.Opportunity;

public static class OpportunityRanker
{
    private static readonly Dictionary<OpportunityStatus, int> StatusRank =
        new()
        {
            [OpportunityStatus.ReadyCandidate] = 0,
            [OpportunityStatus.TriggerPending] = 1,
            [OpportunityStatus.Building] = 2,
            [OpportunityStatus.Watching] = 3,
            [OpportunityStatus.Rejected] = 4,
            [OpportunityStatus.Blocked] = 5
        };

    /// <summary>
    /// Research-first tier — raw score never outranks research eligibility.
    /// Lower is better.
    /// </summary>
    public static int ResearchTier(ResearchLabel label, OpportunityStatus status)
    {
        var ready = status == OpportunityStatus.ReadyCandidate;
        var pending = status == OpportunityStatus.TriggerPending;
        var building = status == OpportunityStatus.Building;

        return (label, ready, pending, building) switch
        {
            (ResearchLabel.Validated or ResearchLabel.ValidatedCandidate, true, _, _) => 0,
            (ResearchLabel.ResearchSupportedCandidate, true, _, _) => 1,
            (ResearchLabel.PreliminaryResearchCandidate or ResearchLabel.ResearchEligible, true, _, _) => 2,
            (ResearchLabel.Validated or ResearchLabel.ValidatedCandidate, _, true, _) => 3,
            (ResearchLabel.ResearchSupportedCandidate, _, true, _) => 4,
            (ResearchLabel.PreliminaryResearchCandidate or ResearchLabel.ResearchEligible, _, true, _) => 5,
            (ResearchLabel.ResearchSupportedCandidate or ResearchLabel.Validated or ResearchLabel.ValidatedCandidate, _, _, true) => 6,
            (ResearchLabel.ObservedPattern or ResearchLabel.UnvalidatedCandidate or ResearchLabel.UnvalidatedResearchCandidate, _, _, _) => 7,
            (ResearchLabel.ResearchRejected, _, _, _) => 8,
            (ResearchLabel.ResearchBlocked, _, _, _) => 9,
            _ => 7
        };
    }

    public static OpportunityCandidate? SelectBest(
        IReadOnlyList<OpportunityCandidate> candidates,
        OpportunityEngineConfig config,
        string? previousBestId,
        int? previousBestScore,
        OpportunityStatus? previousBestStatus)
    {
        // Hard pool: tradeable-rank eligible only. Scanner still sees all.
        var pool = candidates
            .Where(c => c.Eligibility?.IsTradeableRankEligible == true)
            .ToList();

        return SelectFromPool(pool, config, previousBestId, previousBestScore, previousBestStatus);
    }

    /// <summary>
    /// Today's Best Opportunity — Research-Supported / Validated only.
    /// Preliminary and negative research profiles remain observable but are never promoted here.
    /// </summary>
    public static OpportunityCandidate? SelectTodaysBest(
        IReadOnlyList<OpportunityCandidate> candidates,
        OpportunityEngineConfig config,
        string? previousBestId,
        int? previousBestScore,
        OpportunityStatus? previousBestStatus,
        TradingMode mode = TradingMode.OpportunityEngine,
        bool isHistoricalResearch = false)
    {
        var pool = candidates
            .Where(c => c.Eligibility?.IsTradeableRankEligible == true)
            .Where(c =>
                LiveDecisionComposer.IsResearchPromoted(c.ResearchLabel)
                || FrozenScalperPromotion.IsLivePromotable(c, mode, isHistoricalResearch))
            .Where(c => c.Status is not (OpportunityStatus.Rejected or OpportunityStatus.Blocked))
            .ToList();

        return SelectFromPool(pool, config, previousBestId, previousBestScore, previousBestStatus);
    }

    private static OpportunityCandidate? SelectFromPool(
        List<OpportunityCandidate> pool,
        OpportunityEngineConfig config,
        string? previousBestId,
        int? previousBestScore,
        OpportunityStatus? previousBestStatus)
    {
        if (pool.Count == 0)
            return null;

        var ordered = pool
            .OrderBy(c => ResearchTier(c.ResearchLabel, c.Status))
            .ThenBy(c => StatusRank.GetValueOrDefault(c.Status, 99))
            .ThenByDescending(c => ConservativeNetExpectancy(c))
            .ThenByDescending(c => c.Score.Total)
            .ThenBy(c => c.DataFreshness == "fresh" ? 0 : 1)
            .ThenByDescending(c => c.Risk.RewardToRiskT1 ?? 0m)
            .ThenBy(c => c.MissingConditions.Count)
            .ThenBy(c => c.DistanceFromPricePoints ?? decimal.MaxValue)
            .ThenByDescending(c => c.SetupStartUtc)
            .ToList();

        var top = ordered[0];

        if (!string.IsNullOrEmpty(previousBestId)
            && previousBestStatus is not (OpportunityStatus.Rejected or OpportunityStatus.Blocked)
            && previousBestStatus is not null)
        {
            var prev = pool.FirstOrDefault(c => c.Id == previousBestId);
            if (prev is not null
                && prev.Status is not (OpportunityStatus.Rejected or OpportunityStatus.Blocked)
                && ResearchTier(prev.ResearchLabel, prev.Status) <= ResearchTier(top.ResearchLabel, top.Status)
                && StatusRank.GetValueOrDefault(prev.Status, 99) <= StatusRank.GetValueOrDefault(top.Status, 99))
            {
                var margin = config.HysteresisScoreMargin;
                if (top.Id != prev.Id
                    && ResearchTier(top.ResearchLabel, top.Status) == ResearchTier(prev.ResearchLabel, prev.Status)
                    && StatusRank.GetValueOrDefault(top.Status, 99) == StatusRank.GetValueOrDefault(prev.Status, 99)
                    && top.Score.Total < prev.Score.Total + margin)
                {
                    return prev;
                }
            }
        }

        _ = previousBestScore;
        return top;
    }

    public static OpportunityCandidate? SelectClosestIneligible(IReadOnlyList<OpportunityCandidate> candidates)
    {
        return candidates
            .Where(c => c.Eligibility?.IsTradeableRankEligible != true)
            .Where(c => c.Status is not OpportunityStatus.Blocked)
            .OrderByDescending(c => c.Score.Total)
            .ThenBy(c => c.RejectionReasons.Count)
            .FirstOrDefault();
    }

    private static double ConservativeNetExpectancy(OpportunityCandidate c)
    {
        // Optional diagnostic attachment may exist later; default 0.
        return 0;
    }
}
