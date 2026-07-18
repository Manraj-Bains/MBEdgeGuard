using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EdgeGuard.Opportunity.FrozenLiveDebug;

/// <summary>
/// Append-only session capture for Frozen Scalper live observability.
/// Writes under %LOCALAPPDATA%\MBEdgeGuard\frozen-live-debug\v1\&lt;session-id&gt;\
/// </summary>
public sealed class FrozenLiveDebugSession
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly JsonSerializerOptions JsonPretty = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object _gate = new();
    private readonly string _dir;
    private DateTimeOffset? _lastMnqBarUtc;
    private DateTimeOffset? _lastMesBarUtc;
    private int _mnqSeq;
    private int _mesSeq;
    private int _evalSeq;
    private int _warmupBarsSeen;

    public string SessionId { get; }
    public string DirectoryPath => _dir;
    public PipelineCounters Counters { get; } = new();

    public FrozenLiveDebugSession(string sessionId)
    {
        SessionId = sessionId;
        _dir = FrozenLiveDebugConstants.SessionDir(sessionId);
        Directory.CreateDirectory(_dir);
        TouchFiles();
        WriteManifest(started: true);
        WriteActivePointer();
    }

    public static FrozenLiveDebugSession? TryResumeActive()
    {
        try
        {
            if (!File.Exists(FrozenLiveDebugConstants.ActiveSessionPointer)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(FrozenLiveDebugConstants.ActiveSessionPointer));
            if (!doc.RootElement.TryGetProperty("sessionId", out var idEl)) return null;
            var id = idEl.GetString();
            if (string.IsNullOrWhiteSpace(id)) return null;
            if (!doc.RootElement.TryGetProperty("active", out var a) || !a.GetBoolean()) return null;
            var dir = FrozenLiveDebugConstants.SessionDir(id);
            if (!Directory.Exists(dir)) return null;
            return new FrozenLiveDebugSession(id); // re-opens same dir
        }
        catch { return null; }
    }

    private void TouchFiles()
    {
        foreach (var f in new[]
                 {
                     "mnq-1m-bars.jsonl", "mes-1m-bars.jsonl", "bar-health.jsonl",
                     "connection-events.jsonl", "frozen-evaluations.jsonl"
                 })
        {
            var p = Path.Combine(_dir, f);
            if (!File.Exists(p)) File.WriteAllText(p, "");
        }
    }

    public void RecordConnection(string eventType, string? detail = null, string? state = null)
    {
        lock (_gate)
        {
            Append("connection-events.jsonl", new
            {
                atUtc = DateTimeOffset.UtcNow,
                atPacific = FrozenLiveConfigBinder.FormatPacific(DateTimeOffset.UtcNow),
                eventType,
                state,
                detail
            });
        }
    }

    /// <summary>
    /// Persist a completed MNQ 1m bar when LatestCompleted1mEndUtc advances.
    /// Does not synthesize Open/Volume when unavailable.
    /// </summary>
    public bool TryCaptureMnqBar(CapturedBarInput input)
    {
        lock (_gate)
        {
            Counters.BarsReceived++;
            if (input.EndUtc is null || input.Close is null)
            {
                Append("bar-health.jsonl", new
                {
                    atUtc = DateTimeOffset.UtcNow,
                    instrument = "MNQ",
                    code = FrozenLiveDebugConstants.Reason.NoMnqBar,
                    detail = "missing EndUtc or Close"
                });
                return false;
            }

            if (_lastMnqBarUtc is not null && input.EndUtc <= _lastMnqBarUtc)
            {
                if (input.EndUtc == _lastMnqBarUtc)
                {
                    // same bar — not a new completion
                    return false;
                }
                Append("bar-health.jsonl", new
                {
                    atUtc = DateTimeOffset.UtcNow,
                    instrument = "MNQ",
                    code = "OUT_OF_ORDER",
                    previous = _lastMnqBarUtc,
                    current = input.EndUtc,
                    action = "rejected"
                });
                Counters.OutOfOrderBars++;
                // Do NOT capture out-of-order bars — previously fell through and inflated counts / warm-up.
                return false;
            }

            // Detect gap (missing bars) when delta > 1 minute (+ small tolerance).
            if (_lastMnqBarUtc is not null)
            {
                var gap = input.EndUtc.Value - _lastMnqBarUtc.Value;
                if (gap > TimeSpan.FromMinutes(1.5))
                {
                    Append("bar-health.jsonl", new
                    {
                        atUtc = DateTimeOffset.UtcNow,
                        instrument = "MNQ",
                        code = "MISSING_BARS",
                        previous = _lastMnqBarUtc,
                        current = input.EndUtc,
                        gapMinutes = gap.TotalMinutes
                    });
                    Counters.MissingBarsReported++;
                }
            }

            _lastMnqBarUtc = input.EndUtc;
            _mnqSeq++;
            _warmupBarsSeen++;
            Counters.CompletedMnqBars++;
            Counters.WarmupBarsSeen = _warmupBarsSeen;
            Counters.WarmupReady = _warmupBarsSeen >= FrozenLiveDebugConstants.WarmupBarsRequired;
            Counters.LastMnqBarUtc = input.EndUtc;

            var row = new Dictionary<string, object?>
            {
                ["seq"] = _mnqSeq,
                ["instrument"] = "MNQ",
                ["contract"] = input.Instrument,
                ["endUtc"] = input.EndUtc,
                ["endPacific"] = FrozenLiveConfigBinder.FormatPacific(input.EndUtc.Value),
                ["exchangeTimestampUtc"] = input.ExchangeTimestampUtc,
                ["tradingDate"] = input.TradingDate,
                ["session"] = input.Session,
                ["open"] = input.Open,
                ["high"] = input.High,
                ["low"] = input.Low,
                ["close"] = input.Close,
                ["volume"] = input.Volume,
                ["isHistorical"] = input.IsHistorical,
                ["isFinal"] = true,
                ["source"] = input.Source,
                ["connectionState"] = input.ConnectionState,
                ["vwap"] = input.Vwap,
                ["atr1"] = input.Atr1,
                ["atr5"] = input.Atr5,
                ["atr15"] = input.Atr15,
                ["trendEfficiency15m"] = input.TrendEfficiency15m,
                ["vwapCrossings"] = input.VwapCrossings,
                ["last"] = input.Last,
                ["confirmationAgreement"] = input.ConfirmationAgreement,
                ["rangeHigh5m"] = input.RangeHigh5m,
                ["rangeLow5m"] = input.RangeLow5m,
                ["swingHigh5m"] = input.SwingHigh5m,
                ["swingLow5m"] = input.SwingLow5m,
                ["direction1m"] = input.Direction1m,
                ["direction5m"] = input.Direction5m,
                ["direction15m"] = input.Direction15m,
                ["activity"] = input.Activity,
                ["condition"] = input.Condition,
                ["seriesHealth1m"] = input.SeriesHealth1m,
                ["seriesHealth5m"] = input.SeriesHealth5m,
                ["seriesHealth15m"] = input.SeriesHealth15m,
                ["seriesHealthConf1m"] = input.SeriesHealthConf1m,
                ["contextReady"] = input.ContextReady,
                ["tickSize"] = input.TickSize,
                ["pointValue"] = input.PointValue,
                ["effectiveMarketTimeUtc"] = input.EffectiveMarketTimeUtc,
                ["profileHash"] = FrozenLiveDebugConstants.FrozenProfileHash,
                ["configHash"] = input.ConfigHash,
                ["mesLatestCompletedBarUtc"] = input.MesLatestCompletedBarUtc,
                ["mesCoverageState"] = input.MesCoverageState,
                ["mesAgeSeconds"] = input.MesAgeSeconds,
                ["confirmationUsingExactMinute"] = input.ConfirmationUsingExactMinute,
                ["confirmationUsingPriorMinute"] = input.ConfirmationUsingPriorMinute,
            };
            Append("mnq-1m-bars.jsonl", row);
            PersistCounters();
            return true;
        }
    }

    /// <summary>
    /// Emit explicit stall telemetry when market time advances past the last captured MNQ bar
    /// without a new capture (so sessions do not look silently dead).
    /// </summary>
    public void RecordBarCursorStall(
        DateTimeOffset? lastMnqBarUtc,
        DateTimeOffset? effectiveMarketTimeUtc,
        string? detail = null)
    {
        lock (_gate)
        {
            Append("bar-health.jsonl", new
            {
                atUtc = DateTimeOffset.UtcNow,
                instrument = "MNQ",
                code = FrozenLiveDebugConstants.Reason.BarCursorStalled,
                lastMnqBarUtc,
                effectiveMarketTimeUtc,
                detail = detail ?? "EffectiveMarketTime advanced >2m past last MNQ EndUtc without new capture"
            });
            PersistCounters();
        }
    }

    public bool TryCaptureMesBar(CapturedBarInput input)
    {
        lock (_gate)
        {
            if (input.EndUtc is null) return false;
            if (_lastMesBarUtc is not null && input.EndUtc <= _lastMesBarUtc)
                return false;
            _lastMesBarUtc = input.EndUtc;
            _mesSeq++;
            Counters.CompletedMesBars++;
            Counters.LastMesBarUtc = input.EndUtc;
            Append("mes-1m-bars.jsonl", new Dictionary<string, object?>
            {
                ["seq"] = _mesSeq,
                ["instrument"] = "MES",
                ["contract"] = input.Instrument,
                ["endUtc"] = input.EndUtc,
                ["endPacific"] = FrozenLiveConfigBinder.FormatPacific(input.EndUtc.Value),
                ["high"] = input.High,
                ["low"] = input.Low,
                ["close"] = input.Close,
                ["open"] = input.Open,
                ["volume"] = input.Volume,
                ["confirmationAgreement"] = input.ConfirmationAgreement,
                ["isFinal"] = true,
                ["source"] = input.Source,
                ["mesCoverageState"] = input.MesCoverageState,
                ["mesAgeSeconds"] = input.MesAgeSeconds,
                ["seriesHealthConf1m"] = input.SeriesHealthConf1m,
                ["note"] = input.Close is null
                    ? "MES timestamp captured; OHLC absent on this event"
                    : null
            });
            PersistCounters();
            return true;
        }
    }

    public void RecordEvaluation(FrozenEvaluationRecord rec)
    {
        lock (_gate)
        {
            _evalSeq++;
            rec.EvaluationId = $"eval-{_evalSeq:D6}";
            Counters.FrozenEvaluations++;
            Counters.DirectionalEvaluations++;
            if (rec.DetectorMatch) Counters.DetectorMatches++;
            if (rec.CandidateObjectCreated) Counters.CandidateObjectsCreated++;
            if (rec.BlockedCandidate) Counters.BlockedCandidates++;
            if (rec.ReadyCandidate)
            {
                Counters.ReadyCandidates++;
                Counters.FrozenRawCandidates++; // legacy alias = ready only
            }
            if (rec.Eligible) Counters.FrozenEligibleCandidates++;
            if (rec.Promoted) Counters.FrozenPromotedCandidates++;
            if (rec.TradeReadyPublished) Counters.FrozenTradeReadyPublications++;
            if (rec.Persisted) Counters.FrozenPersistedEvents++;
            if (rec.UiRendered) Counters.FrozenRenderedCards++;
            Counters.LastRejectionCode = rec.RejectionCode;
            Counters.LastRejectionExplanation = rec.RejectionExplanation;
            Counters.LastCandidateTimestampUtc = rec.MnqBarUtc;
            Counters.LastCandidateDirection = rec.Direction;
            Counters.LastCandidateEntry = rec.Entry;
            Counters.LastCandidateStop = rec.Stop;
            Counters.LastCandidateTarget = rec.Target1;
            if (Counters.FirstPipelineFailure is null
                && rec.RejectionCode is not null
                && rec.RejectionCode != FrozenLiveDebugConstants.Reason.Ok
                && rec.RejectionCode != FrozenLiveDebugConstants.Reason.VwapReclaimNotPresent
                && rec.RejectionCode != FrozenLiveDebugConstants.Reason.EvaluatedNoCandidate
                && rec.RejectionCode != FrozenLiveDebugConstants.Reason.NotReadyCandidate
                && rec.RejectionCode != FrozenLiveDebugConstants.Reason.NotBestRanked
                && rec.RejectionCode != FrozenLiveDebugConstants.Reason.MesConfirmationDisagrees)
            {
                if (rec.RejectionCode is FrozenLiveDebugConstants.Reason.ConfigHashMismatch
                    or FrozenLiveDebugConstants.Reason.DataUnhealthy
                    or FrozenLiveDebugConstants.Reason.InsufficientWarmup
                    or FrozenLiveDebugConstants.Reason.WrongTradingMode
                    or FrozenLiveDebugConstants.Reason.NoMnqBar
                    or FrozenLiveDebugConstants.Reason.MesConfirmationMissing
                    or FrozenLiveDebugConstants.Reason.MesConfirmationStale
                    or FrozenLiveDebugConstants.Reason.MesConfirmationMisaligned
                    or FrozenLiveDebugConstants.Reason.PromotionBlocked
                    or FrozenLiveDebugConstants.Reason.PublicationFailed)
                {
                    Counters.FirstPipelineFailure = $"{rec.RejectionCode}: {rec.RejectionExplanation}";
                }
            }
            Append("frozen-evaluations.jsonl", rec);
            PersistCounters();
        }
    }

    public void UpdateMesCoverage(
        int expected, int completed, int aligned, int missing, int stale,
        int? maxAge, int exactMin, int priorMin, int unavailable, string state)
    {
        lock (_gate)
        {
            Counters.ExpectedMesBars = expected;
            Counters.CompletedMesBars = completed;
            Counters.AlignedMesBars = aligned;
            Counters.MissingMesBars = missing;
            Counters.StaleMesBars = stale;
            Counters.MesCoveragePercent = expected <= 0 ? 0 : decimal.Round(100m * aligned / expected, 2);
            Counters.MaximumMesAgeSeconds = maxAge;
            Counters.ConfirmationUsingExactMinute = exactMin;
            Counters.ConfirmationUsingPriorMinute = priorMin;
            Counters.ConfirmationUnavailable = unavailable;
            Counters.MesCoverageState = state;
            // Incomplete MES coverage must never report as healthy.
            Counters.DataHealthStatus = state == FrozenLiveDebugConstants.MesState.Healthy
                && Counters.MesCoveragePercent >= 95m
                ? FrozenLiveDebugConstants.MesState.Healthy
                : state;
            PersistCounters();
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            WriteManifest(started: false);
            var pointer = new
            {
                sessionId = SessionId,
                active = false,
                stoppedUtc = DateTimeOffset.UtcNow,
                path = _dir
            };
            Directory.CreateDirectory(FrozenLiveDebugConstants.Root);
            File.WriteAllText(FrozenLiveDebugConstants.ActiveSessionPointer,
                JsonSerializer.Serialize(pointer, JsonPretty));
            PersistCounters();
        }
    }

    private void WriteActivePointer()
    {
        Directory.CreateDirectory(FrozenLiveDebugConstants.Root);
        File.WriteAllText(FrozenLiveDebugConstants.ActiveSessionPointer,
            JsonSerializer.Serialize(new
            {
                sessionId = SessionId,
                active = true,
                startedUtc = DateTimeOffset.UtcNow,
                path = _dir
            }, JsonPretty));
    }

    private void WriteManifest(bool started)
    {
        var obj = new
        {
            schemaVersion = FrozenLiveDebugConstants.SchemaVersion,
            sessionId = SessionId,
            path = _dir,
            startedUtc = started ? DateTimeOffset.UtcNow : (DateTimeOffset?)null,
            updatedUtc = DateTimeOffset.UtcNow,
            frozenProfileHash = FrozenLiveDebugConstants.FrozenProfileHash,
            frozenConfigHash = FrozenLiveDebugConstants.FrozenConfigHash,
            hypothesisId = FrozenLiveDebugConstants.HypothesisId,
            pattern = FrozenLiveDebugConstants.Pattern,
            active = started,
            note = "Diagnostic capture only. No broker orders. No forward-evidence writes. Strategy thresholds unchanged."
        };
        File.WriteAllText(Path.Combine(_dir, "session-manifest.json"),
            JsonSerializer.Serialize(obj, JsonPretty));
    }

    private void PersistCounters()
    {
        Counters.UpdatedUtc = DateTimeOffset.UtcNow;
        Counters.SessionId = SessionId;
        Counters.ProfileHash = FrozenLiveDebugConstants.FrozenProfileHash;
        Counters.ConfigHash = FrozenLiveDebugConstants.FrozenConfigHash;
        File.WriteAllText(Path.Combine(_dir, "pipeline-counters.json"),
            JsonSerializer.Serialize(Counters, JsonPretty));
        // Also mirror to a stable path for the UI.
        File.WriteAllText(Path.Combine(FrozenLiveDebugConstants.Root, "pipeline-counters-latest.json"),
            JsonSerializer.Serialize(Counters, JsonPretty));
    }

    private void Append(string file, object row)
    {
        File.AppendAllText(Path.Combine(_dir, file),
            JsonSerializer.Serialize(row, Json) + Environment.NewLine);
    }
}

