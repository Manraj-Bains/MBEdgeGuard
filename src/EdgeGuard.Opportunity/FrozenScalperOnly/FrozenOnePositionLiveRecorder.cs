using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using EdgeGuard.Opportunity.FrozenLiveDebug;
using EdgeGuard.Opportunity.Research;

namespace EdgeGuard.Opportunity.FrozenScalperOnly;

/// <summary>
/// Dedicated, book-specific observability for the sealed Frozen OnePosition / BestRanked book.
/// This recorder is read-only with respect to strategy decisions and never places orders.
/// </summary>
public sealed class FrozenOnePositionLiveRecorder
{
    public const string BookName = "OnePosition / BestRanked";
    public const string StrategyName = "Frozen VwapReclaim";
    public const int SealedTrades = 6885;
    public const decimal SealedNqNet = 589558.298000m;
    public const decimal SealedMnqNet = 27973.329800m;
    public const string SealedDateRange = "2026-01-13 to 2026-07-14";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly JsonSerializerOptions JsonPretty = new(Json)
    {
        WriteIndented = true
    };

    private readonly object _gate = new();
    private readonly string _evaluations;
    private readonly string _published;
    private readonly string _active;
    private readonly string _outcomes;
    private readonly string _dataHealth;
    private readonly string _funnel;
    private DateTimeOffset? _lastBarUtc;
    private DateOnly _countDate;
    private int _publishedToday;
    private readonly HashSet<string> _publishedSignalIds = new(StringComparer.Ordinal);

    public FrozenOnePositionLiveRecorder(string? rootDirectory = null)
    {
        var root = rootDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MBEdgeGuard");
        DirectoryPath = Path.Combine(root, "live-health", "v1", "frozen-one-position");
        Directory.CreateDirectory(DirectoryPath);

        _evaluations = Ensure("evaluations.jsonl");
        _published = Ensure("published-signals.jsonl");
        _active = Path.Combine(DirectoryPath, "active-position.json");
        _outcomes = Ensure("outcomes.jsonl");
        _dataHealth = Ensure("data-health.jsonl");
        _funnel = Ensure("live-funnel.jsonl");
        _countDate = DateOnly.FromDateTime(DateTime.UtcNow);
        WriteActive(null);
    }

    public string DirectoryPath { get; }
    public int PublishedToday { get { lock (_gate) return _publishedToday; } }

    public string CreateSignalId(
        OpportunityCandidate candidate,
        OpportunityEvaluationContext ctx,
        DateTimeOffset signalUtc)
    {
        var fingerprint = ResearchStructureKey.StructuralFingerprint(candidate, ctx);
        var material = $"{BookName}|{fingerprint}|{signalUtc.ToUniversalTime():o}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(material));
        return Convert.ToHexString(hash)[..24].ToLowerInvariant();
    }

