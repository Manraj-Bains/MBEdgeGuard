using EdgeGuard.Opportunity.FrozenLiveDebug;

namespace EdgeGuard.Opportunity.AutonomousExecution;

public static class SessionCutoffClock
{
    private static readonly TimeZoneInfo Central = ResolveCentral();

    public static string TradingDayId(DateTimeOffset utc) =>
        TimeZoneInfo.ConvertTime(utc, Central).ToString("yyyy-MM-dd");

    public static DateTimeOffset CutoffUtc(AutonomousExecutionOptions options, DateTimeOffset nowUtc)
    {
        var local = TimeZoneInfo.ConvertTime(nowUtc, Central);
        var cutoffLocal = new DateTime(local.Year, local.Month, local.Day,
            options.SessionCutoffHourCt, options.SessionCutoffMinuteCt, 0,
            DateTimeKind.Unspecified);
        cutoffLocal = cutoffLocal.AddMinutes(-Math.Abs(options.SessionCutoffBufferMinutes));
        return TimeZoneInfo.ConvertTimeToUtc(cutoffLocal, Central);
    }

    public static bool IsPastCutoff(AutonomousExecutionOptions options, DateTimeOffset nowUtc) =>
        nowUtc >= CutoffUtc(options, nowUtc);

    public static string Countdown(AutonomousExecutionOptions options, DateTimeOffset nowUtc)
    {
        var remaining = CutoffUtc(options, nowUtc) - nowUtc;
        if (remaining <= TimeSpan.Zero) return "CUTOFF";
        return remaining.ToString(@"hh\:mm\:ss");
    }

    private static TimeZoneInfo ResolveCentral()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Central Standard Time"); }
        catch
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById("America/Chicago"); }
            catch { return TimeZoneInfo.Utc; }
        }
    }
}

public static class SessionCutoffOverride
{
    public const string RequiredAccount = "Sim101";

    public static bool IsEligible(
        AutonomousExecutionOptions options,
        ObservedExternalState external,
        AdapterAccountSnapshot account)
    {
        return options.Mode == ExecutionMode.SimOnly
               && options.AdapterKind == ExecutionAdapterKind.NinjaTraderSim
               && string.Equals(options.SelectedAccount, RequiredAccount, StringComparison.Ordinal)
               && string.Equals(account.Account, RequiredAccount, StringComparison.Ordinal)
               && options.AllowedSimAccountNames.Any(a =>
                   string.Equals(a, RequiredAccount, StringComparison.Ordinal))
               && account.IsSimulation
               && external.ProviderVerified
               && external.Allowlisted;
    }

    public static bool IsActive(
        AutonomousExecutionOptions options,
        ObservedExternalState external,
        AdapterAccountSnapshot account) =>
        !options.UseSessionCutoff && IsEligible(options, external, account);
}