public sealed class PipelineCounters
{
    public string? SessionId { get; set; }
    public string? ProfileHash { get; set; }
    public string? ConfigHash { get; set; }
    public DateTimeOffset? UpdatedUtc { get; set; }
    public string? ConnectionState { get; set; }
    public string? MnqContract { get; set; }
    public string? MesContract { get; set; }
    public int BarsReceived { get; set; }
    public int CompletedMnqBars { get; set; }
    public int CompletedMesBars { get; set; }
    public int ExpectedMesBars { get; set; }
    public int AlignedMesBars { get; set; }
    public int MissingMesBars { get; set; }
    public int StaleMesBars { get; set; }
    public decimal MesCoveragePercent { get; set; }
    public int? MaximumMesAgeSeconds { get; set; }
    public int ConfirmationUsingExactMinute { get; set; }
    public int ConfirmationUsingPriorMinute { get; set; }
    public int ConfirmationUnavailable { get; set; }

    // Clarified funnel counters
    public int DirectionalEvaluations { get; set; }
    public int DetectorMatches { get; set; }
    public int CandidateObjectsCreated { get; set; }
    public int BlockedCandidates { get; set; }
    public int ReadyCandidates { get; set; }
    public int FrozenEvaluations { get; set; }
    /// <summary>Legacy alias of ReadyCandidates (not blocked directional objects).</summary>
    public int FrozenRawCandidates { get; set; }
    public int FrozenEligibleCandidates { get; set; }
    public int FrozenPromotedCandidates { get; set; }
    public int FrozenTradeReadyPublications { get; set; }
    public int FrozenPersistedEvents { get; set; }
    public int FrozenRenderedCards { get; set; }
    public int WarmupBarsSeen { get; set; }
    public bool WarmupReady { get; set; }
    public int MissingBarsReported { get; set; }
    public int OutOfOrderBars { get; set; }
    public DateTimeOffset? LastMnqBarUtc { get; set; }
    public DateTimeOffset? LastMesBarUtc { get; set; }
    public string? LastRejectionCode { get; set; }
    public string? LastRejectionExplanation { get; set; }
    public DateTimeOffset? LastCandidateTimestampUtc { get; set; }
    public string? LastCandidateDirection { get; set; }
    public decimal? LastCandidateEntry { get; set; }
    public decimal? LastCandidateStop { get; set; }
    public decimal? LastCandidateTarget { get; set; }
    public string? FirstPipelineFailure { get; set; }
    public string? DataHealthStatus { get; set; }
    public string? SessionStatus { get; set; }
    public string? MesCoverageState { get; set; }
}