    public void RecordBar(
        DateTimeOffset? barUtc,
        FrozenScalperOnlyPipeline.Result result,
        OpportunityEvaluationContext ctx,
        string? instrument,
        FrozenScalperOnePositionState.OpenSlot? positionBefore,
        FrozenScalperOnePositionState.OpenSlot? positionAfter,
        DateTimeOffset? mesCompletedUtc,
        string? signalId,
        decimal? fillPrice)
    {
        if (barUtc is null) return;

        lock (_gate)
        {
            if (_lastBarUtc is not null && barUtc <= _lastBarUtc)
                return;
            _lastBarUtc = barUtc;
            ResetDailyCountIfNeeded();

            var alignment = FrozenMesAlignment.Resolve(
                ctx.LatestCompleted1mEndUtc,
                mesCompletedUtc,
                ctx.SeriesHealthConf1m,
                ctx.EffectiveMarketTimeUtc);
            var completedAgeSeconds = ctx.LatestCompleted1mEndUtc is { } end
                                      && ctx.EffectiveMarketTimeUtc is { } market
                ? Math.Max(0, (int)(market - end).TotalSeconds)
                : (int?)null;
            var ohlcValid = IsValidCompletedOhlc(ctx);
            var dataHealthy = IsHealthy(ctx.SeriesHealth1m)
                              && IsHealthy(ctx.SeriesHealth5m)
                              && IsHealthy(ctx.SeriesHealth15m)
                              && IsHealthy(ctx.SeriesHealthConf1m)
                              && alignment.CoverageState == FrozenLiveDebugConstants.MesState.Healthy
                              && completedAgeSeconds is <= FrozenLiveDebugConstants.MnqCompletedLagStaleSeconds
                              && ohlcValid;

            var category = RejectionCategory(result.RejectionStage, result.RejectionCode);
            foreach (var direction in new[] { OpportunityDirection.Long, OpportunityDirection.Short })
            {
                var candidate = result.VwapLongShort.FirstOrDefault(c => c.Direction == direction)
                                ?? (result.Selected?.Direction == direction ? result.Selected : null);
                var selected = result.Selected?.Direction == direction;
                var row = new
                {
                    book = BookName,
                    strategy = StrategyName,
                    signalTimestampUtc = barUtc.Value,
                    sourceBarTimestampUtc = ctx.LatestCompleted1mEndUtc,
                    direction = direction.ToString(),
                    signalId = selected ? signalId : null,
                    entry = selected ? fillPrice : candidate?.Levels.TriggerPrice ?? candidate?.Levels.EntryZoneLow,
                    stop = candidate?.Levels.StopReference,
                    target1 = candidate?.Levels.Target1,
                    target2 = candidate?.Levels.Target2,
                    riskPoints = candidate?.Risk.RiskPoints,
                    eligible = selected && result.Eligible,
                    published = selected && result.Published,
                    rejectionCategory = selected ? category : CandidateCategory(candidate, dataHealthy),
                    rejectionStage = selected ? result.RejectionStage : "candidate",
                    rejectionCode = selected ? result.RejectionCode : CandidateCode(candidate, ctx, dataHealthy),
                    rejectionReason = selected
                        ? result.RejectionExplanation
                        : candidate?.RejectionReasons.FirstOrDefault()
                          ?? candidate?.PrimaryMissingReason
                          ?? "not selected by OnePosition / BestRanked book",
                    occupancyActiveBefore = positionBefore is not null,
                    occupancySignalId = positionBefore?.StructureKey,
                    completedBarAgeSeconds = completedAgeSeconds,
                    completedOhlcValid = ohlcValid,
                    mnqNqFreshness = dataHealthy ? "healthy" : "degraded",
                    mesAlignmentState = alignment.CoverageState,
                    mesCompletedBarUtc = mesCompletedUtc,
                    profileHash = FrozenLiveDebugConstants.FrozenProfileHash,
                    configHash = FrozenLiveDebugConstants.FrozenConfigHash,
                    evaluatedAtUtc = DateTimeOffset.UtcNow
                };
                Append(_evaluations, row);
            }

            if (result.Published && result.Selected is { } publishedCandidate
                && !string.IsNullOrWhiteSpace(signalId)
                && _publishedSignalIds.Add(signalId))
            {
                _publishedToday++;
                Append(_published, new
                {
                    signalId,
                    book = BookName,
                    strategy = StrategyName,
                    instrument = instrument ?? ctx.Instrument,
                    direction = publishedCandidate.Direction.ToString(),
                    signalTimestampUtc = barUtc.Value,
                    sourceBarTimestampUtc = ctx.LatestCompleted1mEndUtc,
                    entry = fillPrice,
                    stop = publishedCandidate.Levels.StopReference,
                    target1 = publishedCandidate.Levels.Target1,
                    target2 = publishedCandidate.Levels.Target2,
                    riskPoints = publishedCandidate.Risk.RiskPoints,
                    riskDollarsMnq = publishedCandidate.Risk.RiskPoints * 2m,
                    riskDollarsNq = publishedCandidate.Risk.RiskPoints * 20m,
                    confirmationAgreement = ctx.ConfirmationAgreement.ToString(),
                    directionalCompatibility = "passed",
                    mesAlignmentState = alignment.CoverageState,
                    completedBarAgeSeconds = completedAgeSeconds,
                    profileHash = FrozenLiveDebugConstants.FrozenProfileHash,
                    configHash = FrozenLiveDebugConstants.FrozenConfigHash,
                    publicationTimestampUtc = DateTimeOffset.UtcNow,
                    brokerOrderPlaced = false
                });
            }

            if (positionBefore is not null && positionAfter is null)
                RecordOutcome(positionBefore, barUtc.Value, ctx);

            Append(_dataHealth, new
            {
                book = BookName,
                barUtc,
                effectiveMarketTimeUtc = ctx.EffectiveMarketTimeUtc,
                completedBarAgeSeconds = completedAgeSeconds,
                completedOhlcValid = ohlcValid,
                seriesHealth1m = ctx.SeriesHealth1m,
                seriesHealth5m = ctx.SeriesHealth5m,
                seriesHealth15m = ctx.SeriesHealth15m,
                seriesHealthConf1m = ctx.SeriesHealthConf1m,
                mesCompletedBarUtc = mesCompletedUtc,
                mesAlignmentState = alignment.CoverageState,
                dataHealthy,
                recordedAtUtc = DateTimeOffset.UtcNow
            });

            Append(_funnel, new
            {
                book = BookName,
                barUtc,
                rawVwapCandidates = result.VwapLongShort.Count,
                eligible = result.Eligible,
                published = result.Published,
                rejectionCategory = category,
                rejectionCode = result.RejectionCode,
                occupancyBefore = positionBefore is not null,
                occupancyAfter = positionAfter is not null,
                publishedToday = _publishedToday,
                recordedAtUtc = DateTimeOffset.UtcNow
            });
            WriteActive(positionAfter);
        }
    }

