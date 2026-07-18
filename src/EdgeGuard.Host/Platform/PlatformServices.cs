using System.IO;
using System.Text.Json;
using EdgeGuard.Analytics;
using EdgeGuard.NewsCalendar;
using EdgeGuard.Opportunity;
using EdgeGuard.Opportunity.AutonomousExecution;
using EdgeGuard.Opportunity.ForwardProof;
using EdgeGuard.Opportunity.FrozenLiveDebug;
using EdgeGuard.Opportunity.FrozenScalperOnly;
using EdgeGuard.Opportunity.LiveResearch;
using EdgeGuard.Opportunity.OrderFlow;
using EdgeGuard.Opportunity.ActiveScalper;
using EdgeGuard.Opportunity.Research;
using EdgeGuard.Host.Bridge;
using EdgeGuard.Host.Protocol;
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
    private OpportunityEngineConfig _opportunityConfig = OpportunityEngineConfig.CreateDefaults();
    private OpportunityEngine _opportunityEngine = null!;
    private readonly ResearchStore? _researchStore;
    private TradingMode _tradingMode = TradingMode.OpportunityEngine;
    private TradingModeConfig _modeConfig = SelectiveScalperConfigStore.BuildOpportunityEngineMode(
        OpportunityEngineConfig.CreateDefaults());
    private TradingModeState _modeState = new();
    private readonly FrozenScalperRuntimeOptions _runtimeOptions;
    private readonly ForwardProofLiveTracker? _forwardProof;
    private readonly OrderFlowLiveRecorder? _orderFlowRecorder;
    private readonly LiveResearchOpportunityTracker? _liveResearch;
    private readonly ActiveScalperRawRecorder? _activeScalperRecorder;
    private readonly ActiveScalperLiveEngine? _activeScalperEngine;
    private readonly FrozenLiveDebugTracker _frozenLiveDebug = new();
    private readonly FrozenScalperOnePositionState _onePosition = new();
    private readonly FrozenScalperFunnelRecorder _funnelRecorder;
    private readonly FrozenOnePositionLiveRecorder _frozenOnePositionRecorder;
    private readonly DualExecutionAdapter _executionAdapter;
    private readonly ExecutionCoordinator _autonomousExecution;
    private BridgePerformanceInfo? _latestBridgePerformance;

    public ForwardProofLiveTracker? ForwardProof => _forwardProof;
    public OrderFlowLiveRecorder? OrderFlowRecorder => _orderFlowRecorder;
    public LiveResearchOpportunityTracker? LiveResearch => _liveResearch;
    public ActiveScalperRawRecorder? ActiveScalperRecorder => _activeScalperRecorder;
    public ActiveScalperLiveEngine? ActiveScalperEngine => _activeScalperEngine;
    public FrozenLiveDebugTracker FrozenLiveDebug => _frozenLiveDebug;
    public FrozenScalperRuntimeOptions RuntimeOptions => _runtimeOptions;
    public FrozenScalperOnePositionState OnePosition => _onePosition;
    public FrozenScalperFunnelRecorder FunnelRecorder => _funnelRecorder;
    public FrozenOnePositionLiveRecorder FrozenOnePositionRecorder => _frozenOnePositionRecorder;
    public ExecutionCoordinator AutonomousExecution => _autonomousExecution;
    public DualExecutionAdapter ExecutionAdapter => _executionAdapter;
    public bool FrozenScalperOnly => _runtimeOptions.FrozenScalperOnly;

    public string RootDirectory { get; }

    public PlatformServices(string? rootDirectory = null, FrozenScalperRuntimeOptions? runtimeOptions = null)
    {
        RootDirectory = rootDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MBEdgeGuard");
        Directory.CreateDirectory(RootDirectory);
        Directory.CreateDirectory(Path.Combine(RootDirectory, "research"));
        Directory.CreateDirectory(Path.Combine(RootDirectory, "calendar"));
        Directory.CreateDirectory(Path.Combine(RootDirectory, "risk"));
        Directory.CreateDirectory(Path.Combine(RootDirectory, "session"));
        Directory.CreateDirectory(Path.Combine(RootDirectory, "opportunity"));

        _runtimeOptions = runtimeOptions
            ?? FrozenScalperRuntimeOptions.LoadOrDefault(
                Path.Combine(RootDirectory, "opportunity", FrozenScalperRuntimeOptions.FileName));
        // Broker execution is permanently refused.
        _runtimeOptions.EnableBrokerExecution = false;
        FrozenScalperRuntimeOptions.TrySave(_runtimeOptions,
            Path.Combine(RootDirectory, "opportunity", FrozenScalperRuntimeOptions.FileName));

        _funnelRecorder = new FrozenScalperFunnelRecorder(RootDirectory);
        _frozenOnePositionRecorder = new FrozenOnePositionLiveRecorder(RootDirectory);

        var autoOpts = AutonomousExecutionOptions.LoadOrDefault(
            Path.Combine(RootDirectory, "autonomous-execution", "v1", AutonomousExecutionOptions.FileName));
        // Broker execution remains permanently refused; SIM adapter only.
        _runtimeOptions.EnableBrokerExecution = false;
        _executionAdapter = new DualExecutionAdapter(new SimExecutionAdapter(), () => autoOpts.AdapterKind);
        _autonomousExecution = new ExecutionCoordinator(
            autoOpts,
            _executionAdapter,
            Path.Combine(RootDirectory, "autonomous-execution", "v1"));

        // Conditional construction — disabled services must not start workers.
        if (_runtimeOptions.EnableForwardSelectiveTracker || _runtimeOptions.EnableForwardIntradayTracker)
            _forwardProof = new ForwardProofLiveTracker();
        if (_runtimeOptions.EnableOrderFlowRecorder && !_runtimeOptions.FrozenScalperOnly)
            _orderFlowRecorder = new OrderFlowLiveRecorder();
        if (_runtimeOptions.EnableResearchOpportunityTracker && !_runtimeOptions.FrozenScalperOnly)
            _liveResearch = new LiveResearchOpportunityTracker();
        if (_runtimeOptions.EnableActiveScalper && !_runtimeOptions.FrozenScalperOnly)
        {
            _activeScalperRecorder = new ActiveScalperRawRecorder();
            _activeScalperEngine = new ActiveScalperLiveEngine(uiHz: 8);
        }

        TryLoadPersisted();
        _researchStore = _runtimeOptions.EnableResearchPersistence && !_runtimeOptions.FrozenScalperOnly
            ? new ResearchStore(Path.Combine(RootDirectory, "research"))
            : null;

        var (bound, bindNote, _) = FrozenLiveConfigBinder.EnsureBound(OpportunityConfigPath);
        _opportunityConfig = bound;
        Directory.CreateDirectory(Path.Combine(RootDirectory, "session"));
        File.AppendAllText(
            Path.Combine(RootDirectory, "session", "frozen-config-bind.jsonl"),
            JsonSerializer.Serialize(new
            {
                atUtc = DateTimeOffset.UtcNow,
                note = bindNote,
                effectiveConfigHash = _opportunityConfig.ComputeConfigurationHash(),
                frozenProfileHash = FrozenLiveDebugConstants.FrozenProfileHash,
                frozenScalperOnly = _runtimeOptions.FrozenScalperOnly
            }, JsonOptions) + Environment.NewLine);

        if (!_activation.ExplicitlyEnabled)
            _opportunityConfig.NewsPolicy = NewsPolicy.Informational;
        else
            _opportunityConfig.NewsPolicy = NewsPolicy.BlockIfUnknown;

        LoadTradingModeState();
        if (_runtimeOptions.FrozenScalperOnly)
        {
            _tradingMode = TradingMode.OpportunityEngine;
            _modeState.ActiveMode = TradingMode.OpportunityEngine;
            // No selective cooldown / daily caps in frozen-only.
            _modeState.CooldownUntilUtc = null;
            _modeState.PromotedReadyCountToday = 0;
        }

        RebuildEngineForActiveMode();
        try { _frozenLiveDebug.Start(); }
        catch { /* never break Host startup */ }
    }

    public OpportunityEngine Opportunity => _opportunityEngine;
    public ResearchStore? ResearchIntelligence => _researchStore;

    public TradingMode ActiveTradingMode
    {
        get { lock (_gate) return _tradingMode; }
    }

    public TradingModeConfig ActiveModeConfig
    {
        get { lock (_gate) return _modeConfig; }
    }

    public TradingModeState ModeRuntimeState
    {
        get { lock (_gate) return _modeState; }
    }

    public OpportunityEngineConfig OpportunityConfig
    {
        get { lock (_gate) return _opportunityConfig; }
    }

    public void SaveOpportunityConfig(OpportunityEngineConfig config)
    {
        lock (_gate)
        {
            if (_runtimeOptions.FrozenScalperOnly)
            {
                var hash = config.ComputeConfigurationHash();
                if (!string.Equals(hash, FrozenLiveDebugConstants.FrozenConfigHash, StringComparison.OrdinalIgnoreCase))
                {
                    // Refuse in-process drift away from sealed frozen config.
                    return;
                }
            }
            _opportunityConfig = config;
            OpportunityConfigStore.Save(config, OpportunityConfigPath);
            if (_tradingMode == TradingMode.OpportunityEngine)
                RebuildEngineForActiveMode();
        }
    }

    public void ResetOpportunityConfig()
    {
        // Reset to the frozen research production config (not CreateDefaults) so FrozenScalperPromotion keeps matching.
        var frozen = FrozenLiveConfigBinder.LoadFrozenResearchConfig();
        SaveOpportunityConfig(frozen);
    }

    /// <summary>
    /// Switch trading mode. Clears live candidate selection only — never cancels orders (none are placed).
    /// </summary>
    public void SetTradingMode(TradingMode mode)
    {
        lock (_gate)
        {
            if (_runtimeOptions.FrozenScalperOnly)
            {
                // Frozen Scalper Only forces OpportunityEngine; SelectiveScalper is refused.
                if (!_runtimeOptions.EnableSelectiveScalper || mode != TradingMode.OpportunityEngine)
                    mode = TradingMode.OpportunityEngine;
            }

            if (_tradingMode == mode)
                return;

            var previous = _tradingMode;
            _tradingMode = mode;
            _modeState.ActiveMode = mode;
            _modeState.LastSwitchUtc = DateTimeOffset.UtcNow;
            _modeState.ActiveCandidateId = null;
            _modeState.LastAlertCandidateId = null;
            _modeState.LastAlertUtc = null;
            _modeState.CooldownUntilUtc = null;
            RebuildEngineForActiveMode();
            _opportunityEngine.ResetLiveSelectionState();
            PersistTradingModeState();
            File.AppendAllText(
                Path.Combine(RootDirectory, "session", "mode-transitions.jsonl"),
                JsonSerializer.Serialize(new
                {
                    atUtc = DateTimeOffset.UtcNow,
                    from = previous.ToString(),
                    to = mode.ToString(),
                    configHash = _modeConfig.Research.StrategyConfigHash,
                    frozenScalperOnly = _runtimeOptions.FrozenScalperOnly,
                    note = "Live candidate selection cleared. Historical records preserved. No orders."
                }, JsonOptions) + Environment.NewLine);
        }
    }

    private void RebuildEngineForActiveMode()
    {
        if (_tradingMode == TradingMode.SelectiveScalper
            && !_runtimeOptions.FrozenScalperOnly
            && _runtimeOptions.EnableSelectiveScalper)
        {
            if (!File.Exists(SelectiveScalperConfigPath))
            {
                var bundled = SelectiveScalperConfigStore.LoadOrDefault();
                SelectiveScalperConfigStore.Save(bundled, SelectiveScalperConfigPath);
            }

            var doc = SelectiveScalperConfigStore.LoadOrDefault(SelectiveScalperConfigPath);
            _modeConfig = SelectiveScalperConfigStore.ToTradingModeConfig(doc);
            _opportunityEngine = new OpportunityEngine(
                _modeConfig.Engine,
                new CandidateEventRecorder(Path.Combine(RootDirectory, "opportunity")),
                researchStore: _researchStore,
                learning: _runtimeOptions.EnableLearning && !_runtimeOptions.FrozenScalperOnly
                    ? new LearningEngine(Path.Combine(RootDirectory, "learning"))
                    : null);
        }
        else
        {
            _tradingMode = TradingMode.OpportunityEngine;
            _modeConfig = SelectiveScalperConfigStore.BuildOpportunityEngineMode(_opportunityConfig);
            _opportunityEngine = new OpportunityEngine(
                _opportunityConfig,
                new CandidateEventRecorder(Path.Combine(RootDirectory, "opportunity")),
                researchStore: _researchStore,
                learning: _runtimeOptions.EnableLearning && !_runtimeOptions.FrozenScalperOnly
                    ? new LearningEngine(Path.Combine(RootDirectory, "learning"))
                    : null);
        }

        _modeState.ActiveMode = _tradingMode;
        // Publish frozen engine hash as the strategy identity when frozen-only; keep mode wrapper separate.
        _modeState.ActiveConfigHash = _runtimeOptions.FrozenScalperOnly
            ? FrozenLiveDebugConstants.FrozenConfigHash
            : _modeConfig.Research.StrategyConfigHash;
        _modeState.ActiveModeVersion = _modeConfig.ModeVersion;
    }

    private void LoadTradingModeState()
    {
        try
        {
            if (!File.Exists(TradingModeStatePath)) return;
            var loaded = JsonSerializer.Deserialize<TradingModeState>(
                File.ReadAllText(TradingModeStatePath), JsonOptions);
            if (loaded is null) return;
            _modeState = loaded;
            _tradingMode = loaded.ActiveMode;
        }
        catch
        {
            /* keep defaults */
        }
    }

    private void PersistTradingModeState()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(TradingModeStatePath)!);
        File.WriteAllText(TradingModeStatePath, JsonSerializer.Serialize(_modeState, JsonOptions));
    }

    private string OpportunityConfigPath => Path.Combine(RootDirectory, "opportunity", "engine-config.json");
    private string SelectiveScalperConfigPath => Path.Combine(RootDirectory, "opportunity", "selective-scalper.json");
    private string TradingModeStatePath => Path.Combine(RootDirectory, "opportunity", "trading-mode-state.json");

    public SessionReviewStore SessionReview => _sessionReview;

    public void BindNinjaTraderTransport(Func<ExecutionCommandMessage, Task> sendAsync)
    {
        var nt = new NinjaTraderSimExecutionAdapter(sendAsync);
        _executionAdapter.BindNinjaTrader(nt);
    }

    public void OnBridgePipeConnected()
    {
        _autonomousExecution.OnBridgeReconnect();
        _executionAdapter.NinjaTrader?.OnPipeConnected();
        // Emergency Stop locks NT automation until cleared. After Host restart (Disarmed)
        // or any non-emergency arming state, clear the NT lock so Sim can re-arm.
        if (_autonomousExecution.ArmingState is not ArmingState.EmergencyStopped)
            _executionAdapter.NinjaTrader?.RequestClearAutomationLock();
    }

    public void OnBridgePipeDisconnected()
    {
        _autonomousExecution.OnBridgeDisconnect();
        _executionAdapter.NinjaTrader?.OnPipeDisconnected();
    }

    public void HandleExecutionEvent(BridgeExecutionEventMessage evt)
    {
        _executionAdapter.NinjaTrader?.ApplyEvent(evt);

        if (string.Equals(evt.Type, "bridgeHealth", StringComparison.OrdinalIgnoreCase))
        {
            _latestBridgePerformance = new BridgePerformanceInfo
            {
                Health = evt.Health,
                DegradeReason = evt.DegradeReason,
                CriticalDepth = evt.CriticalDepth,
                CriticalCapacity = evt.CriticalCapacity,
                ReplaceableDepth = evt.ReplaceableDepth,
                ReplaceableCapacity = evt.ReplaceableCapacity,
                CriticalProduced = evt.CriticalProduced,
                CriticalSent = evt.CriticalSent,
                CriticalDropped = evt.CriticalDropped,
                ReplaceableProduced = evt.ReplaceableProduced,
                ReplaceableSent = evt.ReplaceableSent,
                ReplaceableCoalesced = evt.ReplaceableCoalesced,
                ReplaceableDropped = evt.ReplaceableDropped,
                CallbackP95Ms = evt.CallbackP95Ms,
                WriteP95Ms = evt.WriteP95Ms,
                ManagedMemoryBytes = evt.ManagedMemoryBytes,
                WorkerCount = evt.WorkerCount,
                ActiveSubscriptions = evt.ActiveSubscriptions,
                DuplicateSubscriptionWarning = evt.DuplicateSubscriptionWarning,
                UpdatedAtUtc = evt.SentAtUtc == default ? DateTimeOffset.UtcNow : evt.SentAtUtc
            };
            _autonomousExecution.UpdateBridgePerformance(new BridgePerformanceSnapshot
            {
                Health = _latestBridgePerformance.Health,
                DegradeReason = _latestBridgePerformance.DegradeReason,
                CriticalDepth = _latestBridgePerformance.CriticalDepth,
                CriticalCapacity = _latestBridgePerformance.CriticalCapacity,
                ReplaceableDepth = _latestBridgePerformance.ReplaceableDepth,
                ReplaceableCapacity = _latestBridgePerformance.ReplaceableCapacity,
                CriticalProduced = _latestBridgePerformance.CriticalProduced,
                CriticalSent = _latestBridgePerformance.CriticalSent,
                CriticalDropped = _latestBridgePerformance.CriticalDropped,
                ReplaceableProduced = _latestBridgePerformance.ReplaceableProduced,
                ReplaceableSent = _latestBridgePerformance.ReplaceableSent,
                ReplaceableCoalesced = _latestBridgePerformance.ReplaceableCoalesced,
                ReplaceableDropped = _latestBridgePerformance.ReplaceableDropped,
                CallbackP95Ms = _latestBridgePerformance.CallbackP95Ms,
                WriteP95Ms = _latestBridgePerformance.WriteP95Ms,
                ManagedMemoryBytes = _latestBridgePerformance.ManagedMemoryBytes,
                WorkerCount = _latestBridgePerformance.WorkerCount,
                ActiveSubscriptions = _latestBridgePerformance.ActiveSubscriptions,
                DuplicateSubscriptionWarning = _latestBridgePerformance.DuplicateSubscriptionWarning,
                UpdatedAtUtc = _latestBridgePerformance.UpdatedAtUtc
            });
        }

        var nt = _executionAdapter.NinjaTrader;
        if (nt is not null && evt.Type is "accountSnapshot" or "bridgeHealth" or "connectionUpdate" or "positionUpdate")
        {
            _autonomousExecution.ApplyAdapterAuthState(
                connected: nt.IsConnected,
                providerVerified: nt.ProviderVerified,
                allowlisted: nt.Allowlisted,
                reconciled: nt.Reconciled,
                automationLocked: nt.AutomationLocked,
                bridgePipeHealth: nt.BridgePipeHealth);
        }
    }

    public BridgePerformanceInfo? LatestBridgePerformance => _latestBridgePerformance;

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
        }

        if (!string.IsNullOrWhiteSpace(settings.TradingMode)
            && TradingModeCatalog.TryParse(settings.TradingMode, out var requested)
            && requested != ActiveTradingMode)
        {
            if (FrozenScalperOnly && requested != TradingMode.OpportunityEngine)
            {
                // Ignore UI mode mutations away from OpportunityEngine.
            }
            else
            {
                SetTradingMode(requested);
            }
        }

        lock (_gate)
        {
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
    public string? TradingMode { get; set; }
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

        // Infer point value when bridge did not send it (MNQ/NQ conventions).
        context.PointValue ??= FuturesPointValues.DollarsPerPoint(snapshot.Market.Instrument) switch
        {
            <= 0 => null,
            var pv => pv
        };

        // Run Opportunity Engine (deterministic patterns) before risk sizing uses stop distance.
        OpportunityEngineSnapshot? opportunitySnap = null;
        if (!string.Equals(snapshot.Source, "mock", StringComparison.OrdinalIgnoreCase))
        {
            var tradingMode = platform.FrozenScalperOnly
                ? TradingMode.OpportunityEngine
                : platform.ActiveTradingMode;
            var modeConfig = platform.ActiveModeConfig;
            var modeState = platform.ModeRuntimeState;
            var oppConfig = tradingMode == TradingMode.SelectiveScalper && !platform.FrozenScalperOnly
                ? modeConfig.Engine
                : platform.OpportunityConfig;
            if (platform.Activation.ExplicitlyEnabled)
                oppConfig.NewsPolicy = NewsPolicy.BlockIfUnknown;
            else
                oppConfig.NewsPolicy = NewsPolicy.Informational;

            var evalCtx = OpportunitySnapshotMapper.BuildContext(
                snapshot,
                oppConfig,
                news.Status,
                news.Explanation,
                dataStale,
                guidanceAllowed,
                validationStatus,
                nowUtc,
                platform.FrozenScalperOnly
                    ? Array.Empty<EdgeGuard.Opportunity.Research.PatternResearchProfile>()
                    : TradingModeCatalog.LoadProfilesForMode(tradingMode),
                tradingMode,
                modeConfig,
                modeState,
                frozenScalperOnly: platform.FrozenScalperOnly);
            opportunitySnap = platform.Opportunity.Evaluate(evalCtx);

            FrozenScalperOnlyPipeline.Result? frozenResult = null;
            if (platform.FrozenScalperOnly)
            {
                var barUtc = evalCtx.LatestCompleted1mEndUtc ?? nowUtc;
                var instrument = snapshot.Market.Instrument;
                var positionBefore = platform.OnePosition.Peek(instrument);
                string? signalId = null;
                decimal? publicationFillPrice = null;
                // ResearchRunner order: decide/open while prior occupancy still blocks this bar,
                // then resolve exits (no same-bar re-entry after close).
                frozenResult = FrozenScalperOnlyPipeline.Select(
                    opportunitySnap, evalCtx, platform.RuntimeOptions, platform.OnePosition);
                opportunitySnap = frozenResult.Snapshot;
                if (frozenResult.Published
                    && frozenResult.Selected is { Status: OpportunityStatus.ReadyCandidate } published)
                {
                    signalId = platform.FrozenOnePositionRecorder.CreateSignalId(published, evalCtx, barUtc);
                    var confirmationClose = evalCtx.LatestCompleted1mClose;
                    if (confirmationClose is not null)
                    {
                        var slip = FuturesPointValues.TicksToPoints(platform.Opportunity.Config.SlippageTicks);
                        publicationFillPrice = published.Direction == OpportunityDirection.Long
                            ? confirmationClose.Value + slip
                            : confirmationClose.Value - slip;
                    }
                    var opened = platform.OnePosition.TryOpen(
                        instrument,
                        barUtc,
                        barsHeld: platform.Opportunity.Config.SetupExpiryBars,
                        structureKey: signalId,
                        direction: published.Direction.ToString(),
                        entry: publicationFillPrice,
                        stop: published.Levels.StopReference,
                        target: published.Levels.Target1);
                    if (opened && signalId is not null)
                    {
                        try
                        {
                            platform.AutonomousExecution.OnPublication(new FrozenPublicationEvent
                            {
                                SignalId = signalId,
                                CandidateId = published.Id,
                                Instrument = instrument ?? "MNQ",
                                Direction = published.Direction.ToString(),
                                SignalUtc = barUtc,
                                SourceBarUtc = evalCtx.LatestCompleted1mEndUtc,
                                Entry = publicationFillPrice ?? published.Levels.TriggerPrice ?? published.Levels.EntryZoneLow,
                                Stop = published.Levels.StopReference,
                                Target1 = published.Levels.Target1,
                                Target2 = published.Levels.Target2,
                                RiskPoints = published.Risk.RiskPoints,
                                ProfileHash = FrozenLiveDebugConstants.FrozenProfileHash,
                                ConfigHash = FrozenLiveDebugConstants.FrozenConfigHash
                            });
                        }
                        catch { /* never break frozen publication path */ }
                    }
                }
                // Resolve only positions opened on earlier bars (match ResearchOutcome fill-bar skip).
                platform.OnePosition.ResolveAgainstBar(
                    instrument,
                    barUtc,
                    evalCtx.LatestCompleted1mHigh ?? evalCtx.Last ?? 0m,
                    evalCtx.LatestCompleted1mLow ?? evalCtx.Last ?? 0m,
                    platform.Opportunity.Config.SetupExpiryBars,
                    resolveOpenedOnThisBar: false);
                platform.OnePosition.AdvanceTo(barUtc);
                var positionAfter = platform.OnePosition.Peek(instrument);
                try
                {
                    platform.FunnelRecorder.RecordBar(
                        evalCtx.LatestCompleted1mEndUtc,
                        frozenResult,
                        evalCtx,
                        instrument);
                    platform.FrozenOnePositionRecorder.RecordBar(
                        evalCtx.LatestCompleted1mEndUtc,
                        frozenResult,
                        evalCtx,
                        instrument,
                        positionBefore,
                        positionAfter,
                        snapshot.Context?.LatestCompletedConfirmation1mEndUtc,
                        signalId,
                        publicationFillPrice);
                }
                catch { /* never break live path */ }
            }

            var researchSummary = platform.RuntimeOptions.EnableExtendedAnalytics
                                  && !platform.FrozenScalperOnly
                                  && platform.ResearchIntelligence is not null
                ? BuildResearchSummary(platform.ResearchIntelligence)
                : null;
            context.Opportunity = OpportunitySnapshotMapper.ToWire(opportunitySnap, researchSummary);
            if (platform.FrozenScalperOnly && context.Opportunity is not null)
            {
                var active = platform.OnePosition.Peek(snapshot.Market.Instrument);
                context.Opportunity.StrategyName = FrozenOnePositionLiveRecorder.StrategyName;
                context.Opportunity.SignalBook = FrozenOnePositionLiveRecorder.BookName;
                context.Opportunity.ActiveSimulatedPositions = active is null ? 0 : 1;
                context.Opportunity.CurrentPositionState = active is null
                    ? "FLAT"
                    : $"{active.Direction} active since {active.EntryUtc:o}";
                context.Opportunity.PublishedSignalsToday = platform.FrozenOnePositionRecorder.PublishedToday;
                context.Opportunity.DataFreshness = frozenResult?.RejectionStage is "data" or "mnq-coverage" or "mes-coverage"
                    ? "DEGRADED"
                    : "HEALTHY";
                context.Opportunity.SealedTradeCount = FrozenOnePositionLiveRecorder.SealedTrades;
                context.Opportunity.SealedNqNet = FrozenOnePositionLiveRecorder.SealedNqNet;
                context.Opportunity.SealedMnqNet = FrozenOnePositionLiveRecorder.SealedMnqNet;
                context.Opportunity.SealedDateRange = FrozenOnePositionLiveRecorder.SealedDateRange;
            }

            try
            {
                var sh = snapshot.Context?.SeriesHealth;
                // Primary MNQ series gate data-health / auto-disarm.
                // Confirmation (MES) health is a strategy filter (MES_CONFIRMATION_*), not a hard
                // data-unhealthy signal — ConfM1=error previously false-disarmed Armed sessions
                // while MNQ M1/M5/M15 stayed healthy (observed 2026-07-17 13:40 PT).
                bool dataHealthy;
                if (sh is null)
                {
                    // Context still loading / L1-only frames: do not treat as unhealthy.
                    dataHealthy = !dataStale;
                }
                else
                {
                    dataHealthy =
                        string.Equals(sh.M1, "healthy", StringComparison.OrdinalIgnoreCase)
                        && string.Equals(sh.M5, "healthy", StringComparison.OrdinalIgnoreCase)
                        && string.Equals(sh.M15, "healthy", StringComparison.OrdinalIgnoreCase);
                    if (snapshot.Context?.ContextReady == false)
                        dataHealthy = false;
                }

                var bridgeConnected = string.Equals(snapshot.Connection?.State, "live", StringComparison.OrdinalIgnoreCase)
                                      || string.Equals(snapshot.Connection?.State, "connected", StringComparison.OrdinalIgnoreCase)
                                      || snapshot.Bridge?.Running == true
                                      || (platform.ExecutionAdapter.NinjaTrader?.IsConnected ?? false)
                                      || platform.ExecutionAdapter.IsConnected;
                var nt = platform.ExecutionAdapter.NinjaTrader;
                platform.AutonomousExecution.OnExternalState(new ObservedExternalState
                {
                    BridgeConnected = bridgeConnected,
                    DataHealthy = dataHealthy,
                    BridgePipeHealth = nt?.BridgePipeHealth,
                    ProviderVerified = nt?.ProviderVerified ?? false,
                    Allowlisted = nt?.Allowlisted ?? false,
                    Reconciled = nt?.Reconciled ?? false,
                    AutomationLocked = nt?.AutomationLocked ?? false,
                    ObservedPosition = snapshot.Risk?.Position,
                    ObservedQuantity = snapshot.Risk?.Quantity,
                    WorkingOrderCount = snapshot.Risk?.WorkingOrderCount ?? 0,
                    EffectiveMarketTimeUtc = snapshot.Context?.EffectiveMarketTimeUtc,
                    LastPriceTimeUtc = snapshot.Market?.MarketDataTimeUtc,
                    Last = snapshot.Market?.Last,
                    Bid = snapshot.Market?.Bid,
                    Ask = snapshot.Market?.Ask,
                    AccountName = snapshot.Risk?.AccountName,
                    HostBridgeClockSkew = snapshot.SentAtUtc is { } sent
                        ? DateTimeOffset.UtcNow - sent
                        : null
                });
                if (evalCtx.LatestCompleted1mEndUtc is { } barEnd
                    && evalCtx.LatestCompleted1mHigh is { } hi
                    && evalCtx.LatestCompleted1mLow is { } lo
                    && evalCtx.LatestCompleted1mClose is { } cl)
                {
                    platform.AutonomousExecution.OnBar(new BarQuote
                    {
                        BarUtc = barEnd,
                        High = hi,
                        Low = lo,
                        Close = cl
                    });
                }

                var autoSnap = platform.AutonomousExecution.GetSnapshot();
                context.AutonomousExecution = new AutonomousExecutionInfo
                {
                    Mode = autoSnap.Mode.ToString(),
                    ArmingState = autoSnap.ArmingState.ToString(),
                    SelectedAccount = autoSnap.SelectedAccount,
                    SelectedInstrument = autoSnap.SelectedInstrument,
                    Quantity = autoSnap.Quantity,
                    FrozenHashOk = autoSnap.FrozenHashOk,
                    ProfileHash = autoSnap.ProfileHash,
                    ConfigHash = autoSnap.ConfigHash,
                    BridgeHealth = autoSnap.BridgeHealth,
                    DataFreshness = autoSnap.DataFreshness,
                    PositionState = autoSnap.PositionState,
                    WorkingEntry = autoSnap.WorkingEntry,
                    WorkingStop = autoSnap.WorkingStop,
                    WorkingTarget = autoSnap.WorkingTarget,
                    DailyPnl = autoSnap.DailyPnl,
                    RemainingBotRisk = autoSnap.RemainingBotRisk,
                    CompletedTrades = autoSnap.CompletedTrades,
                    ConsecutiveLosses = autoSnap.ConsecutiveLosses,
                    CutoffCountdown = autoSnap.CutoffCountdown,
                    UseSessionCutoff = autoSnap.UseSessionCutoff,
                    CutoffOverrideEligible = autoSnap.CutoffOverrideEligible,
                    CutoffOverrideActive = autoSnap.CutoffOverrideActive,
                    LastCommandId = autoSnap.LastCommandId,
                    LastRejectionOrLockReason = autoSnap.LastRejectionOrLockReason,
                    FeatureEnabled = autoSnap.FeatureEnabled,
                    AllowedSimAccounts = platform.AutonomousExecution.Options.AllowedSimAccountNames.ToList(),
                    AdapterKind = autoSnap.AdapterKind.ToString(),
                    AdapterLabel = autoSnap.AdapterLabel,
                    ProviderVerified = autoSnap.ProviderVerified,
                    Allowlisted = autoSnap.Allowlisted,
                    Reconciled = autoSnap.Reconciled,
                    AutomationLocked = autoSnap.AutomationLocked,
                    AuthoritativePosition = autoSnap.AuthoritativePosition,
                    BridgePerformance = platform.LatestBridgePerformance,
                    UpdatedAtUtc = autoSnap.UpdatedUtc
                };
            }
            catch { /* never break live path */ }

            if (!platform.FrozenScalperOnly && platform.RuntimeOptions.EnableExtendedAnalytics)
                AttachEdgeSuggestions(platform, context.Opportunity);

            // Frozen Scalper live debug — bar capture + per-bar evaluation funnel (no orders / no forward evidence).
            try
            {
                var seriesRefs = (snapshot.Context?.Series ?? [])
                    .Select(s => new SeriesDiagnosticsRef
                    {
                        SeriesKey = s.SeriesKey,
                        InstrumentFullName = s.InstrumentFullName,
                        Health = s.Health,
                        LatestCompletedBarUtc = s.LatestCompletedBarUtc
                            ?? (string.Equals(s.SeriesKey, "confirmation1m", StringComparison.OrdinalIgnoreCase)
                                ? snapshot.Context?.LatestCompletedConfirmation1mEndUtc
                                : string.Equals(s.SeriesKey, "primary1m", StringComparison.OrdinalIgnoreCase)
                                    ? snapshot.Context?.LatestCompleted1mEndUtc
                                    : null),
                        Open = s.LatestCompletedOpen
                            ?? (string.Equals(s.SeriesKey, "confirmation1m", StringComparison.OrdinalIgnoreCase)
                                ? snapshot.Context?.LatestCompletedConfirmation1mOpen : null),
                        High = s.LatestCompletedHigh
                            ?? (string.Equals(s.SeriesKey, "confirmation1m", StringComparison.OrdinalIgnoreCase)
                                ? snapshot.Context?.LatestCompletedConfirmation1mHigh
                                : string.Equals(s.SeriesKey, "primary1m", StringComparison.OrdinalIgnoreCase)
                                    ? snapshot.Context?.LatestCompleted1mHigh : null),
                        Low = s.LatestCompletedLow
                            ?? (string.Equals(s.SeriesKey, "confirmation1m", StringComparison.OrdinalIgnoreCase)
                                ? snapshot.Context?.LatestCompletedConfirmation1mLow
                                : string.Equals(s.SeriesKey, "primary1m", StringComparison.OrdinalIgnoreCase)
                                    ? snapshot.Context?.LatestCompleted1mLow : null),
                        Close = s.LatestCompletedClose
                            ?? (string.Equals(s.SeriesKey, "confirmation1m", StringComparison.OrdinalIgnoreCase)
                                ? snapshot.Context?.LatestCompletedConfirmation1mClose
                                : string.Equals(s.SeriesKey, "primary1m", StringComparison.OrdinalIgnoreCase)
                                    ? snapshot.Context?.LatestCompleted1mClose : null)
                    })
                    .ToList();
                if (snapshot.Context?.LatestCompletedConfirmation1mEndUtc is not null
                    && seriesRefs.All(s => !string.Equals(s.SeriesKey, "confirmation1m", StringComparison.OrdinalIgnoreCase)))
                {
                    seriesRefs.Add(new SeriesDiagnosticsRef
                    {
                        SeriesKey = "confirmation1m",
                        InstrumentFullName = snapshot.Context.ConfirmationInstrument,
                        Health = snapshot.Context.SeriesHealth?.ConfM1,
                        LatestCompletedBarUtc = snapshot.Context.LatestCompletedConfirmation1mEndUtc,
                        Open = snapshot.Context.LatestCompletedConfirmation1mOpen,
                        High = snapshot.Context.LatestCompletedConfirmation1mHigh,
                        Low = snapshot.Context.LatestCompletedConfirmation1mLow,
                        Close = snapshot.Context.LatestCompletedConfirmation1mClose
                    });
                }
                platform.FrozenLiveDebug.Observe(
                    opportunitySnap,
                    evalCtx,
                    snapshot.Market.Instrument,
                    dataHealthy: !dataStale,
                    connectionState: dataStale ? "stale" : "live",
                    runtimeConfigHash: oppConfig.ComputeConfigurationHash(),
                    series: seriesRefs);
            }
            catch
            {
                /* never break live path for frozen-live-debug */
            }

            // Forward Proof — disabled unless explicitly enabled outside FrozenScalperOnly.
            if (platform.ForwardProof is not null
                && (platform.RuntimeOptions.EnableForwardSelectiveTracker
                    || platform.RuntimeOptions.EnableForwardIntradayTracker)
                && !platform.FrozenScalperOnly)
            {
                try
                {
                    platform.ForwardProof.Observe(
                        opportunitySnap,
                        snapshot.Market.Instrument ?? "MNQ",
                        dataHealthy: !dataStale,
                        bridgeLive: !dataStale,
                        feedLatency: null,
                        buildHash: ForwardProofConstants.SchemaVersion);
                }
                catch { /* never break live path */ }
            }

            if (platform.LiveResearch is not null
                && platform.RuntimeOptions.EnableResearchOpportunityTracker
                && !platform.FrozenScalperOnly)
            {
                try
                {
                    platform.LiveResearch.Observe(
                        opportunitySnap,
                        snapshot.Market.Instrument ?? "MNQ",
                        dataHealthy: !dataStale,
                        buildHash: LiveResearchOpportunityConstants.SchemaVersion);
                }
                catch { /* never break live path */ }
            }

            if (platform.OrderFlowRecorder is not null
                && platform.RuntimeOptions.EnableOrderFlowRecorder
                && !platform.FrozenScalperOnly)
            {
                try
                {
                    var canon = snapshot.Market.Instrument ?? "MNQ";
                    platform.OrderFlowRecorder.ObserveTopOfBook(
                        sourceInstrument: canon,
                        canonical: canon.Contains("MES", StringComparison.OrdinalIgnoreCase) ? "MES" : "MNQ",
                        contractMonth: null,
                        bid: snapshot.Market.Bid,
                        ask: snapshot.Market.Ask,
                        last: snapshot.Market.Last,
                        lastTradeVolume: snapshot.Market.LastTradeVolume,
                        marketDataUtc: snapshot.Market.MarketDataTimeUtc,
                        dataHealthy: !dataStale);
                }
                catch { /* never break live path */ }
            }

            if (platform.ActiveScalperRecorder is not null
                && platform.ActiveScalperEngine is not null
                && platform.RuntimeOptions.EnableActiveScalper
                && !platform.FrozenScalperOnly)
            {
                try
                {
                    var recv = DateTimeOffset.UtcNow;
                    var inst = snapshot.Market.Instrument ?? "MNQ";
                    platform.ActiveScalperRecorder.ObserveQuote(new ActiveScalperQuoteEvent
                    {
                        Instrument = inst,
                        BidPrice = snapshot.Market.Bid,
                        AskPrice = snapshot.Market.Ask,
                        BidSize = snapshot.Market.BidSize,
                        AskSize = snapshot.Market.AskSize,
                        ReceiveTimestampUtc = recv,
                        SourceTimestampUtc = snapshot.Market.MarketDataTimeUtc,
                        SequenceNumber = snapshot.Sequence
                    });
                    platform.ActiveScalperEngine.OnQuote(new ActiveScalperQuoteEvent
                    {
                        Instrument = inst,
                        BidPrice = snapshot.Market.Bid,
                        AskPrice = snapshot.Market.Ask,
                        BidSize = snapshot.Market.BidSize,
                        AskSize = snapshot.Market.AskSize,
                        ReceiveTimestampUtc = recv,
                        SourceTimestampUtc = snapshot.Market.MarketDataTimeUtc,
                        SequenceNumber = snapshot.Sequence
                    });
                    if (snapshot.Market.Last is not null && snapshot.Market.LastTradeVolume is > 0)
                    {
                        var tr = new ActiveScalperTradeEvent
                        {
                            Instrument = inst,
                            LastPrice = snapshot.Market.Last.Value,
                            TradeSize = snapshot.Market.LastTradeVolume.Value,
                            ExchangeTimestampUtc = snapshot.Market.MarketDataTimeUtc,
                            ReceiveTimestampUtc = recv,
                            LocalSequence = snapshot.Sequence,
                            Side = TradeSideKind.Unknown
                        };
                        platform.ActiveScalperRecorder.ObserveTrade(tr);
                        platform.ActiveScalperEngine.OnTrade(tr);
                    }
                }
                catch { /* never break live path */ }
            }

            var best = opportunitySnap.Best;
            var focus = opportunitySnap.ObservedFocus ?? best;
            if (focus is { Status: OpportunityStatus.ReadyCandidate or OpportunityStatus.TriggerPending or OpportunityStatus.Building })
                context.CandidateObserved = true;
            if (best?.Levels.StopReference is not null && best.Levels.TriggerPrice is not null)
                context.StopDistancePoints ??= Math.Abs(best.Levels.TriggerPrice.Value - best.Levels.StopReference.Value);

            context.TechnicalEvidence =
            [
                ..(focus?.CompletedConditions.Select(c => "pass:" + c) ?? []),
                ..(focus?.MissingConditions.Select(c => "missing:" + c) ?? []),
                ..(focus?.BlockingReasons.Select(c => "blocker:" + c) ?? []),
                ..(focus?.Score.Lines.Select(l => $"score:{l.Category}={l.Earned}/{l.Max}") ?? []),
                OpportunityScoreBreakdown.Disclaimer
            ];
        }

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

        // Legacy TCP pullback still runs as technical evidence supplement when opportunity is empty.
        if (opportunitySnap?.Best is null)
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

        snapshot.Decision.State = decision.ProtocolDecisionState;
        // Overlay opportunity primary label only when core gates already allow a trade-context state.
        // Do not replace DATA LOADING / ANALYTICS UNAVAILABLE / STALE / OFFLINE / SETUP ELIGIBLE.
        if (opportunitySnap is not null
            && decision.State is LiveDecisionState.ContextActive
                or LiveDecisionState.Wait
                or LiveDecisionState.CandidateObserved)
        {
            snapshot.Decision.Headline = opportunitySnap.PrimaryStatusLabel;
            var focus = opportunitySnap.Best ?? opportunitySnap.ObservedFocus;
            snapshot.Decision.Explanation =
                opportunitySnap.Decision?.WhyNoTrade is { Length: > 0 } why
                    ? why
                    : focus?.Explanation
                      ?? "No research-supported opportunity ranked from the current completed-bar context.";
            snapshot.Decision.WhatToWaitFor =
                opportunitySnap.Decision?.WaitingMissing is { Count: > 0 } missing
                    ? missing
                    : focus?.MissingConditions ?? decision.WhatIsMissing;
            if (focus?.BlockingReasons is { Count: > 0 })
                snapshot.Decision.Blockers = focus.BlockingReasons;
            else
                snapshot.Decision.Blockers = decision.Blockers.Count > 0 ? decision.Blockers : blockers;
        }
        else
        {
            snapshot.Decision.Headline = decision.Headline;
            snapshot.Decision.Explanation = decision.Explanation;
            snapshot.Decision.WhatToWaitFor = decision.WhatIsMissing;
            snapshot.Decision.Blockers = decision.Blockers.Count > 0 ? decision.Blockers : blockers;
        }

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

    private static void AttachEdgeSuggestions(PlatformServices platform, OpportunityContextInfo? opportunity)
    {
        if (opportunity?.Decision is null) return;
        var learning = platform.Opportunity.Learning;
        if (learning is null) return;
        try
        {
            var suggestions = EdgeDiscovery.Discover(learning.ReadAll(), "VwapReclaim")
                .Take(5)
                .Select(s => s.Suggestion)
                .ToList();
            if (suggestions.Count > 0)
                opportunity.Decision.EdgeSuggestions = suggestions;
        }
        catch
        {
            // Learning/edge discovery is advisory — never break live enrichment.
        }
    }

    private static ResearchIntelligenceSummaryInfo BuildResearchSummary(ResearchStore store)
    {
        var all = store.GetAll();
        var metrics = ResearchAggregator.Aggregate(all);
        var cohorts = ResearchAggregator.ByPatternDirection(all);
        string? range = null;
        if (all.Count > 0)
        {
            var min = all.Min(c => c.CreatedUtc);
            var max = all.Max(c => c.CreatedUtc);
            range = $"{min:yyyy-MM-dd} – {max:yyyy-MM-dd}";
        }

        return new ResearchIntelligenceSummaryInfo
        {
            RecordedCandidates = metrics.CandidateCount,
            HypotheticalFills = metrics.FillCount,
            ResolvedOutcomes = metrics.ResolvedCount,
            AmbiguousOutcomes = metrics.AmbiguousCount,
            InvalidRecords = metrics.InvalidCount,
            DateRange = range,
            SampleStatus = metrics.SampleStatus.ToString(),
            Disclaimer = metrics.Disclaimer,
            PatternSummaries = cohorts.Take(24).Select(c => new ResearchPatternSummaryInfo
            {
                PatternId = c.Key.PatternId,
                Direction = c.Key.Direction,
                Candidates = c.Metrics.CandidateCount,
                Fills = c.Metrics.FillCount,
                AverageR = c.Metrics.AverageR,
                MedianR = c.Metrics.MedianR,
                Target1Rate = c.Metrics.Target1HitRate,
                StopRate = c.Metrics.StopHitRate,
                SampleStatus = c.Metrics.SampleStatus.ToString()
            }).ToList()
        };
    }
}
