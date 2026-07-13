namespace EdgeGuard.Host.State;

public enum EffectiveConnectionState
{
    Offline,
    Live,
    Stale
}

public sealed class ConnectionStateTracker
{
    private readonly object _gate = new();
    private bool _pipeConnected;
    private DateTimeOffset? _lastSnapshotUtc;
    private int _staleThresholdMs = Protocol.ProtocolConstants.DefaultStaleThresholdMs;
    private EffectiveConnectionState _state = EffectiveConnectionState.Offline;

    public event Action<EffectiveConnectionState, EffectiveConnectionState>? StateChanged;

    public int StaleThresholdMs
    {
        get
        {
            lock (_gate) return _staleThresholdMs;
        }
        set
        {
            lock (_gate)
            {
                _staleThresholdMs = Math.Clamp(value, 500, 60_000);
            }
        }
    }

    public EffectiveConnectionState CurrentState
    {
        get
        {
            lock (_gate) return _state;
        }
    }

    public DateTimeOffset? LastSnapshotUtc
    {
        get
        {
            lock (_gate) return _lastSnapshotUtc;
        }
    }

    public bool IsPipeConnected
    {
        get
        {
            lock (_gate) return _pipeConnected;
        }
    }

    public void SetPipeConnected(bool connected)
    {
        EffectiveConnectionState previous;
        EffectiveConnectionState next;

        lock (_gate)
        {
            previous = _state;
            _pipeConnected = connected;
            if (!connected)
            {
                _lastSnapshotUtc = null;
            }

            next = ComputeLocked();
            _state = next;
        }

        if (previous != next)
        {
            StateChanged?.Invoke(previous, next);
        }
    }

    public void NoteSnapshot(DateTimeOffset receivedAtUtc)
    {
        EffectiveConnectionState previous;
        EffectiveConnectionState next;

        lock (_gate)
        {
            previous = _state;
            _lastSnapshotUtc = receivedAtUtc;
            next = ComputeLocked();
            _state = next;
        }

        if (previous != next)
        {
            StateChanged?.Invoke(previous, next);
        }
    }

    public EffectiveConnectionState Evaluate(DateTimeOffset nowUtc)
    {
        EffectiveConnectionState previous;
        EffectiveConnectionState next;

        lock (_gate)
        {
            previous = _state;
            next = ComputeLocked(nowUtc);
            _state = next;
        }

        if (previous != next)
        {
            StateChanged?.Invoke(previous, next);
        }

        return next;
    }

    public long? GetDataAgeMs(DateTimeOffset nowUtc)
    {
        lock (_gate)
        {
            if (_lastSnapshotUtc is null)
            {
                return null;
            }

            return (long)Math.Max(0, (nowUtc - _lastSnapshotUtc.Value).TotalMilliseconds);
        }
    }

    private EffectiveConnectionState ComputeLocked(DateTimeOffset? nowUtc = null)
    {
        if (!_pipeConnected)
        {
            return EffectiveConnectionState.Offline;
        }

        if (_lastSnapshotUtc is null)
        {
            return EffectiveConnectionState.Offline;
        }

        var now = nowUtc ?? DateTimeOffset.UtcNow;
        var ageMs = (now - _lastSnapshotUtc.Value).TotalMilliseconds;
        return ageMs > _staleThresholdMs
            ? EffectiveConnectionState.Stale
            : EffectiveConnectionState.Live;
    }
}
