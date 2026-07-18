using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace EdgeGuard.Opportunity;

/// <summary>Editable thresholds — conservative defaults, not claimed as optimized.</summary>
public sealed class OpportunityEngineConfig
{
    public string Version { get; set; } = OpportunityVersions.EngineVersion;

    public Dictionary<string, bool> PatternEnabled { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        [nameof(OpportunityPatternId.TrendPullbackContinuation)] = true,
        [nameof(OpportunityPatternId.VwapReclaim)] = true,
        [nameof(OpportunityPatternId.VwapRejection)] = true,
        [nameof(OpportunityPatternId.RangeBreakoutRetest)] = true,
        [nameof(OpportunityPatternId.FailedBreakoutReversal)] = true,
        [nameof(OpportunityPatternId.CompressionExpansion)] = true
    };

    public decimal MinTrendEfficiency15m { get; set; } = 0.45m;
    public decimal PullbackRetraceFraction { get; set; } = 0.35m;
    public decimal MaxPullbackToVwapAtr { get; set; } = 0.85m;
    public decimal MinStopAtrMultiple { get; set; } = 0.35m;
    public decimal MaxStopAtrMultiple { get; set; } = 1.50m;
    public decimal Target1R { get; set; } = 1.0m;
    public decimal Target2R { get; set; } = 2.0m;
    public decimal MinRewardToRisk { get; set; } = 0.8m;
    public int TriggerBufferTicks { get; set; } = 1;
    public int StopBufferTicks { get; set; } = 2;
    public int SlippageTicks { get; set; } = 1;
    public decimal CommissionRoundTrip { get; set; } = 5.00m;
    public decimal? RiskBudgetDollars { get; set; }
    public int MaxContracts { get; set; } = 4;
    public decimal? MaxRiskPoints { get; set; } = 40m;
    /// <summary>Conservative MNQ starting default — not optimized.</summary>
    public decimal? MaxRiskPointsMnq { get; set; } = 20m;
    /// <summary>Conservative NQ starting default — not optimized.</summary>
    public decimal? MaxRiskPointsNq { get; set; } = 40m;
    public decimal MaxRiskAtrMultiple { get; set; } = 2.0m;
    public decimal MaxTriggerDistanceAtrMultiple { get; set; } = 3.0m;
    public int MaxLevelAgeBars { get; set; } = 30;
    public decimal MaxStructureWidthAtrMultiple { get; set; } = 3.0m;
    public int MinimumRuleAlignmentForRanking { get; set; } = 45;
    public int MinimumRequiredConditionsForRanking { get; set; } = 2;
    /// <summary>Tolerate exchange clock ahead of market effective time by this many minutes.</summary>
    public int FutureTimestampToleranceMinutes { get; set; } = 3;
    public decimal? DailyGoalInformational { get; set; }
    public int SetupExpiryBars { get; set; } = 12;
    public int HysteresisScoreMargin { get; set; } = 8;
    public int RangeLookbackBars { get; set; } = 20;
    public decimal CompressionAtrRatio { get; set; } = 0.65m;
    public decimal MaxBreakoutExtensionAtr { get; set; } = 1.75m;
    public decimal VwapApproachAtr { get; set; } = 0.40m;
    public int ResearchEligibleObservationCount { get; set; } = 25;
    public NewsPolicy NewsPolicy { get; set; } = NewsPolicy.Informational;
    public SameBarAmbiguityPolicy SameBarAmbiguity { get; set; } = SameBarAmbiguityPolicy.StopFirst;

    public int ScoreTrend { get; set; } = 20;
    public int ScoreLocation { get; set; } = 20;
    public int ScoreStructure { get; set; } = 20;
    public int ScoreConfirmation { get; set; } = 20;
    public int ScoreVolume { get; set; } = 10;
    public int ScoreMes { get; set; } = 10;

    public bool AlertsEnabled { get; set; } = true;
    public OpportunityStatus AlertMinimumStatus { get; set; } = OpportunityStatus.TriggerPending;
    public int AlertCooldownSeconds { get; set; } = 60;
    public bool AlertSound { get; set; } = false;

    public static OpportunityEngineConfig CreateDefaults() => new();

    /// <summary>
    /// Target1R must clear MinRewardToRisk after entry buffer + slippage inflate riskPoints.
    /// Equal/inverted values reject every ReadyCandidate — same defect class as Selective Scalper.
    /// </summary>
    public static OpportunityEngineConfig NormalizePostCostGeometry(OpportunityEngineConfig cfg)
    {
        var minPlacement = decimal.Round(cfg.MinRewardToRisk + 0.25m, 2, MidpointRounding.AwayFromZero);
        if (cfg.Target1R < minPlacement)
            cfg.Target1R = minPlacement;
        if (cfg.Target2R < cfg.Target1R + 0.25m)
            cfg.Target2R = cfg.Target1R + 0.5m;
        return cfg;
    }

    public string ComputeConfigurationHash()
    {
        var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = false });
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(bytes)[..16].ToLowerInvariant();
    }
}
