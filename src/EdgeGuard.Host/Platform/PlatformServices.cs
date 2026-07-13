using System.IO;
using System.Text.Json;
using EdgeGuard.Analytics;
using EdgeGuard.NewsCalendar;
using EdgeGuard.Research;
using EdgeGuard.Risk;
using EdgeGuard.Validation;

namespace EdgeGuard.Host.Platform;

/// <summary>
/// Local AppData-backed stores for news calendar, risk profile, research activation, and session review.
/// Guidance never auto-enables after import.
/// </summary>
public sealed class PlatformServices
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private readonly object _gate = new();
    private RiskProfile _riskProfile = DefaultRiskProfile();
    private IReadOnlyList<EconomicEvent> _events = Array.Empty<EconomicEvent>();
    private DateTimeOffset? _calendarImportedAtUtc;
    private GuidanceActivation _activation = new();
    private ResearchReport? _importedReport;
    private ValidationResult? _lastValidation;
    private readonly SessionReviewStore _sessionReview = new();

    public string RootDirectory { get; }

    public PlatformServices(string? rootDirectory = null)
    {
        RootDirectory = rootDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MBEdgeGuard");
        Directory.CreateDirectory(RootDirectory);
        Directory.CreateDirectory(Path.Combine(RootDirectory, "research"));
        Directory.CreateDirectory(Path.Combine(RootDirectory, "calendar"));
        Directory.CreateDirectory(Path.Combine(RootDirectory, "risk"));
        Directory.CreateDirectory(Path.Combine(RootDirectory, "session"));
        TryLoadPersisted();
    }

    public SessionReviewStore SessionReview => _sessionReview;
    public RiskProfile RiskProfile
    {
        get { lock (_gate) return _riskProfile; }
    }

    public GuidanceActivation Activation
    {
        get { lock (_gate) return CloneActivation(_activation); }
    }

    public ValidationResult? LastValidation
    {
        get { lock (_gate) return _lastValidation; }
    }

    public ResearchReport? ImportedReport
    {
        get { lock (_gate) return _importedReport; }
    }

    public DateTimeOffset? CalendarImportedAtUtc
    {
        get { lock (_gate) return _calendarImportedAtUtc; }
    }

    public void ApplyUiSettings(UiPlatformSettings settings)
    {
        lock (_gate)
        {
            if (!string.IsNullOrWhiteSpace(settings.RiskProfileJson))
            {
                var profile = JsonSerializer.Deserialize<RiskProfile>(settings.RiskProfileJson, JsonOptions);
                if (profile is not null)
                {
                    _riskProfile = profile;
                    File.WriteAllText(RiskPath, settings.RiskProfileJson);
                }
            }

            if (!string.IsNullOrWhiteSpace(settings.NewsCalendarCsv))
            {
                var importedAt = DateTimeOffset.UtcNow;
                _events = EconomicCalendar.ParseCsv(settings.NewsCalendarCsv, importedAt);
                _calendarImportedAtUtc = importedAt;
                File.WriteAllText(CalendarPath, settings.NewsCalendarCsv);
                File.WriteAllText(CalendarMetaPath, importedAt.ToString("O"));
            }

            if (!string.IsNullOrWhiteSpace(settings.ResearchReportJson))
            {
                ImportResearchReport(settings.ResearchReportJson, persist: true);
            }

            var previousStrategy = _activation.StrategyVersion;
            var previousHash = _activation.ReportHash;

            _activation.HumanReviewed = settings.HumanReviewedResearch;
            _activation.ExplicitlyEnabled = settings.EvidenceGuidanceEnabled;
            if (_activation.ExplicitlyEnabled && _activation.HumanReviewed && _lastValidation is { MeetsAutomatedGates: true })
            {
                _activation.ReportHash = _lastValidation.ReportHash;
                _activation.StrategyVersion = AnalyticsVersions.StrategyVersion;
                _activation.AnalyticsVersion = AnalyticsVersions.AnalyticsVersion;
                _activation.ActivatedAtUtc = DateTimeOffset.UtcNow;
                _activation.ActivatedBy = settings.ActivatedBy ?? Environment.UserName;
                _activation.ReviewByUtc = settings.ReviewByUtc ?? DateTimeOffset.UtcNow.AddDays(30);
            }

            // Parameter / report change invalidates prior activation.
            if (!string.IsNullOrEmpty(previousHash) &&
                _lastValidation is not null &&
                !string.Equals(previousHash, _lastValidation.ReportHash, StringComparison.Ordinal))
            {
                _activation.ExplicitlyEnabled = false;
            }

            if (!string.IsNullOrEmpty(previousStrategy) &&
                !string.Equals(previousStrategy, AnalyticsVersions.StrategyVersion, StringComparison.Ordinal))
            {
                _activation.ExplicitlyEnabled = false;
            }

            PersistActivation();
        }
    }

    public NewsProtectionResult EvaluateNews(DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            if (_events.Count == 0 || _calendarImportedAtUtc is null)
            {
                return new NewsProtectionResult
                {
                    Status = NewsProtectionStatus.Unavailable,
                    Explanation =
                        "Economic-event protection is unavailable because no current calendar has been imported."
                };
            }

            return EconomicCalendar.Evaluate(_events, nowUtc, new NewsProtectionSettings());
        }
    }

    public bool IsGuidanceAllowed(DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            if (_importedReport is null || _lastValidation is null)
                return false;
            return ResearchReportValidator.IsGuidanceAllowed(
                _activation,
                _lastValidation,
                AnalyticsVersions.StrategyVersion,
                AnalyticsVersions.AnalyticsVersion,
                nowUtc);
        }
    }

    public string ValidationStatusLabel(DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            if (_importedReport is null)
                return "no-report";
            if (_lastValidation is null || !_lastValidation.MeetsAutomatedGates)
                return "report-invalid";
            if (!_activation.HumanReviewed)
                return "awaiting-human-review";
            if (!_activation.ExplicitlyEnabled)
                return "reviewed-not-enabled";
            if (!IsGuidanceAllowed(nowUtc))
                return "activation-invalid";
            return "activated";
        }
    }

    public RiskAssessment EvaluateRisk(
        string instrument,
        decimal? stopDistancePoints,
        decimal? pointValue,
        decimal? dailyPnl,
        decimal? balanceLike,
        bool dataStale,
        DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            return PositionSizingEngine.Evaluate(
                _riskProfile,
                instrument,
                stopDistancePoints,
                pointValue,
                dailyPnl,
                balanceLike,
                _sessionReview.TradesToday(nowUtc),
                _sessionReview.ConsecutiveLosses,
                dataStale,
                _sessionReview.LastLossUtc,
                nowUtc);
        }
    }

    public ValidationResult ImportResearchReport(string json, bool persist)
    {
        var report = ResearchReportValidator.Parse(json);
        var requirements = new ValidationRequirements
        {
            ExpectedInstrument = report?.Instrument ?? string.Empty
        };
        var result = ResearchReportValidator.Validate(report, requirements);
        _importedReport = report;
        _lastValidation = result;
        // Never auto-enable.
        _activation.ExplicitlyEnabled = false;
        if (persist)
        {
            File.WriteAllText(ReportPath, json);
            PersistActivation();
        }

        return result;
    }

    private void TryLoadPersisted()
    {
        try
        {
            if (File.Exists(RiskPath))
            {
                var json = File.ReadAllText(RiskPath);
                var profile = JsonSerializer.Deserialize<RiskProfile>(json, JsonOptions);
                if (profile is not null)
                    _riskProfile = profile;
            }

            if (File.Exists(CalendarPath))
            {
                var csv = File.ReadAllText(CalendarPath);
                var importedAt = File.Exists(CalendarMetaPath) &&
                                 DateTimeOffset.TryParse(File.ReadAllText(CalendarMetaPath), out var parsed)
                    ? parsed
                    : DateTimeOffset.UtcNow;
                _events = EconomicCalendar.ParseCsv(csv, importedAt);
                _calendarImportedAtUtc = importedAt;
            }

            if (File.Exists(ReportPath))
            {
                ImportResearchReport(File.ReadAllText(ReportPath), persist: false);
            }

            if (File.Exists(ActivationPath))
            {
                var act = JsonSerializer.Deserialize<GuidanceActivation>(File.ReadAllText(ActivationPath), JsonOptions);
                if (act is not null)
                    _activation = act;
            }

            _sessionReview.Load(SessionPath);
        }
        catch
        {
            // Local stores are best-effort.
        }
    }

    private void PersistActivation()
    {
        try
        {
            File.WriteAllText(ActivationPath, JsonSerializer.Serialize(_activation, JsonOptions));
        }
        catch
        {
            // ignored
        }
    }

    private string RiskPath => Path.Combine(RootDirectory, "risk", "active-profile.json");
    private string CalendarPath => Path.Combine(RootDirectory, "calendar", "events.csv");
    private string CalendarMetaPath => Path.Combine(RootDirectory, "calendar", "imported-at.txt");
    private string ReportPath => Path.Combine(RootDirectory, "research", "imported-report.json");
    private string ActivationPath => Path.Combine(RootDirectory, "research", "activation.json");
    private string SessionPath => Path.Combine(RootDirectory, "session", "session-review.json");

    private static RiskProfile DefaultRiskProfile() => new()
    {
        ProfileName = "default-conservative",
        AccountNameMapping = "Sim101",
        AccountStartingReference = 50_000m,
        FailureThreshold = 48_000m,
        DailyLossLimit = 500m,
        MaximumUserRiskPerTrade = 100m,
        MaximumContracts = 2,
        DailyTradeLimit = 6,
        ConsecutiveLossLockout = 3,
        CooldownMinutes = 15,
        PermittedInstruments = [],
        UserNotes = "Generic template — not a prop-firm rule set.",
        RuleSource = "config/risk-profile.example.json",
        ReviewedDateUtc = DateTimeOffset.UtcNow
    };

    private static GuidanceActivation CloneActivation(GuidanceActivation source) => new()
    {
        HumanReviewed = source.HumanReviewed,
        ExplicitlyEnabled = source.ExplicitlyEnabled,
        ReportHash = source.ReportHash,
        StrategyVersion = source.StrategyVersion,
        AnalyticsVersion = source.AnalyticsVersion,
        ActivatedAtUtc = source.ActivatedAtUtc,
        ReviewByUtc = source.ReviewByUtc,
        ActivatedBy = source.ActivatedBy
    };
}

