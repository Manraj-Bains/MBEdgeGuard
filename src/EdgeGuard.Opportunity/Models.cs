using System.Text.Json.Serialization;

namespace EdgeGuard.Opportunity;

public enum OpportunityPatternId
{
    TrendPullbackContinuation,
    VwapReclaim,
    VwapRejection,
    RangeBreakoutRetest,
    FailedBreakoutReversal,
    CompressionExpansion
}

public enum OpportunityDirection
{
    Long,
    Short,
    Neutral
}

public enum OpportunityStatus
{
    Watching,
    Building,
    TriggerPending,
    ReadyCandidate,
    Rejected,
    Blocked
}

public enum ResearchLabel
{
    /// <summary>Legacy alias for Observed / unvalidated.</summary>
    UnvalidatedCandidate = 0,
    /// <summary>Legacy alias for PreliminaryResearchCandidate.</summary>
    ResearchEligible = 1,
    /// <summary>Legacy alias for ValidatedCandidate.</summary>
    Validated = 2,
    ObservedPattern = 3,
    UnvalidatedResearchCandidate = 4,
    PreliminaryResearchCandidate = 5,
    ResearchSupportedCandidate = 6,
    ValidatedCandidate = 7,
    ResearchBlocked = 8,
    ResearchRejected = 9
}

public enum NewsPolicy
{
    Informational,
    BlockIfUnknown
}

public enum SameBarAmbiguityPolicy
{
    StopFirst,
    TargetFirst,
    MarkAmbiguous,
    LowerTimeframeResolve
}

public sealed class OpportunityCondition
{
    public string Id { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public bool Required { get; init; } = true;
    public bool Met { get; init; }
    public bool Unavailable { get; init; }
    public string? Detail { get; init; }
}

public sealed class ScoreLine
{
    public string Category { get; init; } = string.Empty;
    public int Earned { get; init; }
    public int Max { get; init; }
}

public sealed class OpportunityScoreBreakdown
{
    public const string Disclaimer = "Rule alignment score — not win probability";