    private void RecordOutcome(
        FrozenScalperOnePositionState.OpenSlot position,
        DateTimeOffset barUtc,
        OpportunityEvaluationContext ctx)
    {
        var reason = "expired";
        decimal? exitPrice = ctx.LatestCompleted1mClose;
        if (position.Stop is { } stop && position.Target is { } target
            && ctx.LatestCompleted1mHigh is { } high && ctx.LatestCompleted1mLow is { } low)
        {
            var isLong = string.Equals(position.Direction, "Long", StringComparison.OrdinalIgnoreCase);
            var stopHit = isLong ? low <= stop : high >= stop;
            var targetHit = isLong ? high >= target : low <= target;
            if (stopHit)
            {
                reason = targetHit ? "stop-first-ambiguous" : "stop";
                exitPrice = stop;
            }
            else if (targetHit)
            {
                reason = "target1";
                exitPrice = target;
            }
        }

        Append(_outcomes, new
        {
            signalId = position.StructureKey,
            book = BookName,
            instrument = position.Instrument,
            direction = position.Direction,
            entryUtc = position.EntryUtc,
            exitUtc = barUtc,
            entry = position.Entry,
            exit = exitPrice,
            stop = position.Stop,
            target1 = position.Target,
            exitReason = reason,
            brokerOrderPlaced = false,
            recordedAtUtc = DateTimeOffset.UtcNow
        });
    }

    private void WriteActive(FrozenScalperOnePositionState.OpenSlot? position)
    {
        var payload = new
        {
            book = BookName,
            strategy = StrategyName,
            active = position is not null,
            position,
            publishedToday = _publishedToday,
            historical = new
            {
                trades = SealedTrades,
                dateRange = SealedDateRange,
                nqNet = SealedNqNet,
                mnqNet = SealedMnqNet,
                assumptions = "$5 round-trip commission; one adverse entry tick; no exit slippage"
            },
            brokerExecutionEnabled = false,
            updatedAtUtc = DateTimeOffset.UtcNow
        };
        File.WriteAllText(_active, JsonSerializer.Serialize(payload, JsonPretty));
    }

    private void ResetDailyCountIfNeeded()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (today == _countDate) return;
        _countDate = today;
        _publishedToday = 0;
        _publishedSignalIds.Clear();
    }

    private string Ensure(string fileName)
    {
        var path = Path.Combine(DirectoryPath, fileName);
        if (!File.Exists(path)) File.WriteAllText(path, "");
        return path;
    }

    private static bool IsHealthy(string? value) =>
        string.Equals(value, "healthy", StringComparison.OrdinalIgnoreCase);

    private static bool IsValidCompletedOhlc(OpportunityEvaluationContext ctx) =>
        ctx.LatestCompleted1mHigh is { } high
        && ctx.LatestCompleted1mLow is { } low
        && ctx.LatestCompleted1mClose is { } close
        && high > low
        && close >= low
        && close <= high;

    private static string RejectionCategory(string? stage, string? code)
    {
        if (string.Equals(code, FrozenLiveDebugConstants.Reason.PositionAlreadyActive, StringComparison.Ordinal))
            return "occupancy";
        if (stage is "data" or "mnq-coverage" or "mes-coverage"
            || string.Equals(code, FrozenLiveDebugConstants.Reason.DataUnhealthy, StringComparison.Ordinal)
            || string.Equals(code, FrozenLiveDebugConstants.Reason.MnqCompletedBarLagging, StringComparison.Ordinal))
            return "data-health";
        return "strategy";
    }

    private static string CandidateCategory(OpportunityCandidate? candidate, bool dataHealthy) =>
        !dataHealthy ? "data-health" : candidate is null ? "strategy" : "strategy";

    private static string CandidateCode(
        OpportunityCandidate? candidate,
        OpportunityEvaluationContext ctx,
        bool dataHealthy)
    {
        if (!dataHealthy) return FrozenLiveDebugConstants.Reason.DataUnhealthy;
        if (candidate is null) return FrozenLiveDebugConstants.Reason.VwapReclaimNotPresent;
        if (candidate.Status == OpportunityStatus.Rejected)
            return FrozenEvaluationClassifier.ClassifyRejection(
                candidate.RejectionReasons.FirstOrDefault() ?? "rejected",
                ctx.ConfirmationAgreement);
        if (candidate.Status == OpportunityStatus.Blocked)
            return FrozenLiveDebugConstants.Reason.HardBlocked;
        return FrozenLiveDebugConstants.Reason.NotBestRanked;
    }

    private static void Append(string path, object row) =>
        File.AppendAllText(path, JsonSerializer.Serialize(row, Json) + Environment.NewLine);
}