public sealed class UiPlatformSettings
{
    public bool HumanReviewedResearch { get; set; }
    public bool EvidenceGuidanceEnabled { get; set; }
    public string? ResearchReportJson { get; set; }
    public string? NewsCalendarCsv { get; set; }
    public string? RiskProfileJson { get; set; }
    public string? ActivatedBy { get; set; }
    public DateTimeOffset? ReviewByUtc { get; set; }
}

public sealed class SessionReviewStore
{
    private readonly List<SessionTradeRecord> _trades = [];
    private readonly List<SessionDecisionRecord> _decisions = [];

    public int ConsecutiveLosses { get; private set; }
    public DateTimeOffset? LastLossUtc { get; private set; }

    public IReadOnlyList<SessionTradeRecord> Trades
    {
        get { lock (_trades) return _trades.ToList(); }
    }

    public IReadOnlyList<SessionDecisionRecord> Decisions
    {
        get { lock (_decisions) return _decisions.ToList(); }
    }

    public int TradesToday(DateTimeOffset nowUtc)
    {
        lock (_trades)
        {
            var day = nowUtc.UtcDateTime.Date;
            return _trades.Count(t => t.AtUtc.UtcDateTime.Date == day);
        }
    }

    public void NoteDecision(string state, string headline, bool setupEligible)
    {
        lock (_decisions)
        {
            _decisions.Insert(0, new SessionDecisionRecord
            {
                AtUtc = DateTimeOffset.UtcNow,
                State = state,
                Headline = headline,
                SetupEligible = setupEligible
            });
            if (_decisions.Count > 500)
                _decisions.RemoveAt(_decisions.Count - 1);
        }
    }

