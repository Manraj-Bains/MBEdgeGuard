using System.IO;
using System.Text.Json;

namespace EdgeGuard.Host.Logging;

public sealed class JsonlLogger : IDisposable
{
    private readonly object _gate = new();
    private readonly StreamWriter _writer;
    private bool _disposed;

    public JsonlLogger(string? directory = null)
    {
        var dir = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MBEdgeGuard",
            "logs");

        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"edgeguard-{DateTime.UtcNow:yyyyMMdd}.jsonl");
        _writer = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
        {
            AutoFlush = true
        };
        LogPath = path;
    }

    public string LogPath { get; }

    public void Log(string eventType, object? data = null)
    {
        if (_disposed)
        {
            return;
        }

        var entry = new Dictionary<string, object?>
        {
            ["ts"] = DateTimeOffset.UtcNow.ToString("O"),
            ["event"] = eventType
        };

        if (data is not null)
        {
            entry["data"] = data;
        }

        var line = JsonSerializer.Serialize(entry);
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _writer.WriteLine(line);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _writer.Dispose();
        }
    }
}