public sealed class CapturedBarInput
{
    public string? Instrument { get; init; }
    public DateTimeOffset? EndUtc { get; init; }
    public DateTimeOffset? ExchangeTimestampUtc { get; init; }
    public string? TradingDate { get; init; }
    public string? Session { get; init; }
    public decimal? Open { get; init; }
    public decimal? High { get; init; }
    public decimal? Low { get; init; }
    public decimal? Close { get; init; }
    public decimal? Volume { get; init; }
    public bool IsHistorical { get; init; }
    public string? Source { get; init; }
    public string? ConnectionState { get; init; }
    public decimal? Vwap { get; init; }
    public decimal? Atr1 { get; init; }
    public decimal? Atr5 { get; init; }
    public decimal? Atr15 { get; init; }
    public decimal? TrendEfficiency15m { get; init; }
    public int? VwapCrossings { get; init; }
    public decimal? Last { get; init; }
    public string? ConfirmationAgreement { get; init; }
    public decimal? RangeHigh5m { get; init; }
    public decimal? RangeLow5m { get; init; }
    public decimal? SwingHigh5m { get; init; }
    public decimal? SwingLow5m { get; init; }
    public string? Direction1m { get; init; }
    public string? Direction5m { get; init; }
    public string? Direction15m { get; init; }
    public string? Activity { get; init; }
    public string? Condition { get; init; }
    public string? SeriesHealth1m { get; init; }
    public string? SeriesHealth5m { get; init; }
    public string? SeriesHealth15m { get; init; }
    public string? SeriesHealthConf1m { get; init; }
    public bool ContextReady { get; init; }
    public decimal? TickSize { get; init; }
    public decimal? PointValue { get; init; }
    public DateTimeOffset? EffectiveMarketTimeUtc { get; init; }
    public string? ConfigHash { get; init; }
    public DateTimeOffset? MesLatestCompletedBarUtc { get; init; }
    public string? MesCoverageState { get; init; }
    public int? MesAgeSeconds { get; init; }
    public bool ConfirmationUsingExactMinute { get; init; }
    public bool ConfirmationUsingPriorMinute { get; init; }
}