    public void NoteObservedExecution(
        string? latestExecution,
        string position,
        int quantity,
        decimal? averagePrice,
        bool wasEligible,
        string? setupVersion,
        decimal? plannedStop,
        decimal? plannedTarget,
        string ruleStatus)
    {
        if (string.IsNullOrWhiteSpace(latestExecution))
            return;

        lock (_trades)
        {
            // Do not infer intent beyond observed account events.
            var record = new SessionTradeRecord
            {
                AtUtc = DateTimeOffset.UtcNow,
                ExecutionSummary = latestExecution,
                Position = position,
                Quantity = quantity,
                AveragePrice = averagePrice,
                WasSetupEligible = wasEligible,
                SetupVersion = setupVersion,
                PlannedStop = plannedStop,
                PlannedTarget = plannedTarget,
                RuleStatus = ruleStatus,
                OutcomeLabel = "Observed — intent not inferred"
            };
            _trades.Insert(0, record);
            if (_trades.Count > 500)
                _trades.RemoveAt(_trades.Count - 1);
        }
    }

    public void NoteRealizedLoss(DateTimeOffset atUtc)
    {
        ConsecutiveLosses++;
        LastLossUtc = atUtc;
    }

    public void NoteRealizedWin()
    {
        ConsecutiveLosses = 0;
    }

