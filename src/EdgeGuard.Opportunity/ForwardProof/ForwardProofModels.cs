namespace EdgeGuard.Opportunity.ForwardProof;

public static class ForwardProofConstants
{
    public const string SchemaVersion = "forward-proof-v1.0.0";
    public const string ExpectedUniverseRunId = "strategy-universe-v2-20260715";
    public const string SelectiveSourceStrategyId = "C_B_VwapReclaim_All_rth_First";
    public const string ScalperFrozenHash = "2e6b2d1eee3e868b";
    public const string ScalperConfigHash = "8642781541a42b02";
    public const string StatusActiveUnproven = "FORWARD SIM ACTIVE — UNPROVEN";
    public const string StatusNoDistinctIntraday = "NO_DISTINCT_INTRADAY_PROFILE";
    public const string StatusDuplicatesSelective = "INTRADAY DUPLICATES SELECTIVE — NOT REGISTERED";
    public const string ParityOnlyLabel = "PARITY ONLY — NOT FORWARD EVIDENCE";
    public const string ReconstructedLabel = "RECONSTRUCTED — EXCLUDED FROM PRIMARY FORWARD PROOF";

    /// <summary>Maximum automatic status. Never auto-set Eligible / Validated / Frozen.</summary>
    public const string MaxAutomaticStatus = "FORWARD SIM ACTIVE — REVIEW REQUIRED";
}

public enum ForwardProofEvidenceStage
{
    Activated = 0,
    EarlyObservation = 1,
    InterimEvidence = 2,
    SufficientForReview = 3
}

public enum ForwardSimPositionState
{
    Candidate,
    Eligible,
    SimEntryPending,
    SimOpen,
    Target1Hit,
    Target2Hit,
    StopHit,
    Expired,
    Invalidated,
    Closed,
    DataGapExcluded,
    ParityBlocked
}

public sealed class ForwardProfileDefinition
{
    public string ProfileId { get; init; } = "";
    public string ProfileRole { get; init; } = ""; // SelectiveScalper | Intraday
    public string ProfileVersion { get; init; } = "1.0.0";
    public string Status { get; init; } = ForwardProofConstants.StatusActiveUnproven;
    public string SourceStrategyId { get; init; } = "";
    public string SourceRules { get; init; } = "";
    public string NormalizedRuleHash { get; init; } = "";
    public string ProfileHash { get; init; } = "";
    public string ConfigHash { get; init; } = ForwardProofConstants.ScalperConfigHash;
    public string OutcomeCompatibilityHash { get; init; } = ForwardProofConstants.ScalperConfigHash;
    public string SourceResearchRunId { get; init; } = ForwardProofConstants.ExpectedUniverseRunId;
    public string SourceSharedScanRunId { get; init; } = "77753945ec9e";
    public string? FunctionalClusterId { get; init; }
    public string? ExecutionEquivalenceGroupId { get; init; }
    public Dictionary<string, string> SourceArtifactHashes { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public DateTimeOffset ActivationUtc { get; init; }
    public string ActivationPacific { get; init; } = "";
    public string Pattern { get; init; } = "";
    public string Direction { get; init; } = "All";
    public string Session { get; init; } = "rth";
    public bool FirstOnly { get; init; }
    public bool OnePositionPerInstrument { get; init; } = true;
    public int? CooldownBars { get; init; }
    public string FillModel { get; init; } = "ConfirmationClose";
    public string AmbiguityPolicy { get; init; } = "StopFirst";
    public decimal Target1R { get; init; } = 1.5m;
    public decimal Target2R { get; init; } = 2.5m;
    public decimal MinRewardToRisk { get; init; } = 1.2m;
    public decimal CommissionRoundTripUsd { get; init; } = 5m;
    public int ModelBEntryTicks { get; init; } = 1;
    public int ModelBExitTicks { get; init; } = 1;
    public int ModelCEntryTicks { get; init; } = 2;
    public int ModelCExitTicks { get; init; } = 2;
    public string[] Instruments { get; init; } = ["MNQ"];
    public string DisplayClaimBan { get; init; } =
        "Must never display VALIDATED, PROVEN, TRADE READY, or LIVE ELIGIBLE merely because forward tracking started.";
    public bool NotificationsEnabled { get; init; } = false;
    public bool AutomatedExecution { get; init; } = false;
    public string? SelectionReason { get; init; }
    public string[] KnownWeaknesses { get; init; } = [];
    public double? HistoricalOverlapVsSelective { get; init; }
    public double? AvgHoldMinutes { get; init; }
    public double? MedianHoldMinutes { get; init; }
    public double? HistoricalTradesPerDay { get; init; }
}
