using System.Globalization;
using EdgeGuard.Analytics;

namespace EdgeGuard.Opportunity.FrozenLiveDebug;

/// <summary>
/// Observes live Opportunity Engine evaluations and persists bar + frozen evaluation records.
/// Uses <see cref="FrozenEvaluationClassifier"/> for live/replay parity.
/// </summary>
public sealed class FrozenLiveDebugTracker
{
    private static readonly object Sync = new();
    private FrozenLiveDebugSession? _session;
    private bool _enabled = true;
    private int _expectedMes;
    private int _alignedMes;
    private int _missingMes;
    private int _staleMes;
    private int _exactMin;
    private int _priorMin;
    private int _unavailable;
    private int? _maxMesAge;
    private DateTimeOffset? _lastBarCursorStallWriteUtc;

    public FrozenLiveDebugSession? ActiveSession
    {
        get { lock (Sync) return _session; }
    }

    public bool Enabled
    {
        get { lock (Sync) return _enabled; }
        set { lock (Sync) _enabled = value; }
    }

    public FrozenLiveDebugSession Start(string? sessionId = null)
    {
        lock (Sync)
        {
            _session?.Stop();
            _session = new FrozenLiveDebugSession(sessionId ?? FrozenLiveDebugConstants.NewSessionId());
            _session.RecordConnection("session_start", state: "active");
            _expectedMes = _alignedMes = _missingMes = _staleMes = _exactMin = _priorMin = _unavailable = 0;
            _maxMesAge = null;
            _enabled = true;
            return _session;
        }
    }

    public void Stop()
    {
        lock (Sync)
        {
            if (_session is null) return;
            _session.RecordConnection("session_stop", state: "stopped");
            _session.Stop();
            _session = null;
        }
    }

    public object Status()
    {
        lock (Sync)
        {
            return new
            {
                schemaVersion = FrozenLiveDebugConstants.SchemaVersion,
                enabled = _enabled,
                active = _session is not null,
                sessionId = _session?.SessionId,
                path = _session?.DirectoryPath,
                counters = _session?.Counters,
                frozenProfileHash = FrozenLiveDebugConstants.FrozenProfileHash,
                frozenConfigHash = FrozenLiveDebugConstants.FrozenConfigHash,
                note = "Diagnostic only. No broker orders. No forward evidence writes."
            };
        }
    }