    public SessionSummary BuildSummary()
    {
        lock (_trades)
        lock (_decisions)
        {
            var eligible = _trades.Count(t => t.WasSetupEligible);
            var outside = _trades.Count(t => !t.WasSetupEligible);
            return new SessionSummary
            {
                TradesTaken = _trades.Count,
                ValidSetupTrades = eligible,
                TradesOutsideEligibility = outside,
                ConsecutiveLosses = ConsecutiveLosses,
                DecisionEvents = _decisions.Count,
                OvertradingWarning = TradesToday(DateTimeOffset.UtcNow) > 10,
                MissingDataWarnings = _decisions.Count(d => d.Headline.Contains("STALE", StringComparison.OrdinalIgnoreCase))
            };
        }
    }

    public void Load(string path)
    {
        try
        {
            if (!File.Exists(path))
                return;
            var dto = JsonSerializer.Deserialize<SessionReviewDto>(File.ReadAllText(path));
            if (dto is null)
                return;
            lock (_trades)
            {
                _trades.Clear();
                _trades.AddRange(dto.Trades);
            }
            lock (_decisions)
            {
                _decisions.Clear();
                _decisions.AddRange(dto.Decisions);
            }
            ConsecutiveLosses = dto.ConsecutiveLosses;
            LastLossUtc = dto.LastLossUtc;
        }
        catch
        {
            // ignored
        }
    }

