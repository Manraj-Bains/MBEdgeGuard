using System.Text.Json;
using System.Text.Json.Serialization;

namespace EdgeGuard.Opportunity.AutonomousExecution;

public sealed class AutonomousAuditLog
{
    private readonly object _gate = new();
    private readonly string _path;

    public AutonomousAuditLog(string rootDirectory)
    {
        Directory.CreateDirectory(rootDirectory);
        _path = Path.Combine(rootDirectory, "audit.jsonl");
        if (!File.Exists(_path))
            File.WriteAllText(_path, "");
    }

    public string FilePath => _path;

    public void Write(string eventType, object? fields = null)
    {
        lock (_gate)
        {
            var row = new Dictionary<string, object?>
            {
                ["eventType"] = eventType,
                ["utc"] = DateTimeOffset.UtcNow
            };
            if (fields is not null)
            {
                var json = JsonSerializer.Serialize(fields, Json);
                using var doc = JsonDocument.Parse(json);
                foreach (var p in doc.RootElement.EnumerateObject())
                    row[p.Name] = JsonSerializer.Deserialize<object>(p.Value.GetRawText());
            }
            File.AppendAllText(_path, JsonSerializer.Serialize(row, Json) + Environment.NewLine);
        }
    }

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };
}