    /// <summary>
    /// Called from SnapshotDecisionEnricher after OpportunityEngine.Evaluate.
    /// </summary>
    public void Observe(
        OpportunityEngineSnapshot snap,
        OpportunityEvaluationContext evalCtx,
        string? instrument,
        bool dataHealthy,
        string? connectionState,
        string runtimeConfigHash,
        IReadOnlyList<SeriesDiagnosticsRef>? series = null)
    {
        if (!_enabled) return;

        lock (Sync)
        {
            _session ??= Start();
            var session = _session;
            session.Counters.ConnectionState = connectionState ?? (dataHealthy ? "connected" : "stale");
            session.Counters.MnqContract = instrument;
            session.Counters.SessionStatus = "all-sessions-eligible";

            var barUtc = evalCtx.LatestCompleted1mEndUtc;
            var mesInfo = ResolveMes(series, barUtc, evalCtx, evalCtx.EffectiveMarketTimeUtc);

            var captured = session.TryCaptureMnqBar(new CapturedBarInput
            {
                Instrument = instrument,
                EndUtc = barUtc,
                ExchangeTimestampUtc = evalCtx.EffectiveMarketTimeUtc,
                TradingDate = barUtc?.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Session = "all",
                High = evalCtx.LatestCompleted1mHigh,
                Low = evalCtx.LatestCompleted1mLow,
                Close = evalCtx.LatestCompleted1mClose,
                Open = null,
                Volume = null,
                IsHistorical = false,
                Source = "bridge-snapshot",
                ConnectionState = connectionState,
                Vwap = evalCtx.Vwap,
                Atr1 = evalCtx.Atr1,
                Atr5 = evalCtx.Atr5,
                Atr15 = evalCtx.Atr15,
                TrendEfficiency15m = evalCtx.TrendEfficiency15m,
                VwapCrossings = evalCtx.VwapCrossings,
                Last = evalCtx.Last,
                ConfirmationAgreement = evalCtx.ConfirmationAgreement.ToString(),
                RangeHigh5m = evalCtx.RangeHigh5m,
                RangeLow5m = evalCtx.RangeLow5m,
                SwingHigh5m = evalCtx.SwingHigh5m,
                SwingLow5m = evalCtx.SwingLow5m,
                Direction1m = evalCtx.Direction1m.ToString(),
                Direction5m = evalCtx.Direction5m.ToString(),
                Direction15m = evalCtx.Direction15m.ToString(),
                Activity = evalCtx.Activity.ToString(),
                Condition = evalCtx.Condition.ToString(),
                SeriesHealth1m = evalCtx.SeriesHealth1m,
                SeriesHealth5m = evalCtx.SeriesHealth5m,
                SeriesHealth15m = evalCtx.SeriesHealth15m,
                SeriesHealthConf1m = evalCtx.SeriesHealthConf1m ?? mesInfo.Health,
                ContextReady = evalCtx.ContextReady,
                TickSize = evalCtx.TickSize,
                PointValue = evalCtx.PointValue,
                EffectiveMarketTimeUtc = evalCtx.EffectiveMarketTimeUtc,
                ConfigHash = runtimeConfigHash,
                MesLatestCompletedBarUtc = mesInfo.EndUtc,
                MesCoverageState = mesInfo.CoverageState,
                MesAgeSeconds = mesInfo.AgeSeconds,
                ConfirmationUsingExactMinute = mesInfo.ExactMinute,
                ConfirmationUsingPriorMinute = mesInfo.PriorMinute
            });

            if (!captured)
            {
                MaybeRecordBarCursorStall(session, evalCtx);
                return;
            }

            // Authoritative MES capture: confirmation1m LatestCompletedBarUtc (+ OHLC when on wire).
            _expectedMes++;
            if (mesInfo.EndUtc is not null)
            {
                session.TryCaptureMesBar(new CapturedBarInput
                {
                    Instrument = mesInfo.Instrument ?? "MES",
                    EndUtc = mesInfo.EndUtc,
                    ConfirmationAgreement = evalCtx.ConfirmationAgreement.ToString(),
                    Source = mesInfo.HasOhlc ? "confirmation1m-ohlc" : "confirmation1m-timestamp",
                    Close = mesInfo.Close,
                    High = mesInfo.High,
                    Low = mesInfo.Low,
                    Open = mesInfo.Open,
                    SeriesHealthConf1m = mesInfo.Health,
                    MesCoverageState = mesInfo.CoverageState,
                    MesAgeSeconds = mesInfo.AgeSeconds
                });
                session.Counters.MesContract = mesInfo.Instrument ?? "MES";
                session.Counters.LastMesBarUtc = mesInfo.EndUtc;
            }
            // Do not fabricate MES bars from MNQ EndUtc when confirmation timestamp is missing.

            if (mesInfo.ExactMinute) { _alignedMes++; _exactMin++; }
            else if (mesInfo.PriorMinute) { _alignedMes++; _priorMin++; }
            else if (mesInfo.CoverageState == FrozenLiveDebugConstants.MesState.StaleMes) _staleMes++;
            else if (mesInfo.CoverageState == FrozenLiveDebugConstants.MesState.MissingMes
                     || mesInfo.CoverageState == FrozenLiveDebugConstants.MesState.ConfirmationAgreementOnly
                     || mesInfo.EndUtc is null)
            {
                if (evalCtx.ConfirmationAgreement == ConfirmationAgreement.Unavailable) _unavailable++;
                else _missingMes++;
            }
            else if (mesInfo.CoverageState == FrozenLiveDebugConstants.MesState.MisalignedMes
                     || mesInfo.CoverageState == FrozenLiveDebugConstants.MesState.MnqCompletedBarLagging)
                _missingMes++; // coverage gap — not MES stale

            if (mesInfo.AgeSeconds is int age)
                _maxMesAge = _maxMesAge is null ? age : Math.Max(_maxMesAge.Value, age);

            var coverageState = ComputeOverallCoverageState(mesInfo, evalCtx);
            session.UpdateMesCoverage(
                _expectedMes, session.Counters.CompletedMesBars, _alignedMes, _missingMes, _staleMes,
                _maxMesAge, _exactMin, _priorMin, _unavailable, coverageState);

            foreach (var dir in new[] { OpportunityDirection.Long, OpportunityDirection.Short })
            {
                var rec = FrozenEvaluationClassifier.Classify(new FrozenEvaluationClassifier.Input
                {
                    Snap = snap,
                    Ctx = evalCtx,
                    Direction = dir,
                    RuntimeConfigHash = runtimeConfigHash,
                    DataHealthy = dataHealthy,
                    MesBarUtc = mesInfo.EndUtc,
                    MesHealth = mesInfo.Health,
                    MesCoverageState = mesInfo.CoverageState,
                    MesAgeSeconds = mesInfo.AgeSeconds,
                    ConfirmationUsingExactMinute = mesInfo.ExactMinute,
                    ConfirmationUsingPriorMinute = mesInfo.PriorMinute,
                    TimestampUtc = barUtc
                });
                session.RecordEvaluation(rec);
            }
        }
    }

