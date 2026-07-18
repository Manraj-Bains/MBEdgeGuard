using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using EdgeGuard.Opportunity.FrozenLiveDebug;

namespace EdgeGuard.Opportunity.FrozenScalperOnly;

/// <summary>
/// Deterministic per-bar funnel diagnostics for Frozen Scalper Only.
/// Append-only JSONL under live-health/v1/frozen-scalper-only/.
/// </summary>
public sealed class FrozenScalperFunnelRecorder
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object _gate = new();
    private readonly string _path;
    private DateTimeOffset? _lastBarUtc;

    public FrozenScalperFunnelRecorder(string? rootDirectory = null)
    {
        var root = rootDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MBEdgeGuard");
        var dir = Path.Combine(root, "live-health", "v1", "frozen-scalper-only");
        Directory.CreateDirectory(dir);
        _path = Path.Combine(dir, "frozen-live-funnel.jsonl");
        if (!File.Exists(_path))
            File.WriteAllText(_path, "");
    }

    public string FilePath => _path;

    public void RecordBar(
        DateTimeOffset? barUtc,
        FrozenScalperOnlyPipeline.Result result,
        OpportunityEvaluationContext ctx,
        string? instrument = null)
    {
        if (barUtc is null) return;

        lock (_gate)
        {
            if (_lastBarUtc is not null && barUtc <= _lastBarUtc)
                return; // duplicate / out-of-order
            _lastBarUtc = barUtc;

            // One row per direction for the completed bar (deterministic Long then Short).
            foreach (var dir in new[] { OpportunityDirection.Long, OpportunityDirection.Short })
            {
                var cand = result.VwapLongShort.FirstOrDefault(c => c.Direction == dir)
                           ?? (result.Selected?.Direction == dir ? result.Selected : null);
                var selected = result.Selected is not null && result.Selected.Direction == dir;

                var detectorTriggered = cand is not null
                    && (ctx.VwapCrossings is >= 1)
                    && ctx.LatestCompleted1mClose is not null
                    && ctx.Vwap is not null
                    && (dir == OpportunityDirection.Long
                        ? ctx.LatestCompleted1mClose > ctx.Vwap
                        : ctx.LatestCompleted1mClose < ctx.Vwap);

                var row = new
                {
                    barUtc = barUtc.Value.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture),
                    direction = dir.ToString(),
                    instrument = instrument ?? ctx.Instrument,
                    detectorTriggered,
                    candidateCreated = cand is not null,
                    candidateStatus = cand?.Status.ToString(),
                    candidateId = cand?.Id,
                    configurationHash = cand?.ConfigurationHash,
                    frozenProfileHash = FrozenLiveDebugConstants.FrozenProfileHash,
                    frozenConfigHash = FrozenLiveDebugConstants.FrozenConfigHash,
                    exactFrozenHashMatch = cand is not null
                        && FrozenScalperPromotion.MatchesFrozenBinding(cand),
                    eligible = selected && result.Eligible,
                    promoted = selected && result.Promoted,
                    published = selected && result.Published,
                    rejectionStage = selected
                        ? result.RejectionStage
                        : (cand is null
                            ? "detector"
                            : (result.RejectionStage ?? "detector")),
                    rejectionCode = selected
                        ? result.RejectionCode
                        : (cand is null
                            ? FrozenLiveDebugConstants.Reason.VwapReclaimNotPresent
                            : ClassifyCand(cand, ctx)),
                    rejectionExplanation = selected
                        ? result.RejectionExplanation
                        : (cand?.PrimaryMissingReason
                           ?? cand?.RejectionReasons.FirstOrDefault()
                           ?? "not selected"),
                    entry = cand?.Levels.TriggerPrice ?? cand?.Levels.EntryZoneLow,
                    stop = cand?.Levels.StopReference,
                    target = cand?.Levels.Target1,
                    rewardToRisk = cand?.Risk.RewardToRiskT1,
                    selectiveGateInvoked = result.SelectiveGateInvoked,
                    seriesHealth1m = ctx.SeriesHealth1m,
                    seriesHealth5m = ctx.SeriesHealth5m,
                    seriesHealth15m = ctx.SeriesHealth15m,
                    seriesHealthConf1m = ctx.SeriesHealthConf1m,
                    confirmationAgreement = ctx.ConfirmationAgreement.ToString(),
                    recordedAtUtc = DateTimeOffset.UtcNow
                };

                File.AppendAllText(_path, JsonSerializer.Serialize(row, Json) + Environment.NewLine);
            }
        }
    }

    private static string ClassifyCand(OpportunityCandidate cand, OpportunityEvaluationContext ctx)
    {
        if (cand.Status == OpportunityStatus.Blocked)
            return FrozenLiveDebugConstants.Reason.HardBlocked;
        if (cand.Status == OpportunityStatus.Rejected)
            return FrozenEvaluationClassifier.ClassifyRejection(
                cand.RejectionReasons.FirstOrDefault() ?? "rejected",
                ctx.ConfirmationAgreement);
        if (cand.Eligibility?.IsTradeableRankEligible != true)
            return FrozenLiveDebugConstants.Reason.NotReadyCandidate;
        return FrozenLiveDebugConstants.Reason.NotBestRanked;
    }
}
