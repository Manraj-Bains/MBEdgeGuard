using EdgeGuard.Opportunity.FrozenLiveDebug;

namespace EdgeGuard.Opportunity.AutonomousExecution;

/// <summary>
/// Orchestrates frozen publication → eligibility → arming/risk → SIM adapter lifecycle.
/// Idempotent on signal/execution keys. Never auto-rearms after restart.
/// </summary>
public sealed class ExecutionCoordinator
{
    private readonly object _gate = new();
    private readonly AutonomousExecutionOptions _options;
    private readonly IExecutionAdapter _adapter;
    private readonly ExecutedKeyStore _keys;
    private readonly RiskDayStateStore _risk;
    private readonly ArmingStateMachine _arming;
    private readonly AutonomousAuditLog _audit;
    private readonly string _root;

    private string? _activeCommandId;
    private string? _activeSignalId;
    private string? _entryOrderId;
    private string? _stopOrderId;
    private string? _targetOrderId;
    private string? _ocoGroupId;
    private decimal? _entryFillPrice;
    private int _entryFillQty;
    private string? _lastRejection;
    private DateTimeOffset? _lastBarUtc;
    private string _activeInstrument = "MNQ";
    private ObservedExternalState _external = new();
    private BridgePerformanceSnapshot? _bridgePerformance;

    private bool _awaitingEntryFill;
    private DateTimeOffset? _entrySubmittedUtc;
    private DateTimeOffset? _protectionSubmittedUtc;
    private bool _awaitingStopConfirm;
    private ExecutionCommand? _pendingCommand;

    public ExecutionCoordinator(
        AutonomousExecutionOptions options,
        IExecutionAdapter adapter,
        string? rootDirectory = null)
    {
        _options = options;
        AutonomousExecutionOptions.Sanitize(_options);
        // Supervised cutoff bypass is runtime-only and never survives Host startup.
        _options.UseSessionCutoff = true;
        _adapter = adapter;
        _root = rootDirectory ?? AutonomousExecutionOptions.RootDirectory();
        Directory.CreateDirectory(_root);
        _keys = new ExecutedKeyStore(_root);
        _risk = new RiskDayStateStore(_root);
        _audit = new AutonomousAuditLog(_root);
        _arming = new ArmingStateMachine(new ArmingStateStore(_root), _audit);

        _adapter.SetTickSize(_options.TickSize);
        _adapter.OrderUpdated += OnOrderUpdated;
        _adapter.ExecutionUpdated += OnExecutionUpdated;
        _adapter.ConnectionChanged += OnConnectionChanged;

        AutonomousExecutionOptions.TrySave(_options, Path.Combine(_root, AutonomousExecutionOptions.FileName));
        _audit.Write("coordinator_started", new
        {
            mode = _options.Mode.ToString(),
            featureEnabled = _options.FeatureEnabled,
            arming = _arming.State.ToString(),
            adapter = _adapter.AdapterName,
            normalCutoffEnabled = true,
            cutoffOverrideActive = false,
            cutoffResetReason = "startup"
        });
    }

    public AutonomousExecutionOptions Options => _options;
    public IExecutionAdapter Adapter => _adapter;
    public ArmingState ArmingState => _arming.State;
    public string RootDirectory => _root;