public static class ExecutionEligibilityGate
{
    public static (bool Ok, string? Reason) Evaluate(
        FrozenPublicationEvent pub,
        AutonomousExecutionOptions options,
        ExecutedKeyStore keys,
        AdapterAccountSnapshot account,
        DateTimeOffset nowUtc)
    {
        if (!options.FeatureEnabled || options.Mode == ExecutionMode.Disabled)
            return (false, "EXECUTION_DISABLED");

        if (options.Mode != ExecutionMode.SimOnly)
            return (false, "LIVE_MODE_NOT_SUPPORTED");

        if (!string.Equals(pub.ProfileHash, options.ExpectedProfileHash, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(pub.ConfigHash, options.ExpectedConfigHash, StringComparison.OrdinalIgnoreCase))
            return (false, "FROZEN_HASH_MISMATCH");

        if (!InstrumentMatches(pub.Instrument, options.InstrumentFilter))
            return (false, "WRONG_INSTRUMENT");

        if (!account.IsSimulation)
            return (false, "LIVE_ACCOUNT_REJECTED");

        if (!options.AllowedSimAccountNames.Any(a =>
                string.Equals(a, account.Account, StringComparison.OrdinalIgnoreCase)))
            return (false, "ACCOUNT_NOT_ALLOWLISTED");

        if (!string.Equals(account.Account, options.SelectedAccount, StringComparison.OrdinalIgnoreCase))
            return (false, "WRONG_ACCOUNT");

        var age = (nowUtc - pub.SignalUtc).TotalSeconds;
        if (age > options.MaxCandidateAgeSeconds || age < -5)
            return (false, "STALE_CANDIDATE");

        if (pub.Entry is null or <= 0 || pub.Stop is null or <= 0 || pub.Target1 is null or <= 0)
            return (false, "INVALID_LEVELS");

        var isLong = string.Equals(pub.Direction, "Long", StringComparison.OrdinalIgnoreCase);
        var isShort = string.Equals(pub.Direction, "Short", StringComparison.OrdinalIgnoreCase);
        if (!isLong && !isShort)
            return (false, "INVALID_DIRECTION");

        if (isLong && !(pub.Stop < pub.Entry && pub.Target1 > pub.Entry))
            return (false, "INVALID_PRICE_RELATIONSHIP");
        if (isShort && !(pub.Stop > pub.Entry && pub.Target1 < pub.Entry))
            return (false, "INVALID_PRICE_RELATIONSHIP");

        if (options.Quantity < 1)
            return (false, "INVALID_QUANTITY");

        if (account.Position.Side != PositionSide.Flat || account.Position.Quantity != 0)
            return (false, "ACCOUNT_NOT_FLAT");

        if (account.WorkingOrders.Count > 0)
            return (false, "WORKING_ORDERS_EXIST");

        var key = ExecutionKeyFactory.Create(pub);
        if (keys.Contains(key) || keys.Contains(pub.SignalId))
            return (false, "DUPLICATE_CANDIDATE");

        return (true, null);
    }

    public static bool InstrumentMatches(string instrument, string filter)
    {
        if (string.IsNullOrWhiteSpace(instrument) || string.IsNullOrWhiteSpace(filter))
            return false;
        return instrument.Contains(filter, StringComparison.OrdinalIgnoreCase);
    }
}

public static class AutonomousRiskGate
{
    public static (bool Ok, string? Reason, decimal RemainingRisk) Evaluate(
        AutonomousExecutionOptions options,
        RiskDayState day,
        FrozenPublicationEvent? pub,
        DateTimeOffset nowUtc,
        bool cutoffOverrideAuthorized = false)
    {
        if (day.UnresolvedIncident)
            return (false, "UNRESOLVED_INCIDENT", 0m);

        if (day.Locked)
            return (false, day.LockReason ?? "RISK_LOCKED", 0m);

        if (SessionCutoffClock.IsPastCutoff(options, nowUtc)
            && (options.UseSessionCutoff || !cutoffOverrideAuthorized))
            return (false, "SESSION_CUTOFF", 0m);

        if (day.CompletedTrades >= options.DailyCompletedTradeCap)
            return (false, "DAILY_TRADE_CAP", 0m);

        if (day.ConsecutiveLosses >= options.ConsecutiveLossLock)
            return (false, "CONSECUTIVE_LOSS_LOCK", 0m);

        var remaining = options.DailyBotLossLimitUsd + day.RealizedPnlUsd;
        if (remaining <= 0)
            return (false, "DAILY_LOSS_LIMIT", 0m);

        if (pub?.RiskPoints is { } riskPts)
        {
            var worstCase = riskPts * options.PointValueMnq * options.Quantity;
            if (worstCase > remaining)
                return (false, "WORST_CASE_EXCEEDS_REMAINING_RISK", remaining);
        }

        return (true, null, remaining);
    }
}

public sealed class ArmingStateMachine
{
    private readonly ArmingStateStore _store;
    private readonly AutonomousAuditLog _audit;

    public ArmingStateMachine(ArmingStateStore store, AutonomousAuditLog audit)
    {
        _store = store;
        _audit = audit;
    }

    public ArmingState State => _store.Current;
    public string? LastReason => _store.LastReason;