    private void MaybeRecordBarCursorStall(FrozenLiveDebugSession session, OpportunityEvaluationContext evalCtx)
    {
        var market = evalCtx.EffectiveMarketTimeUtc;
        if (market is null) return;

        var last = session.Counters.LastMnqBarUtc ?? evalCtx.LatestCompleted1mEndUtc;
        if (last is null) return;
        if (market.Value - last.Value <= TimeSpan.FromMinutes(2)) return;

        var now = DateTimeOffset.UtcNow;
        if (_lastBarCursorStallWriteUtc is { } prev && now - prev < TimeSpan.FromMinutes(1))
            return;

        _lastBarCursorStallWriteUtc = now;
        session.RecordBarCursorStall(
            last,
            market,
            $"market advanced {(market.Value - last.Value).TotalMinutes:F1}m past last MNQ EndUtc without new capture");
    }

    private static string ComputeOverallCoverageState(MesResolution mes, OpportunityEvaluationContext ctx)
    {
        if (mes.CoverageState == FrozenLiveDebugConstants.MesState.MnqCompletedBarLagging)
            return FrozenLiveDebugConstants.MesState.MnqCompletedBarLagging;
        if (string.Equals(ctx.SeriesHealthConf1m, "stale", StringComparison.OrdinalIgnoreCase)
            || mes.CoverageState == FrozenLiveDebugConstants.MesState.StaleMes)
            return FrozenLiveDebugConstants.MesState.StaleMes;
        if (mes.ExactMinute || mes.PriorMinute)
            return FrozenLiveDebugConstants.MesState.Healthy;
        if (mes.EndUtc is null && ctx.ConfirmationAgreement != ConfirmationAgreement.Unavailable)
            return FrozenLiveDebugConstants.MesState.ConfirmationAgreementOnly;
        if (ctx.ConfirmationAgreement == ConfirmationAgreement.Unavailable)
            return FrozenLiveDebugConstants.MesState.MissingMes;
        if (mes.CoverageState == FrozenLiveDebugConstants.MesState.MisalignedMes)
            return FrozenLiveDebugConstants.MesState.MisalignedMes;
        return FrozenLiveDebugConstants.MesState.DegradedMesCoverage;
    }

    private static MesResolution ResolveMes(
        IReadOnlyList<SeriesDiagnosticsRef>? series,
        DateTimeOffset? mnqBarUtc,
        OpportunityEvaluationContext ctx,
        DateTimeOffset? effectiveMarketTimeUtc = null)
    {
        var conf = series?.FirstOrDefault(s =>
            string.Equals(s.SeriesKey, "confirmation1m", StringComparison.OrdinalIgnoreCase));

        var end = conf?.LatestCompletedBarUtc;
        var health = conf?.Health ?? ctx.SeriesHealthConf1m;
        var instrument = conf?.InstrumentFullName;
        var hasOhlc = conf?.Close is not null || conf?.High is not null;

        var aligned = FrozenMesAlignment.Resolve(
            mnqBarUtc, end, health, effectiveMarketTimeUtc ?? ctx.EffectiveMarketTimeUtc);

        return new MesResolution
        {
            EndUtc = end,
            Health = health,
            Instrument = instrument,
            CoverageState = aligned.CoverageState,
            AgeSeconds = aligned.AgeSeconds,
            ExactMinute = aligned.ExactMinute,
            PriorMinute = aligned.PriorMinute,
            HasOhlc = hasOhlc,
            Open = conf?.Open,
            High = conf?.High,
            Low = conf?.Low,
            Close = conf?.Close,
            MnqLagBehindMarketSeconds = aligned.MnqLagBehindMarketSeconds
        };
    }

    private sealed class MesResolution
    {
        public DateTimeOffset? EndUtc { get; init; }
        public string? Health { get; init; }
        public string? Instrument { get; init; }
        public string CoverageState { get; init; } = FrozenLiveDebugConstants.MesState.MissingMes;
        public int? AgeSeconds { get; init; }
        public bool ExactMinute { get; init; }
        public bool PriorMinute { get; init; }
        public bool HasOhlc { get; init; }
        public decimal? Open { get; init; }
        public decimal? High { get; init; }
        public decimal? Low { get; init; }
        public decimal? Close { get; init; }
        public int? MnqLagBehindMarketSeconds { get; init; }
    }
}

/// <summary>Lightweight series diagnostics passed from Host without taking a Protocol dependency.</summary>
public sealed class SeriesDiagnosticsRef
{
    public string? SeriesKey { get; init; }
    public string? InstrumentFullName { get; init; }
    public string? Health { get; init; }
    public DateTimeOffset? LatestCompletedBarUtc { get; init; }
    public decimal? Open { get; init; }
    public decimal? High { get; init; }
    public decimal? Low { get; init; }
    public decimal? Close { get; init; }
}
