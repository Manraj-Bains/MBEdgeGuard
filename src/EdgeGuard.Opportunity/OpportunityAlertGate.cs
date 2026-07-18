namespace EdgeGuard.Opportunity;

/// <summary>Local alert dedupe — Host may raise OS toast later; domain only tracks transitions.</summary>
public sealed class OpportunityAlertGate
{
    private readonly Dictionary<string, DateTimeOffset> _lastAlert = new(StringComparer.Ordinal);
    private readonly OpportunityEngineConfig _config;

    public OpportunityAlertGate(OpportunityEngineConfig config)
    {
        _config = config;
    }

    public bool ShouldAlert(string candidateId, OpportunityStatus status, DateTimeOffset nowUtc)
    {
        if (!_config.AlertsEnabled)
            return false;
        if (RankOf(status) < RankOf(_config.AlertMinimumStatus))
            return false;
        var key = candidateId + "|" + status;
        if (_lastAlert.TryGetValue(key, out var prev)
            && (nowUtc - prev).TotalSeconds < _config.AlertCooldownSeconds)
            return false;
        _lastAlert[key] = nowUtc;
        return true;
    }

    private static int RankOf(OpportunityStatus s) => s switch
    {
        OpportunityStatus.Watching => 0,
        OpportunityStatus.Building => 1,
        OpportunityStatus.TriggerPending => 2,
        OpportunityStatus.ReadyCandidate => 3,
        OpportunityStatus.Blocked => 4,
        OpportunityStatus.Rejected => 5,
        _ => -1
    };
}
