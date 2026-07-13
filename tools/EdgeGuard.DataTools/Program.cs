using System.Text.Json;
using EdgeGuard.Research;

if (args.Length < 2 || args[0] != "label")
{
    Console.WriteLine("Usage: dotnet run --project tools/EdgeGuard.DataTools -- label <observations.jsonl>");
    return 1;
}

var path = args[1];
if (!File.Exists(path))
{
    Console.Error.WriteLine("File not found: " + path);
    return 2;
}

var rows = new List<ResearchObservation>();
foreach (var line in File.ReadLines(path))
{
    if (string.IsNullOrWhiteSpace(line))
        continue;
    var row = JsonSerializer.Deserialize<ResearchObservation>(line);
    if (row is not null)
        rows.Add(row);
}

var labelled = OfflineForwardLabeller.Label(rows);
var outPath = path + ".labelled.jsonl";
await using var writer = new StreamWriter(outPath);
foreach (var row in rows.OrderBy(r => r.BarEndUtc))
    await writer.WriteLineAsync(JsonSerializer.Serialize(row));

Console.WriteLine($"Labelled {labelled} rows. Output: {outPath}");
Console.WriteLine($"Hash: {OfflineForwardLabeller.HashRows(rows)}");
return 0;
