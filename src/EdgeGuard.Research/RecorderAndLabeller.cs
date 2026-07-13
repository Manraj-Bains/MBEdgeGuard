using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace EdgeGuard.Research;

public sealed class ResearchObservation
{
    public int SchemaVersion { get; init; } = 1;
    public string AnalyticsVersion { get; init; } = Analytics.AnalyticsVersions.AnalyticsVersion;
    public string StrategyVersion { get; init; } = Analytics.AnalyticsVersions.StrategyVersion;
    public string Instrument { get; init; } = string.Empty;
    public string? ConfirmationInstrument { get; init; }
    public DateTimeOffset BarStartUtc { get; init; }
    public DateTimeOffset BarEndUtc { get; init; }
    public string SessionLocal { get; init; } = string.Empty;
    public decimal Open { get; init; }
    public decimal High { get; init; }
    public decimal Low { get; init; }
    public decimal Close { get; init; }
    public long Volume { get; init; }
    public decimal? Vwap { get; init; }
    public decimal? Atr1m { get; init; }
    public decimal? Atr5m { get; init; }
    public decimal? Atr15m { get; init; }
    public decimal? RelativeVolume { get; init; }
    public decimal? TrendEfficiency15m { get; init; }
    public decimal? RangeWidthAtr { get; init; }
    public int? VwapCrossings { get; init; }
    public string SessionLabel { get; init; } = string.Empty;
    public string NewsStatus { get; init; } = string.Empty;
    public string DataHealth { get; init; } = string.Empty;
    public string ConfirmationContext { get; init; } = string.Empty;
    public bool CandidateObserved { get; init; }
    public string RowId { get; init; } = string.Empty;

    // Offline labels (filled later; must remain null live)
    public decimal? ForwardReturn1m { get; set; }
    public decimal? ForwardReturn5m { get; set; }
    public decimal? ForwardReturn10m { get; set; }
    public decimal? ForwardReturn30m { get; set; }
    public decimal? MaxFavorableMovement { get; set; }
    public decimal? MaxAdverseMovement { get; set; }
}

public sealed class JsonlResearchRecorder : IDisposable
{
    private readonly object _gate = new();
    private readonly Queue<string> _queue = new();
    private readonly int _maxQueue;
    private readonly string _directory;
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private StreamWriter? _writer;
    private string? _currentPath;
    private bool _disposed;
    private long _bytes;

    public JsonlResearchRecorder(string? directory = null, int maxQueue = 1000)
    {
        _directory = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MBEdgeGuard",
            "research");
        Directory.CreateDirectory(_directory);
        _maxQueue = Math.Max(10, maxQueue);
        RotateIfNeeded(force: true);
    }

    public string DirectoryPath => _directory;
    public int QueuedCount { get { lock (_gate) return _queue.Count; } }

    public bool Enqueue(ResearchObservation observation)
    {
        if (_disposed)
            return false;
        if (string.IsNullOrWhiteSpace(observation.RowId))
            return false;

        lock (_gate)
        {
            if (_seen.Contains(observation.RowId))
                return false;
            if (_queue.Count >= _maxQueue)
                _queue.Dequeue();
            _queue.Enqueue(JsonSerializer.Serialize(observation));
            _seen.Add(observation.RowId);
            FlushUnlocked();
            return true;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            FlushUnlocked();
            _writer?.Dispose();
            _disposed = true;
        }
    }

    private void FlushUnlocked()
    {
        while (_queue.Count > 0)
        {
            RotateIfNeeded(force: false);
            var line = _queue.Dequeue();
            _writer!.WriteLine(line);
            _bytes += Encoding.UTF8.GetByteCount(line) + 1;
        }
        _writer?.Flush();
    }

    private void RotateIfNeeded(bool force)
    {
        if (!force && _writer is not null && _bytes < 5_000_000)
            return;
        _writer?.Dispose();
        _currentPath = Path.Combine(_directory, $"observations-{DateTime.UtcNow:yyyyMMdd-HHmmss}.jsonl");
        _writer = new StreamWriter(new FileStream(_currentPath, FileMode.Create, FileAccess.Write, FileShare.Read));
        _bytes = 0;
    }
}

/// <summary>
/// Offline forward-outcome labeller. Only labels rows when future bars already exist.
/// Lookahead protection: never invents future prices; requires explicit future bars.
/// </summary>
public static class OfflineForwardLabeller
{
    public static int Label(IList<ResearchObservation> rows)
    {
        var ordered = rows.OrderBy(r => r.BarEndUtc).ToList();
        var labelled = 0;
        for (var i = 0; i < ordered.Count; i++)
        {
            var row = ordered[i];
            var r1 = FindCloseAfter(ordered, i, TimeSpan.FromMinutes(1));
            var r5 = FindCloseAfter(ordered, i, TimeSpan.FromMinutes(5));
            var r10 = FindCloseAfter(ordered, i, TimeSpan.FromMinutes(10));
            var r30 = FindCloseAfter(ordered, i, TimeSpan.FromMinutes(30));
            if (r1 is null && r5 is null && r10 is null && r30 is null)
                continue;

            if (r1 is not null) row.ForwardReturn1m = r1.Value - row.Close;
            if (r5 is not null) row.ForwardReturn5m = r5.Value - row.Close;
            if (r10 is not null) row.ForwardReturn10m = r10.Value - row.Close;
            if (r30 is not null) row.ForwardReturn30m = r30.Value - row.Close;

            var window = ordered.Skip(i + 1).TakeWhile(x => x.BarEndUtc <= row.BarEndUtc.AddMinutes(30)).ToList();
            if (window.Count > 0)
            {
                row.MaxFavorableMovement = window.Max(x => x.High) - row.Close;
                row.MaxAdverseMovement = row.Close - window.Min(x => x.Low);
            }

            labelled++;
        }

        return labelled;
    }

    private static decimal? FindCloseAfter(IReadOnlyList<ResearchObservation> rows, int index, TimeSpan horizon)
    {
        var target = rows[index].BarEndUtc.Add(horizon);
        for (var i = index + 1; i < rows.Count; i++)
        {
            if (rows[i].BarEndUtc >= target)
                return rows[i].Close;
        }
        return null;
    }

    public static string HashRows(IEnumerable<ResearchObservation> rows)
    {
        var payload = string.Join("|", rows.Select(r => r.RowId));
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(bytes);
    }
}
