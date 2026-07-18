using System.Text.Json;
using System.Text.Json.Serialization;

namespace EdgeGuard.Opportunity.AutonomousExecution;

public sealed class ExecutedKeyStore
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly HashSet<string> _keys = new(StringComparer.Ordinal);

    public ExecutedKeyStore(string rootDirectory)
    {
        Directory.CreateDirectory(rootDirectory);
        _path = Path.Combine(rootDirectory, "executed-keys.json");
        Load();
    }

    public bool Contains(string key)
    {
        lock (_gate) return _keys.Contains(key);
    }

    public bool TryAdd(string key)
    {
        lock (_gate)
        {
            if (!_keys.Add(key)) return false;
            PersistUnlocked();
            return true;
        }
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path)) return;
            var list = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(_path));
            if (list is null) return;
            foreach (var k in list)
                if (!string.IsNullOrWhiteSpace(k))
                    _keys.Add(k);
        }
        catch
        {
            /* start empty */
        }
    }

    private void PersistUnlocked()
    {
        try
        {
            File.WriteAllText(_path, JsonSerializer.Serialize(_keys.OrderBy(x => x).ToList(), JsonPretty));
        }
        catch
        {
            /* ignore */
        }
    }

    private static readonly JsonSerializerOptions JsonPretty = new() { WriteIndented = true };
}

public sealed class RiskDayState
{
    public string TradingDayId { get; set; } = "";
    public decimal RealizedPnlUsd { get; set; }
    public int CompletedTrades { get; set; }
    public int ConsecutiveLosses { get; set; }
    public bool Locked { get; set; }
    public string? LockReason { get; set; }
    public bool UnresolvedIncident { get; set; }
    public string? IncidentReason { get; set; }
}

public sealed class RiskDayStateStore
{
    private readonly object _gate = new();
    private readonly string _path;
    private RiskDayState _state = new();

    public RiskDayStateStore(string rootDirectory)
    {
        Directory.CreateDirectory(rootDirectory);
        _path = Path.Combine(rootDirectory, "risk-day-state.json");
        Load();
    }

    public RiskDayState Snapshot()
    {
        lock (_gate)
            return new RiskDayState
            {
                TradingDayId = _state.TradingDayId,
                RealizedPnlUsd = _state.RealizedPnlUsd,
                CompletedTrades = _state.CompletedTrades,
                ConsecutiveLosses = _state.ConsecutiveLosses,
                Locked = _state.Locked,
                LockReason = _state.LockReason,
                UnresolvedIncident = _state.UnresolvedIncident,
                IncidentReason = _state.IncidentReason
            };
    }

    public void EnsureTradingDay(string tradingDayId)
    {
        lock (_gate)
        {
            if (string.Equals(_state.TradingDayId, tradingDayId, StringComparison.Ordinal))
                return;
            _state = new RiskDayState { TradingDayId = tradingDayId };
            PersistUnlocked();
        }
    }

    public void RecordCompletedTrade(decimal pnlUsd)
    {
        lock (_gate)
        {
            _state.CompletedTrades++;
            _state.RealizedPnlUsd += pnlUsd;
            if (pnlUsd < 0)
                _state.ConsecutiveLosses++;
            else
                _state.ConsecutiveLosses = 0;
            PersistUnlocked();
        }
    }

    public void SetLocked(bool locked, string? reason)
    {
        lock (_gate)
        {
            _state.Locked = locked;
            _state.LockReason = reason;
            PersistUnlocked();
        }
    }

    public void SetIncident(bool unresolved, string? reason)
    {
        lock (_gate)
        {
            _state.UnresolvedIncident = unresolved;
            _state.IncidentReason = reason;
            PersistUnlocked();
        }
    }

    public void ClearLockIfSafe()
    {
        lock (_gate)
        {
            if (_state.UnresolvedIncident) return;
            _state.Locked = false;
            _state.LockReason = null;
            PersistUnlocked();
        }
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path)) return;
            var loaded = JsonSerializer.Deserialize<RiskDayState>(File.ReadAllText(_path), JsonOpts);
            if (loaded is not null) _state = loaded;
        }
        catch
        {
            /* ignore */
        }
    }

    private void PersistUnlocked()
    {
        try
        {
            File.WriteAllText(_path, JsonSerializer.Serialize(_state, JsonPretty));
        }
        catch
        {
            /* ignore */
        }
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly JsonSerializerOptions JsonPretty = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
}

public sealed class ArmingStateStore
{
    private readonly object _gate = new();
    private readonly string _path;

    // Arming is NEVER restored to Armed across restart.
    public ArmingStateStore(string rootDirectory)
    {
        Directory.CreateDirectory(rootDirectory);
        _path = Path.Combine(rootDirectory, "arming-state.json");
        // Always start Disarmed on construction (restart safety).
        Persist(ArmingState.Disarmed, "restart");
    }

    public ArmingState Current
    {
        get { lock (_gate) return _current; }
    }

    public string? LastReason
    {
        get { lock (_gate) return _reason; }
    }

    private ArmingState _current = ArmingState.Disarmed;
    private string? _reason = "startup";

    public void Transition(ArmingState next, string reason)
    {
        lock (_gate)
        {
            _current = next;
            _reason = reason;
            Persist(next, reason);
        }
    }

    private void Persist(ArmingState state, string reason)
    {
        try
        {
            var payload = new
            {
                state = state.ToString(),
                reason,
                // Explicit: Armed is never persisted as restorable.
                restorable = false,
                updatedAtUtc = DateTimeOffset.UtcNow
            };
            File.WriteAllText(_path, JsonSerializer.Serialize(payload, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            }));
        }
        catch
        {
            /* ignore */
        }
    }
}