public sealed class FrozenEvaluationRecord
{
    public string? EvaluationId { get; set; }
    public DateTimeOffset TimestampUtc { get; set; }
    public DateTimeOffset? MnqBarUtc { get; set; }
    public DateTimeOffset? MesBarUtc { get; set; }
    public string ProfileHash { get; set; } = FrozenLiveDebugConstants.FrozenProfileHash;
    public string ConfigHash { get; set; } = "";
    public string ExpectedConfigHash { get; set; } = FrozenLiveDebugConstants.FrozenConfigHash;
    public string DetectorVersion { get; set; } = OpportunityVersions.EngineVersion;
    public bool WarmupReady { get; set; }
    public bool SessionAllowed { get; set; } = true;
    public bool DataHealthy { get; set; }
    public bool MnqBarAvailable { get; set; }
    public bool MesBarAvailable { get; set; }
    public decimal? Vwap { get; set; }
    public decimal? Atr5 { get; set; }
    public decimal? TrendEfficiency15m { get; set; }
    public int? VwapCrossings { get; set; }
    public string? ConfirmationAgreement { get; set; }
    public bool ReclaimCondition { get; set; }
    public bool ConfirmationCondition { get; set; }
    public string? Direction { get; set; }
    public bool DirectionalEvaluation { get; set; }
    public bool DetectorMatch { get; set; }
    public bool CandidateObjectCreated { get; set; }
    public bool BlockedCandidate { get; set; }
    public bool ReadyCandidate { get; set; }
    /// <summary>True only for ReadyCandidate — not blocked directional objects.</summary>
    public bool CandidateGenerated { get; set; }
    public string? CandidateId { get; set; }
    public string? StructureId { get; set; }
    public string? CandidateStatus { get; set; }
    public decimal? Entry { get; set; }
    public decimal? Stop { get; set; }
    public decimal? Target1 { get; set; }
    public decimal? RewardToRisk { get; set; }
    public int? CandidateRank { get; set; }
    public bool Eligible { get; set; }
    public bool Promoted { get; set; }
    public bool TradeReadyPublished { get; set; }
    public bool Persisted { get; set; }
    public bool UiRendered { get; set; }
    public string? RejectionStage { get; set; }
    public string? RejectionCode { get; set; }
    public string? RejectionExplanation { get; set; }
    public string? TradingMode { get; set; }
    public string? HomeStatus { get; set; }
    public string? MesCoverageState { get; set; }
    public int? MesAgeSeconds { get; set; }
    public bool ConfirmationUsingExactMinute { get; set; }
    public bool ConfirmationUsingPriorMinute { get; set; }
}
