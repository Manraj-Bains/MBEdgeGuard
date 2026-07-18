namespace EdgeGuard.Opportunity;

/// <summary>Futures point values — do not confuse with tick size (0.25).</summary>
public static class FuturesPointValues
{
    public const decimal MnqDollarsPerPoint = 2m;
    public const decimal NqDollarsPerPoint = 20m;
    public const decimal TickSizePoints = 0.25m;

    public static decimal DollarsPerPoint(string? instrumentFamilyOrFullName)
    {
        var s = instrumentFamilyOrFullName ?? string.Empty;
        if (s.Contains("MNQ", StringComparison.OrdinalIgnoreCase) ||
            s.Contains("Micro", StringComparison.OrdinalIgnoreCase))
            return MnqDollarsPerPoint;
        if (s.Contains("NQ", StringComparison.OrdinalIgnoreCase))
            return NqDollarsPerPoint;
        return 0m;
    }

    public static decimal TicksToPoints(int ticks) => ticks * TickSizePoints;

    public static decimal DollarRisk(decimal riskPoints, decimal pointValue, int contracts) =>
        riskPoints * pointValue * contracts;
}

public static class FuturesRiskCalculator
{
    public static OpportunityRisk Calculate(
        OpportunityDirection direction,
        OpportunityLevels levels,
        OpportunityEngineConfig config,
        string? instrumentFullName)
    {
        var risk = new OpportunityRisk();
        var notes = new List<string>
        {
            "Daily goal does not force a trade."
        };

        if (config.DailyGoalInformational is > 0)
            notes.Add($"Informational daily goal: ${config.DailyGoalInformational:0.##}");

        if (levels.TriggerPrice is null || levels.StopReference is null ||
            levels.Target1 is null || levels.EntryZoneLow is null || levels.EntryZoneHigh is null)
        {
            risk.Notes = notes;
            risk.ContractSizingNote = "Levels incomplete — risk not calculated.";
            return risk;
        }

        var entryMid = (levels.EntryZoneLow.Value + levels.EntryZoneHigh.Value) / 2m;
        var riskPoints = Math.Abs(entryMid - levels.StopReference.Value);
        var slip = FuturesPointValues.TicksToPoints(config.SlippageTicks);
        riskPoints += slip;

        if (config.MaxRiskPoints is > 0 || config.MaxRiskPointsMnq is > 0 || config.MaxRiskPointsNq is > 0)
        {
            var maxRisk = OpportunityEligibility.ResolveMaxRiskPoints(config, instrumentFullName);
            if (riskPoints > maxRisk)
                notes.Add($"Risk {riskPoints:0.##} points exceeds max risk points {maxRisk:0.##}.");
        }

        var reward1 = Math.Abs(levels.Target1.Value - entryMid);
        var reward2 = levels.Target2 is null ? (decimal?)null : Math.Abs(levels.Target2.Value - entryMid);
        if (direction == OpportunityDirection.Long && levels.StopReference >= entryMid)
            notes.Add("Long stop is not below entry.");
        if (direction == OpportunityDirection.Short && levels.StopReference <= entryMid)
            notes.Add("Short stop is not above entry.");

        risk.RiskPoints = decimal.Round(riskPoints, 2);
        risk.RewardPointsT1 = decimal.Round(reward1, 2);
        risk.RewardPointsT2 = reward2 is null ? null : decimal.Round(reward2.Value, 2);
        risk.RewardToRiskT1 = riskPoints <= 0 ? null : decimal.Round(reward1 / riskPoints, 2);
        risk.RewardToRiskT2 = riskPoints <= 0 || reward2 is null
            ? null
            : decimal.Round(reward2.Value / riskPoints, 2);
        risk.RiskPerMnq = decimal.Round(FuturesPointValues.DollarRisk(riskPoints, FuturesPointValues.MnqDollarsPerPoint, 1), 2);
        risk.RiskPerNq = decimal.Round(FuturesPointValues.DollarRisk(riskPoints, FuturesPointValues.NqDollarsPerPoint, 1), 2);

        if (risk.RewardToRiskT1 is null || risk.RewardToRiskT1 < config.MinRewardToRisk)
            notes.Add($"Reward-to-risk below minimum {config.MinRewardToRisk:0.##}.");

        var overMax = config.MaxRiskPoints is > 0
            && riskPoints > OpportunityEligibility.ResolveMaxRiskPoints(config, instrumentFullName);
        if (overMax)
        {
            risk.Notes = notes;
            risk.ContractSizingNote = "Risk points exceed configured maximum.";
            return risk;
        }
        if (config.RiskBudgetDollars is null or <= 0)
        {
            risk.ContractSizingNote =
                "No automatic recommended size unless user sets a dollar risk budget.";
        }
        else if (riskPoints <= 0)
        {
            risk.ContractSizingNote = "Invalid risk distance.";
        }
        else
        {
            var budget = config.RiskBudgetDollars.Value;
            var mnqPer = FuturesPointValues.DollarRisk(riskPoints, FuturesPointValues.MnqDollarsPerPoint, 1);
            var nqPer = FuturesPointValues.DollarRisk(riskPoints, FuturesPointValues.NqDollarsPerPoint, 1);
            var mnqQty = Math.Min(config.MaxContracts, (int)Math.Floor(budget / mnqPer));
            var nqQty = Math.Min(config.MaxContracts, (int)Math.Floor(budget / nqPer));
            risk.SuggestedMnqContracts = mnqQty >= 1 ? mnqQty : null;
            risk.SuggestedNqContracts = nqQty >= 1 ? nqQty : null;
            if (nqQty < 1)
                notes.Add("NQ exceeds configured risk budget");
            if (mnqQty < 1)
                notes.Add("MNQ exceeds configured risk budget");
            risk.ContractSizingNote =
                "Suggested contracts are guidance only and must never create an order.";
        }

        if (config.CommissionRoundTrip > 0)
            notes.Add($"Commission estimate ${config.CommissionRoundTrip:0.00}/round-trip (not in R:R).");

        risk.Notes = notes;
        return risk;
    }
}
