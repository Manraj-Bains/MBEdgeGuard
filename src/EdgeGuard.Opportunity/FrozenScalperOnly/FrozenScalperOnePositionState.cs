namespace EdgeGuard.Opportunity.FrozenScalperOnly;

/// <summary>
/// Deterministic OnePosition occupancy matching sealed historical exposure:
/// one open simulated position per instrument; re-entry allowed after exit;
/// no cooldown and no daily trade cap.
/// Diagnostic / research-parity only — never places broker orders.
/// </summary>
public sealed class FrozenScalperOnePositionState
{
    private readonly object _gate = new();
    private readonly Dictionary<string, OpenSlot> _open = new(StringComparer.OrdinalIgnoreCase);
    private int _acceptedEntries;
    private int _rejectedOverlaps;
    private int _closedPositions;

    public int AcceptedEntries
    {
        get { lock (_gate) return _acceptedEntries; }
    }

    public int RejectedOverlaps
    {
        get { lock (_gate) return _rejectedOverlaps; }
    }

    public int ClosedPositions
    {
        get { lock (_gate) return _closedPositions; }
    }

    public bool HasOpen(string? instrument)
    {
        lock (_gate)
            return _open.ContainsKey(Normalize(instrument));
    }

    public bool WouldOverlap(string? instrument, DateTimeOffset atUtc)
    {
        lock (_gate)
        {
            if (!_open.TryGetValue(Normalize(instrument), out var slot))
                return false;
            // Occupied while atUtc is strictly before exit (matches sealed OneActive).
            return atUtc < slot.ExitUtc;
        }
    }

    /// <summary>
    /// Try to open a simulated position. Rejects when an overlapping position is open.
    /// Exit is reconstructed as entryUtc + max(1, barsHeld) minutes — same as sealed exposure.
    /// </summary>
    public bool TryOpen(
        string? instrument,
        DateTimeOffset entryUtc,
        int barsHeld,
        string? structureKey = null,
        string? direction = null,
        decimal? entry = null,
        decimal? stop = null,
        decimal? target = null)
    {
        lock (_gate)
        {
            var key = Normalize(instrument);
            var exitUtc = entryUtc.AddMinutes(Math.Max(1, barsHeld));
            if (_open.TryGetValue(key, out var existing) && entryUtc < existing.ExitUtc)
            {
                _rejectedOverlaps++;
                return false;
            }

            _open[key] = new OpenSlot
            {
                Instrument = key,
                StructureKey = structureKey,
                Direction = direction,
                EntryUtc = entryUtc,
                ExitUtc = exitUtc,
                Entry = entry,
                Stop = stop,
                Target = target
            };
            _acceptedEntries++;
            return true;
        }
    }

    /// <summary>
    /// Advance bar clock: close any positions whose ExitUtc &lt;= barUtc.
    /// Re-entry is allowed on the same bar after close (chronological sealed behavior).
    /// </summary>
    public void AdvanceTo(DateTimeOffset barUtc)
    {
        lock (_gate)
        {
            var closed = _open.Where(kv => kv.Value.ExitUtc <= barUtc).Select(kv => kv.Key).ToList();
            foreach (var k in closed)
            {
                _open.Remove(k);
                _closedPositions++;
            }
        }
    }

    /// <summary>
    /// Live path: resolve open simulated positions against the completed bar OHLC
    /// using StopFirst semantics (same as ResearchOutcomeEngine default).
    /// </summary>
    public void ResolveAgainstBar(
        string? instrument,
        DateTimeOffset barUtc,
        decimal high,
        decimal low,
        int maxHoldingBars,
        bool resolveOpenedOnThisBar = false)
    {
        lock (_gate)
        {
            var key = Normalize(instrument);
            if (!_open.TryGetValue(key, out var slot))
                return;

            // Match ResearchOutcomeEngine: do not resolve on the fill bar.
            if (!resolveOpenedOnThisBar && barUtc <= slot.EntryUtc)
                return;

            var held = Math.Max(1, (int)Math.Round((barUtc - slot.EntryUtc).TotalMinutes));
            if (held >= Math.Max(1, maxHoldingBars) || barUtc >= slot.ExitUtc)
            {
                _open.Remove(key);
                _closedPositions++;
                return;
            }

            if (slot.Stop is null || slot.Target is null || string.IsNullOrWhiteSpace(slot.Direction))
                return;

            var isLong = string.Equals(slot.Direction, "Long", StringComparison.OrdinalIgnoreCase);
            var hitStop = isLong ? low <= slot.Stop.Value : high >= slot.Stop.Value;
            var hitTarget = isLong ? high >= slot.Target.Value : low <= slot.Target.Value;
            if (hitStop || hitTarget)
            {
                _open.Remove(key);
                _closedPositions++;
            }
        }
    }

    public void ForceClose(string? instrument)
    {
        lock (_gate)
        {
            if (_open.Remove(Normalize(instrument)))
                _closedPositions++;
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _open.Clear();
            _acceptedEntries = 0;
            _rejectedOverlaps = 0;
            _closedPositions = 0;
        }
    }

    public OpenSlot? Peek(string? instrument)
    {
        lock (_gate)
            return _open.TryGetValue(Normalize(instrument), out var s) ? s : null;
    }

    private static string Normalize(string? instrument) =>
        string.IsNullOrWhiteSpace(instrument) ? "instrument" : instrument.Trim();

    public sealed class OpenSlot
    {
        public required string Instrument { get; init; }
        public string? StructureKey { get; init; }
        public string? Direction { get; init; }
        public DateTimeOffset EntryUtc { get; init; }
        public DateTimeOffset ExitUtc { get; init; }
        public decimal? Entry { get; init; }
        public decimal? Stop { get; init; }
        public decimal? Target { get; init; }
    }
}