    public void Save(string path)
    {
        try
        {
            var dto = new SessionReviewDto
            {
                Trades = Trades.ToList(),
                Decisions = Decisions.ToList(),
                ConsecutiveLosses = ConsecutiveLosses,
                LastLossUtc = LastLossUtc
            };
            File.WriteAllText(path, JsonSerializer.Serialize(dto, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // ignored
        }
    }
}

public sealed class SessionTradeRecord
{
    public DateTimeOffset AtUtc { get; set; }
    public string ExecutionSummary { get; set; } = string.Empty;
    public string Position { get; set; } = "flat";
    public int Quantity { get; set; }
    public decimal? AveragePrice { get; set; }
    public bool WasSetupEligible { get; set; }
    public string? SetupVersion { get; set; }
    public decimal? PlannedStop { get; set; }
    public decimal? PlannedTarget { get; set; }
    public string RuleStatus { get; set; } = string.Empty;
    public string OutcomeLabel { get; set; } = string.Empty;
    public decimal? RealizedPnl { get; set; }
}

public sealed class SessionDecisionRecord
{
    public DateTimeOffset AtUtc { get; set; }
    public string State { get; set; } = string.Empty;
    public string Headline { get; set; } = string.Empty;
    public bool SetupEligible { get; set; }
}

public sealed class SessionSummary
{
    public int TradesTaken { get; init; }
    public int ValidSetupTrades { get; init; }
    public int TradesOutsideEligibility { get; init; }
    public int ConsecutiveLosses { get; init; }
    public int DecisionEvents { get; init; }
    public bool OvertradingWarning { get; init; }
    public int MissingDataWarnings { get; init; }
}

internal sealed class SessionReviewDto
{
    public List<SessionTradeRecord> Trades { get; set; } = [];
    public List<SessionDecisionRecord> Decisions { get; set; } = [];
    public int ConsecutiveLosses { get; set; }
    public DateTimeOffset? LastLossUtc { get; set; }
}

public static class SnapshotDecisionEnricher
{
    public static void EnrichForHost(
        Protocol.SnapshotMessage snapshot,
        PlatformServices platform,
        bool dataStale,
        DateTimeOffset nowUtc)
    {
        var news = platform.EvaluateNews(nowUtc);
        var validationStatus = platform.ValidationStatusLabel(nowUtc);
        var guidanceAllowed = platform.IsGuidanceAllowed(nowUtc);

        snapshot.Context ??= new Protocol.MarketContextInfo();
        snapshot.Context.AnalyticsVersion = AnalyticsVersions.AnalyticsVersion;
        snapshot.Context.StrategyVersion = AnalyticsVersions.StrategyVersion;
        snapshot.Context.NewsStatus = news.Status.ToString().ToLowerInvariant();
        snapshot.Context.NewsExplanation = news.Explanation;
        snapshot.Context.ValidationStatus = validationStatus;
        snapshot.Context.GuidanceActivated = guidanceAllowed;

        var context = snapshot.Context!;
        // Prefer nested seriesHealth from bridge; do not invent healthy when Missing/Error.
        var m1 = context.SeriesHealth?.M1 ?? context.SeriesHealthPrimary1m;
        var m5 = context.SeriesHealth?.M5 ?? context.SeriesHealthPrimary5m;
        var m15 = context.SeriesHealth?.M15 ?? context.SeriesHealthPrimary15m;

        var seriesLoading = IsLoading(m1) || IsLoading(m5) || IsLoading(m15)
            || (string.IsNullOrEmpty(m1) && snapshot.Bridge?.Running == true && context.ContextReady != true);
        var seriesHealthy = context.ContextReady == true
            || (IsHealthy(m1) && IsHealthy(m5) && IsHealthy(m15)
                && context.Atr1 is not null && context.Atr5 is not null && context.Atr15 is not null);
        var analyticsUnavailable = !seriesLoading && !seriesHealthy
            && (IsFailed(m1) || IsFailed(m5) || IsFailed(m15) || context.ContextReady == false);

        // Mock already ships scenario decisions; only rewrite NinjaTrader (and always enforce news/risk blockers).
        var blockers = new List<string>();
        if (news.Status is NewsProtectionStatus.Blocked)
            blockers.Add(news.Explanation);
        if (news.Status is NewsProtectionStatus.Unavailable or NewsProtectionStatus.Stale
            && platform.Activation.ExplicitlyEnabled)
            blockers.Add(news.Explanation);

        var risk = platform.EvaluateRisk(
            snapshot.Market.Instrument,
            context.StopDistancePoints,
            context.PointValue,
            snapshot.Risk.RealizedPnl ?? snapshot.Risk.UnrealizedPnl,
            null,
            dataStale,
            nowUtc);
        snapshot.Risk.BufferRemaining = risk.RemainingBuffer;
        snapshot.Risk.MaximumPlannedRisk = risk.MaximumPlannedDollarRisk;
        snapshot.Risk.SuggestedContracts = risk.CanSuggestQuantity ? risk.SuggestedQuantity : null;
        // Risk sizing blockers only gate SETUP ELIGIBLE, not candidate observation / context.
        if (guidanceAllowed && !risk.CanSuggestQuantity)
            blockers.AddRange(risk.Blockers);

        if (string.Equals(snapshot.Source, "mock", StringComparison.OrdinalIgnoreCase))
        {
            // Preserve mock scenario decisions; attach enriched context only.
            return;
        }

        // Evaluate candidate hypothesis from published context metrics (no hidden scores).
        {
            var direction15 = MapDirection(snapshot.Market.Direction);
            var confirmationDirection = MapDirection(snapshot.Market.Direction);
            var agreement = MapAgreement(context.ConfirmationAgreement);
            var evaluation = TrendContinuationPullbackEngine.Evaluate(
                direction15,
                context.TrendEfficiency,
                snapshot.Market.Last,
                context.Vwap,
                context.Atr5,
                confirmationDirection,
                agreement,
                SessionSegment.Regular,
                news.Status,
                new CandidateSetupConfig());

            if (evaluation.IsCandidate)
                context.CandidateObserved = true;

            context.StopDistancePoints ??= evaluation.StopDistancePoints;
            context.TechnicalEvidence =
            [
                ..evaluation.ConditionsPassed.Select(c => "pass:" + c),
                ..evaluation.ConditionsFailed.Select(c => "fail:" + c),
                ..evaluation.UnavailableConditions.Select(c => "unavailable:" + c),
                ..evaluation.Blockers.Select(c => "blocker:" + c)
            ];
        }

        // NinjaTrader: bridge must never publish ready; Host may only map SetupEligible→ready when activated.
        // Preserve bridge analytics fields; only rewrite decision presentation.
        if (context.DiagnosticsErrors is { Count: > 0 } && analyticsUnavailable)
        {
            foreach (var err in context.DiagnosticsErrors)
            {
                if (!blockers.Contains(err))
                    blockers.Add(err);
            }
        }

        var decision = LiveDecisionEngine.Evaluate(
            pipeConnected: true,
            dataStale: dataStale,
            seriesLoading: seriesLoading && !analyticsUnavailable,
            seriesHealthy: seriesHealthy,
            analyticsUnavailable: analyticsUnavailable,
            candidateObserved: context.CandidateObserved == true,
            blockers: blockers,
            guidanceActivated: guidanceAllowed,
            validationStatus: validationStatus);

        // Prefer bridge headline when it already expresses loading/unavailable and Host agrees.
        if (!string.IsNullOrWhiteSpace(snapshot.Decision.Headline)
            && (snapshot.Decision.Headline.Contains("DATA LOADING", StringComparison.OrdinalIgnoreCase)
                || snapshot.Decision.Headline.Contains("ANALYTICS UNAVAILABLE", StringComparison.OrdinalIgnoreCase)
                || snapshot.Decision.Headline.Contains("CONTEXT ACTIVE", StringComparison.OrdinalIgnoreCase)
                || snapshot.Decision.Headline.Contains("CANDIDATE", StringComparison.OrdinalIgnoreCase))
            && decision.State is not LiveDecisionState.SetupEligible
            && decision.State is not LiveDecisionState.Stale
            && decision.State is not LiveDecisionState.Offline)
        {
            // Keep Host-computed state machine as source of truth for safety gates.
        }

        snapshot.Decision.State = decision.ProtocolDecisionState;
        snapshot.Decision.Headline = decision.Headline;
        snapshot.Decision.Explanation = decision.Explanation;
        snapshot.Decision.WhatToWaitFor = decision.WhatIsMissing;
        snapshot.Decision.Blockers = decision.Blockers.Count > 0 ? decision.Blockers : blockers;
        context.LiveDecisionState = decision.State.ToString();
        if (context.TechnicalEvidence is null || context.TechnicalEvidence.Count == 0)
            context.TechnicalEvidence = decision.TechnicalEvidence;

        platform.SessionReview.NoteDecision(
            snapshot.Decision.State,
            snapshot.Decision.Headline,
            decision.State == LiveDecisionState.SetupEligible);
    }

    private static bool IsHealthy(string? health) =>
        string.Equals(health, "healthy", StringComparison.OrdinalIgnoreCase);

    private static bool IsLoading(string? health) =>
        string.Equals(health, "loading", StringComparison.OrdinalIgnoreCase);

    private static bool IsFailed(string? health) =>
        string.Equals(health, "missing", StringComparison.OrdinalIgnoreCase)
        || string.Equals(health, "error", StringComparison.OrdinalIgnoreCase);

    private static MarketDirectionObservation MapDirection(string? wire) =>
        wire?.ToLowerInvariant() switch
        {
            "up" => MarketDirectionObservation.Upward,
            "down" => MarketDirectionObservation.Downward,
            "unclear" => MarketDirectionObservation.Unclear,
            _ => MarketDirectionObservation.Unavailable
        };

    private static ConfirmationAgreement MapAgreement(string? wire) =>
        wire?.ToLowerInvariant() switch
        {
            "agrees" => ConfirmationAgreement.Agrees,
            "disagrees" => ConfirmationAgreement.Disagrees,
            "mixed" => ConfirmationAgreement.Mixed,
            _ => ConfirmationAgreement.Unavailable
        };
}