    public List<ScoreLine> Lines { get; init; } = [];
    public int Total { get; init; }
    public int MaxTotal { get; init; } = 100;
    public string DisclaimerText { get; init; } = Disclaimer;
}

public sealed class OpportunityLevels
{
    public decimal? TriggerPrice { get; init; }
    public decimal? EntryZoneLow { get; init; }
    public decimal? EntryZoneHigh { get; init; }
    public decimal? StopReference { get; init; }
    public decimal? Target1 { get; init; }
    public decimal? Target2 { get; init; }
    public bool LevelsStale { get; set; }
}

public sealed class OpportunityRisk
{
    public decimal? RiskPoints { get; set; }
    public decimal? RewardPointsT1 { get; set; }
    public decimal? RewardPointsT2 { get; set; }
    public decimal? RewardToRiskT1 { get; set; }
    public decimal? RewardToRiskT2 { get; set; }
    public decimal? RiskPerMnq { get; set; }
    public decimal? RiskPerNq { get; set; }
    public int? SuggestedMnqContracts { get; set; }
    public int? SuggestedNqContracts { get; set; }
    public string? ContractSizingNote { get; set; }
    public List<string> Notes { get; set; } = [];
}

public sealed class OpportunityCandidate
{
    public string Id { get; init; } = string.Empty;
    public OpportunityPatternId PatternId { get; init; }
    public string PatternName { get; init; } = string.Empty;
    public string PatternVersion { get; init; } = OpportunityVersions.PatternSetVersion;
    public OpportunityDirection Direction { get; init; }
    public OpportunityStatus Status { get; set; }
    public OpportunityScoreBreakdown Score { get; init; } = new();
    public OpportunityLevels Levels { get; init; } = new();
    public OpportunityRisk Risk { get; set; } = new();
    public List<OpportunityCondition> Conditions { get; init; } = [];
    public List<string> CompletedConditions { get; init; } = [];
    public List<string> MissingConditions { get; init; } = [];
    public List<string> RejectionReasons { get; init; } = [];
    public List<string> BlockingReasons { get; init; } = [];
    public DateTimeOffset? SetupStartUtc { get; init; }
    public DateTimeOffset LastEvaluatedUtc { get; set; }
    public DateTimeOffset? SourceBarUtc { get; init; }
    public string DataFreshness { get; set; } = "unknown";
    public ResearchLabel ResearchLabel { get; set; } = ResearchLabel.UnvalidatedCandidate;
    public string Explanation { get; set; } = string.Empty;
    public string? PrimaryMissingReason { get; set; }
    public string? InvalidationCondition { get; init; }
    public int AgeBars { get; set; }
    public List<string> Timeline { get; init; } = [];
    public string ConfigurationHash { get; init; } = string.Empty;
    public OpportunityEligibilityResult? Eligibility { get; set; }
    public decimal? DistanceFromPricePoints { get; set; }
    public string SetupProgressLabel { get; set; } = string.Empty;
}

public sealed class OpportunityEngineSnapshot
{
    public string EngineVersion { get; init; } = OpportunityVersions.EngineVersion;
    /// <summary>Today's Best Opportunity — Research-Supported / Validated only.</summary>
    public OpportunityCandidate? Best { get; init; }
    /// <summary>Highest-ranked observable setup when Best is null (may be preliminary).</summary>
    public OpportunityCandidate? ObservedFocus { get; init; }
    public List<OpportunityCandidate> All { get; init; } = [];
    public string PrimaryStatusLabel { get; init; } = "NO TRADE";
    public string ScoreDisclaimer { get; init; } = OpportunityScoreBreakdown.Disclaimer;
    public DateTimeOffset EvaluatedAtUtc { get; init; }
    public string? SelectedCandidateId { get; init; }
    public List<string> Diagnostics { get; init; } = [];
    public OpportunityCandidate? ClosestIneligible { get; init; }
    public LiveDecisionPack? Decision { get; init; }
    public TradingMode TradingMode { get; init; } = TradingMode.OpportunityEngine;
    public string? TradingModeLabel { get; init; }
    public string? TradingModeConfigHash { get; init; }
    public string? TradingModeVersion { get; init; }
    public List<string> ModeQualifiers { get; init; } = [];
    public List<string> ModeBlockers { get; init; } = [];
    public string? NoSupportedScalpMessage { get; init; }
}

public sealed class OpportunityEvent
{
    public string SchemaVersion { get; init; } = "opportunity-event-1.0.0";
    public string CandidateId { get; init; } = string.Empty;
    public OpportunityPatternId PatternId { get; init; }
    public string Instrument { get; init; } = string.Empty;
    public OpportunityDirection Direction { get; init; }
    public OpportunityStatus FromStatus { get; init; }
    public OpportunityStatus ToStatus { get; init; }
    public int RuleScore { get; init; }
    public decimal? Trigger { get; init; }
    public decimal? EntryLow { get; init; }
    public decimal? EntryHigh { get; init; }
    public decimal? Stop { get; init; }
    public decimal? Target1 { get; init; }
    public decimal? Target2 { get; init; }
    public decimal? RiskPoints { get; init; }
    public string Explanation { get; init; } = string.Empty;
    public DateTimeOffset AtUtc { get; init; }
    public string ConfigurationHash { get; init; } = string.Empty;
    public ResearchLabel ResearchLabel { get; init; }
}

public sealed class OpportunityOutcome
{
    public string CandidateId { get; init; } = string.Empty;
    public decimal? HypotheticalEntry { get; init; }
    public decimal? MfePoints { get; set; }
    public decimal? MaePoints { get; set; }
    public bool? Target1Hit { get; set; }
    public bool? Target2Hit { get; set; }
    public bool? StopHit { get; set; }
    public decimal? OutcomeR { get; set; }
    public int? ElapsedBars { get; set; }
    public string? AmbiguityStatus { get; set; }
    public DateTimeOffset? ResolvedAtUtc { get; set; }
}

public static class OpportunityVersions
{
    public const string EngineVersion = "opportunity-engine-1.0.0";
    public const string PatternSetVersion = "opportunity-patterns-1.0.0";
}

public sealed class ValidationBinding
{
    public string PatternId { get; init; } = string.Empty;
    public string PatternVersion { get; init; } = string.Empty;
    public string ConfigurationHash { get; init; } = string.Empty;
    public string InstrumentFamily { get; init; } = string.Empty;
    public string TimeframeConfiguration { get; init; } = "1m/5m/15m";
    public string SessionTemplate { get; init; } = "Default 24 x 7";
    public string? TestedDateRange { get; init; }
    public string? CostsAssumptions { get; init; }
}
