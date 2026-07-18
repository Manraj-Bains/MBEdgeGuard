using System.Globalization;
using System.Text;
using System.Text.Json;

namespace EdgeGuard.Opportunity;

public sealed class CandidateEventRecorder
{
    private readonly string _directory;
    private readonly object _gate = new();
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public CandidateEventRecorder(string? rootDirectory = null)
    {
        var root = rootDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MBEdgeGuard",
            "opportunity");
        _directory = root;
        Directory.CreateDirectory(_directory);
    }

    public string EventsPath => Path.Combine(_directory, "candidates.jsonl");
    public string SummaryPath => Path.Combine(_directory, "candidates-summary.json");

    public void Append(OpportunityEvent evt)
    {
        lock (_gate)
        {
            File.AppendAllText(EventsPath, JsonSerializer.Serialize(evt, JsonOptions) + Environment.NewLine);
            UpdateSummary(evt);
        }
    }

    public IReadOnlyList<OpportunityEvent> ReadAll()
    {
        lock (_gate)
        {
            if (!File.Exists(EventsPath))
                return [];
            return File.ReadAllLines(EventsPath)
                .Where(l => !string.IsNullOrWhiteSpace(l))
                .Select(l => JsonSerializer.Deserialize<OpportunityEvent>(l, JsonOptions)!)
                .Where(e => e is not null)
                .ToList()!;
        }
    }

    public string ExportJson()
    {
        var all = ReadAll();
        return JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
    }

    public string ExportCsv()
    {
        var sb = new StringBuilder();
        sb.AppendLine("atUtc,candidateId,patternId,instrument,direction,fromStatus,toStatus,ruleScore,trigger,stop,target1,target2,riskPoints,configHash,researchLabel");
        foreach (var e in ReadAll())
        {
            sb.Append(e.AtUtc.ToString("o", CultureInfo.InvariantCulture)).Append(',')
                .Append(e.CandidateId).Append(',')
                .Append(e.PatternId).Append(',')
                .Append(Csv(e.Instrument)).Append(',')
                .Append(e.Direction).Append(',')
                .Append(e.FromStatus).Append(',')
                .Append(e.ToStatus).Append(',')
                .Append(e.RuleScore).Append(',')
                .Append(e.Trigger?.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(e.Stop?.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(e.Target1?.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(e.Target2?.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(e.RiskPoints?.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(e.ConfigurationHash).Append(',')
                .Append(e.ResearchLabel)
                .AppendLine();
        }
        return sb.ToString();
    }

    private void UpdateSummary(OpportunityEvent evt)
    {
        var summary = new
        {
            schemaVersion = "opportunity-summary-1.0.0",
            lastEventAtUtc = evt.AtUtc,
            lastCandidateId = evt.CandidateId,
            lastStatus = evt.ToStatus.ToString(),
            eventsPath = EventsPath
        };
        File.WriteAllText(SummaryPath, JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static string Csv(string value) =>
        "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}

public sealed class OpportunityOutcomeTracker
{
    private readonly SameBarAmbiguityPolicy _policy;

    public OpportunityOutcomeTracker(SameBarAmbiguityPolicy policy = SameBarAmbiguityPolicy.StopFirst)
    {
        _policy = policy;
    }

    /// <summary>
    /// Hypothetical research outcome from subsequent completed bars only.
    /// </summary>
    public OpportunityOutcome Update(
        OpportunityCandidate candidate,
        IReadOnlyList<(decimal High, decimal Low, decimal Close)> completedBarsAfterEntry)
    {
        var outcome = new OpportunityOutcome
        {
            CandidateId = candidate.Id,
            HypotheticalEntry = candidate.Levels.EntryZoneLow is not null && candidate.Levels.EntryZoneHigh is not null
                ? (candidate.Levels.EntryZoneLow + candidate.Levels.EntryZoneHigh) / 2m
                : candidate.Levels.TriggerPrice
        };

        if (outcome.HypotheticalEntry is null
            || candidate.Levels.StopReference is null
            || candidate.Levels.Target1 is null
            || completedBarsAfterEntry.Count == 0)
        {
            outcome.AmbiguityStatus = "insufficient";
            return outcome;
        }

        var entry = outcome.HypotheticalEntry.Value;
        var stop = candidate.Levels.StopReference.Value;
        var t1 = candidate.Levels.Target1.Value;
        var t2 = candidate.Levels.Target2;
        var isLong = candidate.Direction == OpportunityDirection.Long;
        decimal mfe = 0, mae = 0;
        bool? stopHit = null, t1Hit = null, t2Hit = null;
        string? ambiguity = null;

        for (var i = 0; i < completedBarsAfterEntry.Count; i++)
        {
            var (high, low, _) = completedBarsAfterEntry[i];
            var favor = isLong ? high - entry : entry - low;
            var adverse = isLong ? entry - low : high - entry;
            mfe = Math.Max(mfe, favor);
            mae = Math.Max(mae, adverse);

            var hitStop = isLong ? low <= stop : high >= stop;
            var hitT1 = isLong ? high >= t1 : low <= t1;
            var hitT2 = t2 is not null && (isLong ? high >= t2 : low <= t2);

            if (hitStop && hitT1)
            {
                if (_policy == SameBarAmbiguityPolicy.MarkAmbiguous)
                {
                    ambiguity = "ambiguous-same-bar";
                    stopHit = null;
                    t1Hit = null;
                }
                else if (_policy == SameBarAmbiguityPolicy.TargetFirst)
                {
                    ambiguity = "target-first-same-bar";
                    stopHit = false;
                    t1Hit = true;
                    if (hitT2) t2Hit = true;
                }
                else
                {
                    ambiguity = _policy == SameBarAmbiguityPolicy.LowerTimeframeResolve
                        ? "ltf-unavailable-stop-first"
                        : "stop-first-same-bar";
                    stopHit = true;
                    t1Hit = false;
                }
                outcome.ElapsedBars = i + 1;
                break;
            }

            if (hitStop)
            {
                stopHit = true;
                outcome.ElapsedBars = i + 1;
                break;
            }

            if (hitT1)
            {
                t1Hit = true;
                if (hitT2) t2Hit = true;
                outcome.ElapsedBars = i + 1;
                if (hitT2) break;
            }
        }

        outcome.MfePoints = decimal.Round(mfe, 2);
        outcome.MaePoints = decimal.Round(mae, 2);
        outcome.StopHit = stopHit;
        outcome.Target1Hit = t1Hit;
        outcome.Target2Hit = t2Hit;
        outcome.AmbiguityStatus = ambiguity;
        var risk = Math.Abs(entry - stop);
        if (stopHit == true)
            outcome.OutcomeR = -1m;
        else if (t2Hit == true && risk > 0)
            outcome.OutcomeR = decimal.Round(Math.Abs((t2!.Value) - entry) / risk, 2);
        else if (t1Hit == true && risk > 0)
            outcome.OutcomeR = decimal.Round(Math.Abs(t1 - entry) / risk, 2);
        else if (completedBarsAfterEntry.Count >= 1 && stopHit is null && t1Hit is null)
            outcome.AmbiguityStatus ??= "open";
        outcome.ResolvedAtUtc = DateTimeOffset.UtcNow;
        return outcome;
    }
}

public static class OpportunityConfigStore
{
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MBEdgeGuard",
        "opportunity",
        "engine-config.json");

    public static OpportunityEngineConfig LoadOrDefault(string? path = null)
    {
        path ??= DefaultPath;
        if (!File.Exists(path))
            return OpportunityEngineConfig.CreateDefaults();
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<OpportunityEngineConfig>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? OpportunityEngineConfig.CreateDefaults();
    }

    public static void Save(OpportunityEngineConfig config, string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }));
    }

    public static OpportunityEngineConfig ResetToDefaults(string? path = null)
    {
        var defaults = OpportunityEngineConfig.CreateDefaults();
        Save(defaults, path);
        return defaults;
    }
}

public static class ValidationBindingGuard
{
    public static bool BindingMatches(
        ValidationBinding binding,
        OpportunityCandidate candidate,
        string instrumentFamily)
    {
        if (!string.Equals(binding.PatternId, candidate.PatternId.ToString(), StringComparison.OrdinalIgnoreCase))
            return false;
        if (!string.Equals(binding.PatternVersion, candidate.PatternVersion, StringComparison.Ordinal))
            return false;
        if (!string.Equals(binding.ConfigurationHash, candidate.ConfigurationHash, StringComparison.OrdinalIgnoreCase))
            return false;
        if (!string.IsNullOrEmpty(binding.InstrumentFamily)
            && !instrumentFamily.Contains(binding.InstrumentFamily, StringComparison.OrdinalIgnoreCase)
            && !binding.InstrumentFamily.Contains(instrumentFamily, StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }

    public static ResearchLabel ResolveLabel(
        OpportunityCandidate candidate,
        ValidationBinding? binding,
        string instrumentFamily,
        bool reportActivated)
    {
        if (reportActivated && binding is not null && BindingMatches(binding, candidate, instrumentFamily))
            return ResearchLabel.Validated;
        if (candidate.ResearchLabel == ResearchLabel.ResearchEligible)
            return ResearchLabel.ResearchEligible;
        return ResearchLabel.UnvalidatedCandidate;
    }
}