    public AutonomousExecutionSnapshot GetSnapshot()
    {
        lock (_gate)
        {
            var day = _risk.Snapshot();
            var account = SafeAccount();
            var working = account.WorkingOrders;
            string? Fmt(AdapterOrder? o) =>
                o is null ? null : $"{o.Role} {o.State} qty={o.Quantity} px={o.LimitPrice ?? o.StopPrice}";

            return new AutonomousExecutionSnapshot
            {
                Mode = _options.Mode,
                AdapterKind = _options.AdapterKind,
                AdapterLabel = ResolveAdapterLabel(),
                ArmingState = _arming.State,
                SelectedAccount = _options.SelectedAccount,
                SelectedInstrument = _options.InstrumentFilter,
                Quantity = _options.Quantity,
                FrozenHashOk =
                    string.Equals(_options.ExpectedConfigHash, FrozenLiveDebugConstants.FrozenConfigHash, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(_options.ExpectedProfileHash, FrozenLiveDebugConstants.FrozenProfileHash, StringComparison.OrdinalIgnoreCase),
                ProfileHash = _options.ExpectedProfileHash,
                ConfigHash = _options.ExpectedConfigHash,
                ProviderVerified = _external.ProviderVerified || account.IsSimulation,
                Allowlisted = _external.Allowlisted,
                Reconciled = _external.Reconciled,
                AutomationLocked = _external.AutomationLocked,
                AuthoritativePosition = $"{account.Position.Side} x{account.Position.Quantity}",
                BridgePerformance = _bridgePerformance,
                BridgeHealth = _external.BridgePipeHealth ?? (_external.BridgeConnected ? "connected" : "disconnected"),
                DataFreshness = _external.DataHealthy ? "healthy" : "degraded",
                PositionState = $"{account.Position.Side} x{account.Position.Quantity}",
                WorkingEntry = Fmt(working.FirstOrDefault(o => o.Role == OrderRole.Entry)),
                WorkingStop = Fmt(working.FirstOrDefault(o => o.Role == OrderRole.Stop)),
                WorkingTarget = Fmt(working.FirstOrDefault(o => o.Role == OrderRole.Target)),
                DailyPnl = day.RealizedPnlUsd,
                RemainingBotRisk = Math.Max(0, _options.DailyBotLossLimitUsd + day.RealizedPnlUsd),
                CompletedTrades = day.CompletedTrades,
                ConsecutiveLosses = day.ConsecutiveLosses,
                CutoffCountdown = _options.UseSessionCutoff
                    ? SessionCutoffClock.Countdown(_options, DateTimeOffset.UtcNow)
                    : "OVERRIDE",
                UseSessionCutoff = _options.UseSessionCutoff,
                CutoffOverrideEligible = SessionCutoffOverride.IsEligible(_options, _external, account),
                CutoffOverrideActive = SessionCutoffOverride.IsActive(_options, _external, account),
                LastCommandId = _activeCommandId,
                LastRejectionOrLockReason = _lastRejection ?? _arming.LastReason ?? day.LockReason,
                FeatureEnabled = _options.FeatureEnabled,
                UpdatedUtc = DateTimeOffset.UtcNow
            };
        }
    }

    public (bool Ok, string Reason) Arm(ObservedExternalState? external = null)
    {
        lock (_gate)
        {
            if (external is not null) _external = external;
            // Reflect live adapter/pipe even if the last snapshot omitted connection.state.
            if (_adapter.IsConnected && !_external.BridgeConnected)
                _external = CloneExternal(_external, bridgeConnected: true);
            var dayId = SessionCutoffClock.TradingDayId(DateTimeOffset.UtcNow);
            _risk.EnsureTradingDay(dayId);
            var day = _risk.Snapshot();
            var account = SafeAccount();
            var result = _arming.TryArm(_options, _external, account, day);
            if (!result.Ok) _lastRejection = result.Reason;
            AuditCutoffDecisionUnlocked("arm", DateTimeOffset.UtcNow, result.Ok, result.Reason);
            return result;
        }
    }

    public void Disarm(string reason = "operator")
    {
        lock (_gate)
        {
            DisarmUnlocked(reason);
        }
    }

    public (bool Ok, string Reason) FlattenAndDisarm(string reason = "operator_flatten")
    {
        lock (_gate)
        {
            var (ok, reject) = _adapter.Flatten(_options.SelectedAccount, ResolveInstrumentLabel(), reason);
            _audit.Write("forced_flatten", new { reason, ok, reject });
            ClearActive();
            // Operator flatten acknowledges prior emergency/incident so Sim can re-arm when flat.
            _risk.SetIncident(false, null);
            _risk.SetLocked(false, null);
            _arming.AcknowledgeAndDisarm(reason);
            _lastRejection = reject ?? reason;
            return (ok, reject ?? reason);
        }
    }

    public void EmergencyStop(string reason)
    {
        lock (_gate)
        {
            _adapter.Flatten(_options.SelectedAccount, ResolveInstrumentLabel(), reason);
            ClearActive();
            _risk.SetIncident(true, reason);
            _risk.SetLocked(true, reason);
            _arming.EmergencyStop(reason);
            _lastRejection = reason;
            _audit.Write("emergency_stop", new { reason });
        }
    }

    public bool ClearLockIfSafe()
    {
        lock (_gate)
        {
            var account = SafeAccount();
            if (account.Position.Side != PositionSide.Flat || account.Position.Quantity != 0)
                return false;
            if (account.WorkingOrders.Count > 0)
                return false;

            // Explicit operator acknowledgment: clear emergency incident + risk lock when flat.
            _risk.SetIncident(false, null);
            _risk.SetLocked(false, null);
            var ok = _arming.AcknowledgeAndDisarm("operator_clear_lock");
            if (ok) _lastRejection = null;
            _audit.Write("lock_cleared", new { clearedIncident = true, ok });
            return ok;
        }
    }

    public void SetMode(ExecutionMode mode)
    {
        lock (_gate)
        {
            if (mode is not (ExecutionMode.Disabled or ExecutionMode.SimOnly))
                mode = ExecutionMode.Disabled;
            _options.Mode = mode;
            if (mode != ExecutionMode.SimOnly)
                RevokeCutoffOverrideUnlocked("mode_changed");
            if (mode == ExecutionMode.Disabled)
                DisarmUnlocked("mode_disabled");
            AutonomousExecutionOptions.TrySave(_options, Path.Combine(_root, AutonomousExecutionOptions.FileName));
            _audit.Write("mode_changed", new { mode = mode.ToString() });
        }
    }

    public void SetAccount(string account)
    {
        lock (_gate)
        {
            if (!_options.AllowedSimAccountNames.Any(a =>
                    string.Equals(a, account, StringComparison.OrdinalIgnoreCase)))
            {
                _lastRejection = "ACCOUNT_NOT_ALLOWLISTED";
                return;
            }
            _options.SelectedAccount = account;
            if (!string.Equals(account, SessionCutoffOverride.RequiredAccount, StringComparison.Ordinal))
                RevokeCutoffOverrideUnlocked("account_changed");
            AutonomousExecutionOptions.TrySave(_options, Path.Combine(_root, AutonomousExecutionOptions.FileName));
        }
    }

    public void SetAdapterKind(ExecutionAdapterKind kind)
    {
        lock (_gate)
        {
            if (kind is not (ExecutionAdapterKind.InternalPaperSim or ExecutionAdapterKind.NinjaTraderSim))
                kind = ExecutionAdapterKind.InternalPaperSim;
            _options.AdapterKind = kind;
            if (kind != ExecutionAdapterKind.NinjaTraderSim)
                RevokeCutoffOverrideUnlocked("adapter_changed");
            AutonomousExecutionOptions.Sanitize(_options);
            AutonomousExecutionOptions.TrySave(_options, Path.Combine(_root, AutonomousExecutionOptions.FileName));
            DisarmUnlocked("adapter_changed");
            _audit.Write("adapter_changed", new { adapter = kind.ToString() });
        }
    }

    public (bool Ok, string Reason) SetUseSessionCutoff(bool useSessionCutoff)
    {
        lock (_gate)
        {
            if (useSessionCutoff)
            {
                _options.UseSessionCutoff = true;
                _audit.Write("cutoff_override_changed", new
                {
                    useSessionCutoff = true,
                    normalCutoffDecision = "ENFORCED",
                    overrideDecision = "INACTIVE",
                    reason = "operator"
                });
                return (true, "SESSION_CUTOFF_ENFORCED");
            }

            var account = SafeAccount();
            if (!SessionCutoffOverride.IsEligible(_options, _external, account))
            {
                _options.UseSessionCutoff = true;
                _lastRejection = "CUTOFF_OVERRIDE_NOT_ELIGIBLE";
                _audit.Write("cutoff_override_changed", new
                {
                    useSessionCutoff = true,
                    normalCutoffDecision = "ENFORCED",
                    overrideDecision = "REJECTED",
                    reason = _lastRejection,
                    mode = _options.Mode.ToString(),
                    adapterKind = _options.AdapterKind.ToString(),
                    selectedAccount = _options.SelectedAccount,
                    account = account.Account,
                    account.IsSimulation,
                    _external.ProviderVerified,
                    _external.Allowlisted
                });
                return (false, _lastRejection);
            }

            _options.UseSessionCutoff = false;
            _audit.Write("cutoff_override_changed", new
            {
                useSessionCutoff = false,
                normalCutoffDecision = "PAST_CUTOFF_BLOCKS",
                overrideDecision = "AUTHORIZED_SIM101_BYPASS",
                reason = "operator_supervised_sim101"
            });
            return (true, "SIM101_CUTOFF_OVERRIDE_ACTIVE");
        }
    }

    public void UpdateBridgePerformance(BridgePerformanceSnapshot? performance)
    {
        lock (_gate) _bridgePerformance = performance;
    }

    public void OnBridgeReconnect()
    {
        lock (_gate)
        {
            DisarmUnlocked("bridge_reconnect");
            ClearActive();
            _awaitingEntryFill = false;
            _awaitingStopConfirm = false;
            _entrySubmittedUtc = null;
            _protectionSubmittedUtc = null;
            _pendingCommand = null;
            // Pipe is up — do not leave BridgeConnected=false or ARM fails with
            // BRIDGE_DISCONNECTED before the first enriched snapshot arrives.
            _external = CloneExternal(_external, bridgeConnected: true, dataHealthy: _external.DataHealthy);
            _audit.Write("reconnect", new { source = "bridge", action = "disarm" });
        }
    }

    public void OnBridgeDisconnect()
    {
        lock (_gate)
        {
            _external = CloneExternal(_external, bridgeConnected: false, dataHealthy: false);
        }
    }

    /// <summary>
    /// Merge NT account/auth fields without wiping snapshot-derived DataHealthy.
    /// </summary>
    public void ApplyAdapterAuthState(
        bool connected,
        bool providerVerified,
        bool allowlisted,
        bool reconciled,
        bool automationLocked,
        string? bridgePipeHealth)
    {
        lock (_gate)
        {
            _external = new ObservedExternalState
            {
                BridgeConnected = connected,
                DataHealthy = _external.DataHealthy,
                BridgePipeHealth = bridgePipeHealth ?? _external.BridgePipeHealth,
                ProviderVerified = providerVerified,
                Allowlisted = allowlisted,
                Reconciled = reconciled,
                AutomationLocked = automationLocked,
                ObservedPosition = _external.ObservedPosition,
                ObservedQuantity = _external.ObservedQuantity,
                WorkingOrderCount = _external.WorkingOrderCount,
                EffectiveMarketTimeUtc = _external.EffectiveMarketTimeUtc,
                LastPriceTimeUtc = _external.LastPriceTimeUtc,
                Last = _external.Last,
                Bid = _external.Bid,
                Ask = _external.Ask,
                AccountName = _external.AccountName,
                HostBridgeClockSkew = _external.HostBridgeClockSkew
            };
        }
    }

    private static ObservedExternalState CloneExternal(
        ObservedExternalState src,
        bool? bridgeConnected = null,
        bool? dataHealthy = null) =>
        new()
        {
            BridgeConnected = bridgeConnected ?? src.BridgeConnected,
            DataHealthy = dataHealthy ?? src.DataHealthy,
            BridgePipeHealth = src.BridgePipeHealth,
            ProviderVerified = src.ProviderVerified,
            Allowlisted = src.Allowlisted,
            Reconciled = src.Reconciled,
            AutomationLocked = src.AutomationLocked,
            ObservedPosition = src.ObservedPosition,
            ObservedQuantity = src.ObservedQuantity,
            WorkingOrderCount = src.WorkingOrderCount,
            EffectiveMarketTimeUtc = src.EffectiveMarketTimeUtc,
            LastPriceTimeUtc = src.LastPriceTimeUtc,
            Last = src.Last,
            Bid = src.Bid,
            Ask = src.Ask,
            AccountName = src.AccountName,
            HostBridgeClockSkew = src.HostBridgeClockSkew
        };

    public void OnExternalState(ObservedExternalState external)
    {
        lock (_gate)
        {
            _external = external;
            if (!_options.UseSessionCutoff
                && !SessionCutoffOverride.IsEligible(_options, _external, SafeAccount()))
            {
                RevokeCutoffOverrideUnlocked("verification_lost");
            }
            CheckAsyncTimeoutsUnlocked();
            var flat = SafeAccount().Position.Side == PositionSide.Flat;

            if ((!external.BridgeConnected || !external.DataHealthy) && flat
                && _arming.State == ArmingState.Armed)
            {
                DisarmUnlocked(!external.BridgeConnected ? "disconnect" : "stale_data");
                _audit.Write(external.BridgeConnected ? "stale_data" : "disconnect", new { whilePosition = false });
            }
            else if ((!external.BridgeConnected || !external.DataHealthy) && !flat)
            {
                _arming.Lock(!external.BridgeConnected ? "disconnect_in_position" : "stale_data_in_position");
                _risk.SetLocked(true, _arming.LastReason);
                _audit.Write(external.BridgeConnected ? "stale_data" : "disconnect", new { whilePosition = true });
            }

            // External NT position while SIM flat.
            var ntOpen = !string.IsNullOrWhiteSpace(external.ObservedPosition)
                         && !string.Equals(external.ObservedPosition, "flat", StringComparison.OrdinalIgnoreCase)
                         && (external.ObservedQuantity ?? 0) != 0;
            if (ntOpen && flat)
            {
                _lastRejection = "EXTERNAL_POSITION_DETECTED";
                _arming.Lock("EXTERNAL_POSITION_DETECTED");
                _risk.SetIncident(true, "EXTERNAL_POSITION_DETECTED");
                _risk.SetLocked(true, "EXTERNAL_POSITION_DETECTED");
                _audit.Write("external_position_detected", new { external.ObservedPosition, external.ObservedQuantity });
            }
            else if (external.WorkingOrderCount > 0 && flat && SafeAccount().WorkingOrders.Count == 0)
            {
                _lastRejection = "EXTERNAL_ORDER_DETECTED";
                _arming.Lock("EXTERNAL_ORDER_DETECTED");
                _risk.SetIncident(true, "EXTERNAL_ORDER_DETECTED");
                _audit.Write("external_order_detected", new { external.WorkingOrderCount });
            }
        }
    }

    public void OnBar(BarQuote bar)
    {
        lock (_gate)
        {
            if (_lastBarUtc is not null && bar.BarUtc <= _lastBarUtc)
                return;
            _lastBarUtc = bar.BarUtc;

            var dayId = SessionCutoffClock.TradingDayId(bar.BarUtc);
            _risk.EnsureTradingDay(dayId);

            var account = SafeAccount();
            var cutoffOverrideActive = SessionCutoffOverride.IsActive(_options, _external, account);
            if (SessionCutoffClock.IsPastCutoff(_options, bar.BarUtc)
                && !cutoffOverrideActive)
            {
                if (account.Position.Side != PositionSide.Flat)
                {
                    _adapter.Flatten(_options.SelectedAccount, ResolveInstrumentLabel(), "SESSION_CUTOFF");
                    ClearActive();
                    _audit.Write("forced_flatten", new { reason = "SESSION_CUTOFF" });
                }
                if (_arming.State == ArmingState.Armed)
                    DisarmUnlocked("SESSION_CUTOFF");
            }

            _adapter.OnBar(_options.SelectedAccount, ResolveInstrumentLabel(), bar);
            CheckAsyncTimeoutsUnlocked();
            ReconcileUnlocked();
        }
    }

    /// <summary>Handle a frozen publication. Idempotent.</summary>
    public (bool Executed, string? Reason) OnPublication(FrozenPublicationEvent pub)
    {
        lock (_gate)
        {
            _audit.Write("candidate_observed", new
            {
                pub.SignalId,
                pub.Direction,
                pub.Instrument,
                pub.Entry,
                pub.Stop,
                pub.Target1,
                pub.ConfigHash,
                arming = _arming.State.ToString()
            });

            if (!_options.FeatureEnabled || _options.Mode == ExecutionMode.Disabled)
            {
                _audit.Write("candidate_rejected_for_execution", new { reason = "EXECUTION_DISABLED", pub.SignalId });
                return (false, "EXECUTION_DISABLED");
            }

            if (_arming.State != ArmingState.Armed)
            {
                _lastRejection = "NOT_ARMED";
                _audit.Write("candidate_rejected_for_execution", new { reason = "NOT_ARMED", pub.SignalId });
                return (false, "NOT_ARMED");
            }

            var dayId = SessionCutoffClock.TradingDayId(DateTimeOffset.UtcNow);
            _risk.EnsureTradingDay(dayId);
            var day = _risk.Snapshot();
            var nowUtc = DateTimeOffset.UtcNow;
            var account = SafeAccount();
            var normalPastCutoff = SessionCutoffClock.IsPastCutoff(_options, nowUtc);
            var cutoffOverrideActive = SessionCutoffOverride.IsActive(_options, _external, account);
            var (riskOk, riskReason, _) = AutonomousRiskGate.Evaluate(
                _options, day, pub, nowUtc, cutoffOverrideActive);
            if (!riskOk)
            {
                _lastRejection = riskReason;
                if (riskReason is "DAILY_LOSS_LIMIT" or "CONSECUTIVE_LOSS_LOCK" or "DAILY_TRADE_CAP")
                {
                    _arming.Lock(riskReason!);
                    _risk.SetLocked(true, riskReason);
                }
                _audit.Write("candidate_rejected_for_execution", new
                {
                    reason = riskReason,
                    pub.SignalId,
                    normalCutoffDecision = normalPastCutoff ? "BLOCK" : "ALLOW",
                    overrideDecision = cutoffOverrideActive ? "BYPASS" : "INACTIVE"
                });
                return (false, riskReason);
            }

            var (eligOk, eligReason) = ExecutionEligibilityGate.Evaluate(
                pub, _options, _keys, account, nowUtc);
            if (!eligOk)
            {
                _lastRejection = eligReason;
                _audit.Write("candidate_rejected_for_execution", new
                {
                    reason = eligReason,
                    pub.SignalId,
                    normalCutoffDecision = normalPastCutoff ? "BLOCK" : "ALLOW",
                    overrideDecision = cutoffOverrideActive ? "AUTHORIZED_SIM101_BYPASS" : "INACTIVE"
                });
                return (false, eligReason);
            }

            if (normalPastCutoff && cutoffOverrideActive)
            {
                _audit.Write("candidate_accepted_after_cutoff", new
                {
                    pub.SignalId,
                    normalCutoffDecision = "BLOCK",
                    overrideDecision = "AUTHORIZED_SIM101_BYPASS",
                    mode = _options.Mode.ToString(),
                    adapterKind = _options.AdapterKind.ToString(),
                    account = account.Account,
                    account.IsSimulation,
                    _external.ProviderVerified,
                    _external.Allowlisted
                });
            }

            var key = ExecutionKeyFactory.Create(pub);
            // Persist key before submit to prevent restart duplicate.
            if (!_keys.TryAdd(key) || !_keys.TryAdd(pub.SignalId))
            {
                _lastRejection = "DUPLICATE_CANDIDATE";
                _audit.Write("duplicate_prevented", new { pub.SignalId, key });
                return (false, "DUPLICATE_CANDIDATE");
            }

            _activeInstrument = pub.Instrument;
            var command = new ExecutionCommand
            {
                CommandId = ExecutionKeyFactory.NewCommandId(),
                ExecutionKey = key,
                SignalId = pub.SignalId,
                Account = _options.SelectedAccount,
                Instrument = pub.Instrument,
                Direction = pub.Direction,
                Quantity = _options.Quantity,
                Entry = pub.Entry!.Value,
                Stop = pub.Stop!.Value,
                Target = pub.Target1!.Value,
                RiskPoints = pub.RiskPoints,
                ConfigHash = pub.ConfigHash,
                ProfileHash = pub.ProfileHash,
                CreatedUtc = DateTimeOffset.UtcNow,
                SourceBarUtc = pub.SourceBarUtc
            };

            _activeCommandId = command.CommandId;
            _activeSignalId = command.SignalId;
            _audit.Write("execution_command_created", new
            {
                command.CommandId,
                command.SignalId,
                command.Direction,
                command.Entry,
                command.Stop,
                command.Target,
                command.Quantity
            });

            var (entryOrder, entryReject) = _adapter.SubmitEntry(command);
            if (entryOrder is null || entryReject is not null)
            {
                _lastRejection = entryReject ?? "ENTRY_REJECTED";
                _audit.Write("order_rejected", new { role = "Entry", reason = _lastRejection, command.CommandId });
                EmergencyStopUnlocked("ENTRY_REJECTED");
                return (false, _lastRejection);
            }

            _entryOrderId = entryOrder.OrderId;
            _entryFillPrice = entryOrder.LimitPrice;
            _entryFillQty = entryOrder.FilledQuantity;
            _audit.Write("entry_submitted", new { entryOrder.OrderId, command.CommandId });

            if (entryOrder.State == OrderLifecycleState.Filled)
            {
                _audit.Write("full_fill", new
                {
                    role = "Entry",
                    price = _entryFillPrice,
                    qty = _entryFillQty,
                    command.CommandId
                });
                return EnsureProtectionUnlocked(command);
            }

            _awaitingEntryFill = true;
            _entrySubmittedUtc = DateTimeOffset.UtcNow;
            _pendingCommand = command;
            return (true, null);
        }
    }

    private (bool Executed, string? Reason) EnsureProtectionUnlocked(ExecutionCommand command)
    {
        if (_entryFillQty <= 0)
            _entryFillQty = command.Quantity;
        if (_entryFillPrice is null or <= 0)
            _entryFillPrice = command.Entry;

        _awaitingEntryFill = false;
        _pendingCommand = null;

        _ocoGroupId = "oco-" + command.CommandId;
        var (stopOrder, stopReject) = _adapter.SubmitProtectiveStop(
            command, _entryOrderId!, _entryFillQty, command.Stop, _ocoGroupId);
        if (stopOrder is null || stopReject is not null)
        {
            _lastRejection = stopReject ?? "STOP_REJECTED";
            _audit.Write("order_rejected", new { role = "Stop", reason = _lastRejection, command.CommandId });
            _adapter.Flatten(command.Account, command.Instrument, "STOP_REJECTED");
            EmergencyStopUnlocked("STOP_REJECTED");
            return (false, _lastRejection);
        }
        _stopOrderId = stopOrder.OrderId;
        _protectionSubmittedUtc = DateTimeOffset.UtcNow;
        _awaitingStopConfirm = stopOrder.State is OrderLifecycleState.Working or OrderLifecycleState.PartiallyFilled;
        _audit.Write("protective_orders_submitted", new { stop = stopOrder.OrderId });

        if (!_awaitingStopConfirm)
            _audit.Write("stop_confirmed", new { stopOrder.OrderId });

        var (targetOrder, targetReject) = _adapter.SubmitProtectiveTarget(
            command, _entryOrderId!, _entryFillQty, command.Target, _ocoGroupId);
        if (targetOrder is null || targetReject is not null)
        {
            _lastRejection = targetReject ?? "TARGET_REJECTED";
            _audit.Write("order_rejected", new { role = "Target", reason = _lastRejection, command.CommandId });
            _arming.Lock("TARGET_REJECTED");
            _risk.SetIncident(true, "TARGET_REJECTED");
            _risk.SetLocked(true, "TARGET_REJECTED");
            return (false, _lastRejection);
        }
        _targetOrderId = targetOrder.OrderId;
        _audit.Write("target_confirmed", new { targetOrder.OrderId });
        return (true, null);
    }

    private void CheckAsyncTimeoutsUnlocked()
    {
        var now = DateTimeOffset.UtcNow;
        if (_awaitingEntryFill && _entrySubmittedUtc is { } entryAt
            && (now - entryAt).TotalSeconds > _options.OrderAckTimeoutSeconds)
        {
            EmergencyStopUnlocked("ENTRY_FILL_TIMEOUT");
            return;
        }

        if (_awaitingStopConfirm && _protectionSubmittedUtc is { } protAt
            && (now - protAt).TotalSeconds > _options.ProtectiveConfirmTimeoutSeconds)
        {
            _adapter.Flatten(_options.SelectedAccount, ResolveInstrumentLabel(), "STOP_CONFIRM_TIMEOUT");
            EmergencyStopUnlocked("STOP_CONFIRM_TIMEOUT");
        }
    }

    private void OnOrderUpdated(AdapterOrder order)
    {
        lock (_gate)
        {
            if (order.Role == OrderRole.Stop
                && order.State is OrderLifecycleState.Working or OrderLifecycleState.PartiallyFilled)
            {
                _awaitingStopConfirm = false;
                _audit.Write("stop_confirmed", new { order.OrderId });
            }

            if (order.State == OrderLifecycleState.Rejected)
            {
                if (order.Role == OrderRole.Stop)
                    EmergencyStopUnlocked("STOP_REJECTED");
                else if (order.Role == OrderRole.Entry)
                    EmergencyStopUnlocked("ENTRY_REJECTED");
            }
        }
    }

    private void OnExecutionUpdated(AdapterExecution exec)
    {
        lock (_gate)
        {
            if (exec.Role == OrderRole.Entry && _awaitingEntryFill && _pendingCommand is not null)
            {
                _entryFillQty += exec.Quantity;
                _entryFillPrice = exec.Price;
                if (!string.IsNullOrEmpty(exec.OrderId))
                    _entryOrderId = exec.OrderId;

                var targetQty = _pendingCommand.Quantity;
                if (_entryFillQty >= targetQty)
                {
                    _audit.Write("full_fill", new
                    {
                        role = "Entry",
                        price = _entryFillPrice,
                        qty = _entryFillQty,
                        exec.CommandId
                    });
                    EnsureProtectionUnlocked(_pendingCommand);
                }
                else if (_entryFillQty > 0)
                {
                    _audit.Write("partial_fill", new
                    {
                        role = "Entry",
                        price = _entryFillPrice,
                        qty = _entryFillQty,
                        exec.CommandId
                    });
                    EnsureProtectionUnlocked(_pendingCommand);
                }
            }

            if (exec.Role is OrderRole.Stop or OrderRole.Target or OrderRole.Flatten)
            {
                var entry = _entryFillPrice ?? 0m;
                var pnlPoints = 0m;
                var posWasLong = string.Equals(exec.Side, "Sell", StringComparison.OrdinalIgnoreCase);
                // Exit fill: Sell closes long, Buy closes short.
                if (posWasLong)
                    pnlPoints = (exec.Price - entry) * exec.Quantity;
                else
                    pnlPoints = (entry - exec.Price) * exec.Quantity;

                var pnlUsd = pnlPoints * _options.PointValueMnq;
                // Commission assumption $5 RT (matches sealed accounting).
                pnlUsd -= 5m;
                _risk.RecordCompletedTrade(pnlUsd);
                _audit.Write("exit_filled", new
                {
                    exec.Role,
                    exec.Price,
                    exec.Quantity,
                    pnlUsd,
                    exec.CommandId
                });
                ClearActive();

                var day = _risk.Snapshot();
                if (day.RealizedPnlUsd <= -_options.DailyBotLossLimitUsd
                    || day.ConsecutiveLosses >= _options.ConsecutiveLossLock
                    || day.CompletedTrades >= _options.DailyCompletedTradeCap)
                {
                    var reason = day.RealizedPnlUsd <= -_options.DailyBotLossLimitUsd
                        ? "DAILY_LOSS_LIMIT"
                        : day.ConsecutiveLosses >= _options.ConsecutiveLossLock
                            ? "CONSECUTIVE_LOSS_LOCK"
                            : "DAILY_TRADE_CAP";
                    _arming.Lock(reason);
                    _risk.SetLocked(true, reason);
                }
            }
            _audit.Write("position_reconciled", new { exec.OrderId, exec.Role, exec.Quantity });
        }
    }

    private void OnConnectionChanged(bool connected)
    {
        lock (_gate)
        {
            var flat = SafeAccount().Position.Side == PositionSide.Flat;
            if (!connected && flat)
            {
                RevokeCutoffOverrideUnlocked("adapter_disconnect");
                DisarmUnlocked("adapter_disconnect");
                _audit.Write("disconnect", new { source = "adapter", whilePosition = false });
            }
            else if (!connected && !flat)
            {
                _arming.Lock("adapter_disconnect_in_position");
                _audit.Write("disconnect", new { source = "adapter", whilePosition = true });
            }
            else if (connected)
            {
                _audit.Write("reconnect", new { source = "adapter" });
                DisarmUnlocked("adapter_reconnect");
            }
        }
    }

    private void ReconcileUnlocked()
    {
        var account = SafeAccount();
        var pos = account.Position;
        if (pos.Side != PositionSide.Flat)
        {
            if (_entryFillQty > 0 && pos.Quantity != _entryFillQty && pos.Quantity != 0)
            {
                EmergencyStopUnlocked("QUANTITY_MISMATCH");
                return;
            }

            var hasStop = account.WorkingOrders.Any(o => o.Role == OrderRole.Stop)
                          || (!string.IsNullOrEmpty(_stopOrderId)
                              && account.WorkingOrders.Any(o => o.OrderId == _stopOrderId));
            var hasTarget = account.WorkingOrders.Any(o => o.Role == OrderRole.Target);
            // If we expect protection and both protective orders are gone while still open → flatten.
            if (_stopOrderId is not null && !hasStop && !hasTarget
                && account.WorkingOrders.All(o => o.Role != OrderRole.Stop && o.Role != OrderRole.Target))
            {
                // Double-check via adapter raw working list
                var working = _adapter.GetWorkingOrders(_options.SelectedAccount, ResolveInstrumentLabel());
                if (working.All(o => o.Role is not (OrderRole.Stop or OrderRole.Target)))
                {
                    _audit.Write("protective_disappeared", new { });
                    _adapter.Flatten(_options.SelectedAccount, ResolveInstrumentLabel(), "PROTECTIVE_DISAPPEARED");
                    EmergencyStopUnlocked("PROTECTIVE_DISAPPEARED");
                }
            }
        }
    }

    private void EmergencyStopUnlocked(string reason)
    {
        _adapter.Flatten(_options.SelectedAccount, ResolveInstrumentLabel(), reason);
        ClearActive();
        _risk.SetIncident(true, reason);
        _risk.SetLocked(true, reason);
        _arming.EmergencyStop(reason);
        _lastRejection = reason;
        _audit.Write("emergency_stop", new { reason });
    }

    private void DisarmUnlocked(string reason)
    {
        _arming.Disarm(reason);
        _lastRejection = reason;
        AuditCutoffDecisionUnlocked("disarm", DateTimeOffset.UtcNow, true, reason);
    }

    private void RevokeCutoffOverrideUnlocked(string reason)
    {
        if (_options.UseSessionCutoff)
            return;

        _options.UseSessionCutoff = true;
        _audit.Write("cutoff_override_changed", new
        {
            useSessionCutoff = true,
            normalCutoffDecision = "ENFORCED",
            overrideDecision = "REVOKED",
            reason
        });
    }

    private void AuditCutoffDecisionUnlocked(
        string operation,
        DateTimeOffset nowUtc,
        bool ok,
        string reason)
    {
        var account = SafeAccount();
        var normalPastCutoff = SessionCutoffClock.IsPastCutoff(_options, nowUtc);
        var overrideEligible = SessionCutoffOverride.IsEligible(_options, _external, account);
        var overrideActive = SessionCutoffOverride.IsActive(_options, _external, account);
        _audit.Write(operation + "_cutoff_decision", new
        {
            ok,
            reason,
            normalCutoffDecision = normalPastCutoff ? "BLOCK" : "ALLOW",
            overrideDecision = overrideActive
                ? "AUTHORIZED_SIM101_BYPASS"
                : overrideEligible ? "ELIGIBLE_INACTIVE" : "NOT_ELIGIBLE",
            _options.UseSessionCutoff,
            account = account.Account,
            account.IsSimulation
        });
    }

    private void ClearActive()
    {
        _activeCommandId = null;
        _activeSignalId = null;
        _entryOrderId = null;
        _stopOrderId = null;
        _targetOrderId = null;
        _ocoGroupId = null;
        _entryFillPrice = null;
        _entryFillQty = 0;
        _awaitingEntryFill = false;
        _awaitingStopConfirm = false;
        _entrySubmittedUtc = null;
        _protectionSubmittedUtc = null;
        _pendingCommand = null;
    }

    private string ResolveAdapterLabel() =>
        _options.AdapterKind switch
        {
            ExecutionAdapterKind.NinjaTraderSim => "NINJATRADER SIM101",
            _ => "INTERNAL PAPER SIM"
        };

    private AdapterAccountSnapshot SafeAccount()
    {
        try
        {
            return _adapter.GetAccountSnapshot(_options.SelectedAccount, ResolveInstrumentLabel());
        }
        catch
        {
            return new AdapterAccountSnapshot
            {
                Account = _options.SelectedAccount,
                IsSimulation = true,
                Connected = false,
                Position = new AdapterPosition
                {
                    Account = _options.SelectedAccount,
                    Instrument = ResolveInstrumentLabel(),
                    Side = PositionSide.Flat,
                    Quantity = 0
                }
            };
        }
    }

    private string ResolveInstrumentLabel() =>
        string.IsNullOrWhiteSpace(_activeInstrument) ? _options.InstrumentFilter : _activeInstrument;
}