    public (bool Ok, string Reason) TryArm(
        AutonomousExecutionOptions options,
        ObservedExternalState external,
        AdapterAccountSnapshot account,
        RiskDayState day)
    {
        if (!options.FeatureEnabled)
            return Fail("FEATURE_DISABLED");
        if (options.Mode != ExecutionMode.SimOnly)
            return Fail("MODE_NOT_SIM_ONLY");
        if (_store.Current is ArmingState.EmergencyStopped)
            return Fail("EMERGENCY_STOPPED");
        if (_store.Current is ArmingState.Locked)
            return Fail("LOCKED");

        _store.Transition(ArmingState.ArmingChecks, "preflight");
        _audit.Write("preflight", new { phase = "start" });

        if (!external.BridgeConnected)
            return Fail("BRIDGE_DISCONNECTED");
        if (!external.DataHealthy)
            return Fail("DATA_UNHEALTHY");
        if (!account.Connected)
            return Fail("ADAPTER_DISCONNECTED");
        if (!account.IsSimulation)
            return Fail("LIVE_ACCOUNT_REJECTED");
        if (!options.AllowedSimAccountNames.Any(a =>
                string.Equals(a, options.SelectedAccount, StringComparison.OrdinalIgnoreCase)))
            return Fail("ACCOUNT_NOT_ALLOWLISTED");
        if (!string.Equals(account.Account, options.SelectedAccount, StringComparison.OrdinalIgnoreCase))
            return Fail("WRONG_ACCOUNT");
        if (!ExecutionEligibilityGate.InstrumentMatches(
                external.AccountName is null ? options.InstrumentFilter : options.InstrumentFilter,
                options.InstrumentFilter))
        {
            /* instrument filter self-check always true; keep for clarity */
        }
        if (!string.Equals(options.ExpectedConfigHash, FrozenLiveDebugConstants.FrozenConfigHash, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(options.ExpectedProfileHash, FrozenLiveDebugConstants.FrozenProfileHash, StringComparison.OrdinalIgnoreCase))
            return Fail("FROZEN_HASH_MISMATCH");
        if (account.Position.Side != PositionSide.Flat && account.Position.Quantity != 0)
            return Fail("POSITION_OPEN");
        if (account.WorkingOrders.Count > 0)
            return Fail("WORKING_ORDERS_EXIST");
        if (IsExternalUnmanaged(external, account))
            return Fail("EXTERNAL_POSITION_OR_ORDERS");
        if (external.HostBridgeClockSkew is { } skew
            && Math.Abs(skew.TotalSeconds) > options.MaxHostBridgeClockSkewSeconds)
            return Fail("CLOCK_SKEW");
        if (day.UnresolvedIncident)
            return Fail("UNRESOLVED_INCIDENT");
        if (day.Locked)
            return Fail(day.LockReason ?? "RISK_LOCKED");
        var cutoffOverrideActive = SessionCutoffOverride.IsActive(options, external, account);
        if (SessionCutoffClock.IsPastCutoff(options, DateTimeOffset.UtcNow)
            && !cutoffOverrideActive)
            return Fail("SESSION_CUTOFF");

        if (options.AdapterKind == ExecutionAdapterKind.NinjaTraderSim)
        {
            if (!external.ProviderVerified)
                return Fail("PROVIDER_NOT_VERIFIED");
            if (!external.Allowlisted)
                return Fail("ACCOUNT_NOT_ALLOWLISTED");
            if (!string.Equals(external.BridgePipeHealth, "Healthy", StringComparison.OrdinalIgnoreCase))
                return Fail("BRIDGE_PIPE_UNHEALTHY");
            if (!external.Reconciled)
                return Fail("NOT_RECONCILED");
            if (external.AutomationLocked)
                return Fail("AUTOMATION_LOCKED");
        }

        _store.Transition(ArmingState.Armed, "preflight_ok");
        _audit.Write("arm", new { state = "Armed" });
        return (true, "ARMED");
    }

    public void Disarm(string reason)
    {
        if (_store.Current is ArmingState.EmergencyStopped)
            return;
        _store.Transition(ArmingState.Disarmed, reason);
        _audit.Write("disarm", new { reason });
    }

    /// <summary>
    /// Operator flatten / Clear lock: leave EmergencyStopped or Locked and return to Disarmed.
    /// </summary>
    public bool AcknowledgeAndDisarm(string reason)
    {
        if (_store.Current is ArmingState.Disarmed)
        {
            _audit.Write("lock_cleared", new { reason, already = "Disarmed" });
            return true;
        }

        _store.Transition(ArmingState.Disarmed, reason);
        _audit.Write("lock_cleared", new { reason });
        return true;
    }

    public void Lock(string reason)
    {
        _store.Transition(ArmingState.Locked, reason);
        _audit.Write("risk_lock", new { reason });
    }

    public void EmergencyStop(string reason)
    {
        _store.Transition(ArmingState.EmergencyStopped, reason);
        _audit.Write("emergency_stop", new { reason });
    }

    public bool ClearLockIfSafe(RiskDayState day, AdapterAccountSnapshot account)
    {
        if (_store.Current is not (ArmingState.Locked or ArmingState.EmergencyStopped))
            return _store.Current == ArmingState.Disarmed;
        if (day.UnresolvedIncident) return false;
        if (account.Position.Side != PositionSide.Flat) return false;
        if (account.WorkingOrders.Count > 0) return false;
        return AcknowledgeAndDisarm("lock_cleared");
    }

    private (bool Ok, string Reason) Fail(string reason)
    {
        _store.Transition(ArmingState.Disarmed, reason);
        _audit.Write("preflight", new { ok = false, reason });
        return (false, reason);
    }

    private static bool IsExternalUnmanaged(ObservedExternalState external, AdapterAccountSnapshot account)
    {
        var ntHasPos = !string.IsNullOrWhiteSpace(external.ObservedPosition)
                       && !string.Equals(external.ObservedPosition, "flat", StringComparison.OrdinalIgnoreCase)
                       && (external.ObservedQuantity ?? 0) != 0;
        // SIM adapter position is authoritative for paper; NT non-flat while SIM flat is external.
        if (ntHasPos && account.Position.Side == PositionSide.Flat)
            return true;
        if (external.WorkingOrderCount > 0 && account.WorkingOrders.Count == 0 && account.Position.Side == PositionSide.Flat)
            return true;
        return false;
    }
}
