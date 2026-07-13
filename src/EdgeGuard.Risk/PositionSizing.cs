namespace EdgeGuard.Risk;

public sealed class RiskProfile
{
    public string ProfileName { get; init; } = string.Empty;
    public string AccountNameMapping { get; init; } = string.Empty;
    public decimal? AccountStartingReference { get; init; }
    public decimal? FailureThreshold { get; init; }
    public decimal? DailyLossLimit { get; init; }
    public decimal? MaximumUserRiskPerTrade { get; init; }
    public int? MaximumContracts { get; init; }
    public int? DailyTradeLimit { get; init; }
    public int? ConsecutiveLossLockout { get; init; }
    public int? CooldownMinutes { get; init; }
    public List<string> PermittedInstruments { get; init; } = [];
    public string UserNotes { get; init; } = string.Empty;
    public string RuleSource { get; init; } = string.Empty;
    public DateTimeOffset? ReviewedDateUtc { get; init; }
}

public sealed class RiskAssessment
{
    public bool CanSuggestQuantity { get; init; }
    public int? SuggestedQuantity { get; init; }
    public decimal? RemainingBuffer { get; init; }
    public decimal? MaximumPlannedDollarRisk { get; init; }
    public List<string> Blockers { get; init; } = [];
    public string Explanation { get; init; } = string.Empty;
}

public static class PositionSizingEngine
{
    public static RiskAssessment Evaluate(
        RiskProfile profile,
        string instrumentFullName,
        decimal? stopDistancePoints,
        decimal? pointValue,
        decimal? unrealizedOrDailyPnl,
        decimal? accountBalanceLike,
        int tradesToday,
        int consecutiveLosses,
        bool dataStale,
        DateTimeOffset? lastLossUtc,
        DateTimeOffset nowUtc)
    {
        var blockers = new List<string>();

        if (dataStale)
            blockers.Add("Data is stale.");
        if (stopDistancePoints is null or <= 0)
            blockers.Add("Stop distance is unavailable.");
        if (pointValue is null or <= 0)
            blockers.Add("Point value is unavailable.");
        if (profile.MaximumUserRiskPerTrade is null or <= 0)
            blockers.Add("Account profile maximum risk per trade is incomplete.");
        if (profile.PermittedInstruments.Count > 0 &&
            !profile.PermittedInstruments.Any(p => string.Equals(p, instrumentFullName, StringComparison.OrdinalIgnoreCase)))
            blockers.Add("Selected instrument does not match profile.");

        decimal? remainingBuffer = null;
        if (profile.FailureThreshold is not null && accountBalanceLike is not null)
            remainingBuffer = profile.FailureThreshold - accountBalanceLike;
        else if (profile.FailureThreshold is not null && profile.AccountStartingReference is not null && unrealizedOrDailyPnl is not null)
            remainingBuffer = profile.FailureThreshold - (profile.AccountStartingReference.Value + unrealizedOrDailyPnl.Value);
        // Unavailable values stay null — never treat as zero.

        if (profile.DailyLossLimit is not null)
        {
            if (unrealizedOrDailyPnl is null)
                blockers.Add("Required daily P&L value is unavailable.");
            else if (unrealizedOrDailyPnl <= -Math.Abs(profile.DailyLossLimit.Value))
                blockers.Add("Daily loss lockout is active.");
        }

        if (profile.DailyTradeLimit is not null && tradesToday >= profile.DailyTradeLimit)
            blockers.Add("Daily trade limit lockout is active.");

        if (profile.ConsecutiveLossLockout is not null && consecutiveLosses >= profile.ConsecutiveLossLockout)
            blockers.Add("Consecutive-loss lockout is active.");

        if (profile.CooldownMinutes is not null && lastLossUtc is not null)
        {
            if (nowUtc - lastLossUtc < TimeSpan.FromMinutes(profile.CooldownMinutes.Value))
                blockers.Add("Cooldown period is active.");
        }

        if (blockers.Count > 0)
        {
            return new RiskAssessment
            {
                CanSuggestQuantity = false,
                SuggestedQuantity = null,
                RemainingBuffer = remainingBuffer,
                MaximumPlannedDollarRisk = profile.MaximumUserRiskPerTrade,
                Blockers = blockers,
                Explanation = "Suggested quantity is unavailable until blockers clear."
            };
        }

        var riskBudget = profile.MaximumUserRiskPerTrade!.Value;
        var perContractRisk = stopDistancePoints!.Value * pointValue!.Value;
        if (perContractRisk <= 0)
        {
            return new RiskAssessment
            {
                CanSuggestQuantity = false,
                Blockers = ["Per-contract risk is invalid."],
                RemainingBuffer = remainingBuffer,
                MaximumPlannedDollarRisk = riskBudget,
                Explanation = "Suggested quantity is unavailable."
            };
        }

        var rawQty = (int)Math.Floor(riskBudget / perContractRisk);
        if (profile.MaximumContracts is not null)
            rawQty = Math.Min(rawQty, profile.MaximumContracts.Value);

        if (rawQty < 1)
        {
            return new RiskAssessment
            {
                CanSuggestQuantity = false,
                SuggestedQuantity = null,
                RemainingBuffer = remainingBuffer,
                MaximumPlannedDollarRisk = riskBudget,
                Blockers = ["Quantity would be below one."],
                Explanation = "Suggested quantity is guidance only and must never create an order."
            };
        }

        return new RiskAssessment
        {
            CanSuggestQuantity = true,
            SuggestedQuantity = rawQty,
            RemainingBuffer = remainingBuffer,
            MaximumPlannedDollarRisk = riskBudget,
            Explanation = "Suggested quantity is guidance only and must never create an order."
        };
    }
}
