using EdgeGuard.Opportunity.ForwardProof;

namespace EdgeGuard.Opportunity.FrozenLiveDebug;

/// <summary>
/// Frozen Scalper live observability + exact offline replay.
/// Does not alter strategy thresholds, profile/config hashes, or place orders.
/// </summary>
public static class FrozenLiveDebugConstants
{
    public const string SchemaVersion = "frozen-live-debug-v1.0.0";

    public const string FrozenProfileHash = ForwardProofConstants.ScalperFrozenHash; // 2e6b2d1eee3e868b
    public const string FrozenConfigHash = ForwardProofConstants.ScalperConfigHash;   // 8642781541a42b02
    public const string HypothesisId = "U_VwapReclaim_all";
    public const string Pattern = "VwapReclaim";

    public static string AppDataRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MBEdgeGuard");

    public static string Root => Path.Combine(AppDataRoot, "frozen-live-debug", "v1");

    public static string SessionDir(string sessionId) => Path.Combine(Root, sessionId);

    public static string ActiveSessionPointer => Path.Combine(Root, "active-session.json");

    public static string NewSessionId() => DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");

    /// <summary>Deterministic rejection / pipeline stage codes — never blank "not ready".</summary>
    public static class Reason
    {
        public const string NoMnqBar = "NO_MNQ_BAR";
        public const string NoMesBar = "NO_MES_BAR";
        public const string BarCursorStalled = "BAR_CURSOR_STALLED";
        public const string BarNotCompleted = "BAR_NOT_COMPLETED";
        public const string InsufficientWarmup = "INSUFFICIENT_WARMUP";
        public const string OutsideSession = "OUTSIDE_SESSION";
        public const string DataUnhealthy = "DATA_UNHEALTHY";
        public const string ConfigHashMismatch = "CONFIG_HASH_MISMATCH";
        public const string WrongTradingMode = "WRONG_TRADING_MODE";
        public const string VwapReclaimNotPresent = "VWAP_RECLAIM_NOT_PRESENT";
        public const string ConfirmationFailed = "CONFIRMATION_FAILED"; // legacy alias — prefer MesConfirmation*
        public const string MesConfirmationDisagrees = "MES_CONFIRMATION_DISAGREES";
        public const string MesConfirmationMissing = "MES_CONFIRMATION_MISSING";
        public const string MesConfirmationStale = "MES_CONFIRMATION_STALE";
        public const string MesConfirmationMisaligned = "MES_CONFIRMATION_MISALIGNED";
        public const string MnqCompletedBarLagging = "MNQ_COMPLETED_BAR_LAGGING";
        public const string InvalidCompletedBarOhlc = "INVALID_COMPLETED_BAR_OHLC";
        public const string InvalidGeometry = "INVALID_GEOMETRY";
        public const string RiskTooLarge = "RISK_TOO_LARGE";
        public const string RewardRiskTooLow = "REWARD_RISK_TOO_LOW";
        public const string DuplicateStructure = "DUPLICATE_STRUCTURE";
        public const string PositionAlreadyActive = "POSITION_ALREADY_ACTIVE";
        public const string CandidateExpired = "CANDIDATE_EXPIRED";
        public const string CandidateInvalidated = "CANDIDATE_INVALIDATED";
        public const string NotBestRanked = "NOT_BEST_RANKED";
        public const string PromotionBlocked = "PROMOTION_BLOCKED";
        public const string PublicationFailed = "PUBLICATION_FAILED";
        public const string PersistenceFailed = "PERSISTENCE_FAILED";
        public const string UiRenderFailed = "UI_RENDER_FAILED";
        public const string HardBlocked = "HARD_BLOCKED";
        public const string NotReadyCandidate = "NOT_READY_CANDIDATE";
        public const string EvaluatedNoCandidate = "EVALUATED_NO_CANDIDATE";
        public const string Ok = "OK";
    }

    /// <summary>MES / data-health states — never silently report incomplete MES as healthy.</summary>
    public static class MesState
    {
        public const string Healthy = "HEALTHY";
        public const string DegradedMesCoverage = "DEGRADED_MES_COVERAGE";
        public const string StaleMes = "STALE_MES";
        public const string MissingMes = "MISSING_MES";
        public const string MisalignedMes = "MISALIGNED_MES";
        public const string MnqCompletedBarLagging = "MNQ_COMPLETED_BAR_LAGGING";
        public const string ConnectionGap = "CONNECTION_GAP";
        public const string ConfirmationAgreementOnly = "CONFIRMATION_AGREEMENT_ONLY";
    }

    public const int MesStaleAgeSeconds = 120;
    public const int MesAlignToleranceSeconds = 60;
    /// <summary>Primary MNQ LatestCompleted may not lag effective market by more than this.</summary>
    public const int MnqCompletedLagStaleSeconds = 120;

    public static readonly string[] RequiredSessionFiles =
    [
        "session-manifest.json",
        "mnq-1m-bars.jsonl",
        "mes-1m-bars.jsonl",
        "bar-health.jsonl",
        "connection-events.jsonl",
        "frozen-evaluations.jsonl",
        "pipeline-counters.json",
    ];

    public static readonly string[] ReplayOutputFiles =
    [
        "offline-replay-evaluations.jsonl",
        "offline-replay-candidates.jsonl",
        "offline-replay-trade-ready.jsonl",
        "live-vs-replay-bar-parity.csv",
        "live-vs-replay-evaluation-parity.csv",
        "live-vs-replay-detector-parity.csv",
        "live-vs-replay-candidate-parity.csv",
        "live-vs-replay-publication-parity.csv",
        "post-warmup-rejection-distribution.json",
        "first-divergence.json",
        "replay-summary.json",
        "frozen-live-session-report.html",
    ];

    public const decimal FloatTolerance = 0.0001m;
    public const int WarmupBarsRequired = 40;

    public static void AssertHashes()
    {
        if (FrozenProfileHash != "2e6b2d1eee3e868b")
            throw new InvalidOperationException("Frozen profile hash drift");
        if (FrozenConfigHash != "8642781541a42b02")
            throw new InvalidOperationException("Frozen config hash drift");
        if (ForwardProof.ForwardProofConstants.ScalperFrozenHash != FrozenProfileHash)
            throw new InvalidOperationException("ForwardProof frozen hash drift");
        if (ForwardProof.ForwardProofConstants.ScalperConfigHash != FrozenConfigHash)
            throw new InvalidOperationException("ForwardProof config hash drift");
    }
}
