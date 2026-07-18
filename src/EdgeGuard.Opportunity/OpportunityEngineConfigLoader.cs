using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EdgeGuard.Opportunity;

/// <summary>
/// Loads OpportunityEngineConfig with case-insensitive JSON binding and fail-fast provenance.
/// Prevents the silent camelCase-ignore defect that invalidated run d88358542756.
/// </summary>
public static class OpportunityEngineConfigLoader
{
    public static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    /// <summary>Outcome-affecting keys that must be present in a research production config file.</summary>
    public static readonly string[] RequiredResearchKeys =
    [
        "target1R",
        "target2R",
        "minRewardToRisk",
        "slippageTicks",
        "commissionRoundTrip",
        "maxRiskPointsMnq",
        "setupExpiryBars",
        "sameBarAmbiguity",
        "patternEnabled"
    ];

    public sealed class LoadResult
    {
        public required OpportunityEngineConfig Effective { get; init; }
        public required string SourcePath { get; init; }
        public required string RawFileHash { get; init; }
        public required string DeserializedPreNormalizeHash { get; init; }
        public required string EffectiveConfigHash { get; init; }
        public bool UsedBuiltInDefaults { get; init; }
        public IReadOnlyList<string> NormalizationChanges { get; init; } = [];
        public IReadOnlyDictionary<string, JsonElement> BoundValues { get; init; }
            = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        public IReadOnlyList<string> RequiredKeysPresent { get; init; } = [];
        public string? FillModel { get; init; }
        public string? AmbiguityPolicy { get; init; }
        public string? SessionFiltersNote { get; init; }
    }

    public sealed class ConfigLoadException : Exception
    {
        public ConfigLoadException(string message) : base(message) { }
    }

    /// <summary>
    /// Load a research config file. Fail fast if required keys are missing or values
    /// would silently fall back to engine defaults.
    /// </summary>
    public static LoadResult LoadResearchConfig(
        string path,
        TextWriter? log = null,
        string fillModel = "ConfirmationClose",
        string? sessionFiltersNote = null)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new ConfigLoadException(
                $"Research config file missing or empty path: '{path}'. Refusing silently-defaulted research.");

        var fullPath = Path.GetFullPath(path);
        var rawText = File.ReadAllText(fullPath);
        var rawFileHash = Sha16(Encoding.UTF8.GetBytes(rawText));

        using var doc = JsonDocument.Parse(rawText, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        });
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new ConfigLoadException($"Config root must be a JSON object: {fullPath}");

        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var bound = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var prop in root.EnumerateObject())
        {
            present.Add(prop.Name);
            bound[prop.Name] = prop.Value.Clone();
        }

        var missing = RequiredResearchKeys
            .Where(k => !present.Contains(k))
            .ToList();
        if (missing.Count > 0)
        {
            throw new ConfigLoadException(
                $"Required config keys absent from {fullPath}: {string.Join(", ", missing)}. " +
                "Refuse silently falling back to OpportunityEngineConfig defaults.");
        }

        var defaults = OpportunityEngineConfig.CreateDefaults();
        var deserialized = JsonSerializer.Deserialize<OpportunityEngineConfig>(rawText, SerializerOptions)
                           ?? throw new ConfigLoadException($"Failed to deserialize {fullPath}");

        // Fail if outcome-affecting fields still equal factory defaults while the file claimed different values.
        AssertBound(fullPath, bound, "target1R", deserialized.Target1R, defaults.Target1R);
        AssertBound(fullPath, bound, "target2R", deserialized.Target2R, defaults.Target2R);
        AssertBound(fullPath, bound, "minRewardToRisk", deserialized.MinRewardToRisk, defaults.MinRewardToRisk);
        AssertBoundInt(fullPath, bound, "slippageTicks", deserialized.SlippageTicks, defaults.SlippageTicks);
        AssertBound(fullPath, bound, "commissionRoundTrip", deserialized.CommissionRoundTrip, defaults.CommissionRoundTrip);
        AssertBoundNullable(fullPath, bound, "maxRiskPointsMnq", deserialized.MaxRiskPointsMnq, defaults.MaxRiskPointsMnq);

        var preHash = deserialized.ComputeConfigurationHash();
        var beforeT1 = deserialized.Target1R;
        var beforeT2 = deserialized.Target2R;
        var effective = OpportunityEngineConfig.NormalizePostCostGeometry(Clone(deserialized));
        var changes = new List<string>();
        if (effective.Target1R != beforeT1)
            changes.Add($"Target1R {beforeT1} → {effective.Target1R} (NormalizePostCostGeometry)");
        if (effective.Target2R != beforeT2)
            changes.Add($"Target2R {beforeT2} → {effective.Target2R} (NormalizePostCostGeometry)");

        var result = new LoadResult
        {
            Effective = effective,
            SourcePath = fullPath,
            RawFileHash = rawFileHash,
            DeserializedPreNormalizeHash = preHash,
            EffectiveConfigHash = effective.ComputeConfigurationHash(),
            UsedBuiltInDefaults = false,
            NormalizationChanges = changes,
            BoundValues = bound,
            RequiredKeysPresent = RequiredResearchKeys.ToList(),
            FillModel = fillModel,
            AmbiguityPolicy = effective.SameBarAmbiguity.ToString(),
            SessionFiltersNote = sessionFiltersNote
                ?? "Opportunity Engine research: no session-segment filter (all session segments eligible unless pattern rejects)."
        };

        LogEffective(result, log);
        return result;
    }

    public static void WriteEffectiveConfigJson(string runDirectory, LoadResult load)
    {
        Directory.CreateDirectory(runDirectory);
        var payload = BuildEffectivePayload(load);
            File.WriteAllText(
            Path.Combine(runDirectory, "effective-config.json"),
            JsonSerializer.Serialize(payload, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            }));
    }

    public static void WriteConfigBindingAudit(string runDirectory, LoadResult load, object? extra = null)
    {
        Directory.CreateDirectory(runDirectory);
        var payload = new
        {
            generatedUtc = DateTimeOffset.UtcNow,
            sourcePath = load.SourcePath,
            rawFileHash = load.RawFileHash,
            deserializedPreNormalizeHash = load.DeserializedPreNormalizeHash,
            effectiveConfigHash = load.EffectiveConfigHash,
            usedBuiltInDefaults = load.UsedBuiltInDefaults,
            normalizationChanges = load.NormalizationChanges,
            requiredKeysPresent = load.RequiredKeysPresent,
            fillModel = load.FillModel,
            ambiguityPolicy = load.AmbiguityPolicy,
            sessionFilters = load.SessionFiltersNote,
            effective = SnapshotEffective(load.Effective),
            rejectedIncompatibleRuns = new[]
            {
                new
                {
                    runId = "d88358542756",
                    configurationHash = "d2328888b2c24d32",
                    reason =
                        "camelCase JSON unbound under case-sensitive STJ; runtime Target1R≈1.05 / MinRR=0.8 defaults — incompatible with corrected binding."
                }
            },
            extra
        };
        File.WriteAllText(
            Path.Combine(runDirectory, "config-binding-audit.json"),
            JsonSerializer.Serialize(payload, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            }));
    }

    public static object BuildCacheCompatibilityAudit(
        LoadResult load,
        string newRunId,
        string patternSetVersion = "opportunity-patterns-1.0.0")
    {
        return new
        {
            generatedUtc = DateTimeOffset.UtcNow,
            newRunId,
            currentEffectiveConfigHash = load.EffectiveConfigHash,
            currentRawFileHash = load.RawFileHash,
            outcomeAffectingFields = new
            {
                patternSetVersion,
                target1R = load.Effective.Target1R,
                target2R = load.Effective.Target2R,
                minRewardToRisk = load.Effective.MinRewardToRisk,
                stopGeometry = new
                {
                    load.Effective.StopBufferTicks,
                    load.Effective.MinStopAtrMultiple,
                    load.Effective.MaxStopAtrMultiple,
                    load.Effective.MaxRiskPointsMnq,
                    load.Effective.MaxRiskPointsNq,
                    load.Effective.MaxRiskAtrMultiple
                },
                fillModel = load.FillModel,
                slippageTicks = load.Effective.SlippageTicks,
                slippageInterpretation = "1 adverse tick on entry only; no exit slippage tick",
                commissionRoundTripUsd = load.Effective.CommissionRoundTrip,
                commissionScope = "round-trip-per-contract",
                ambiguityPolicy = load.AmbiguityPolicy,
                setupExpiryBars = load.Effective.SetupExpiryBars,
                confirmationModel = "MES soft agreement via pattern conditions",
                sessionFilters = load.SessionFiltersNote
            },
            incompatibleCaches = new[]
            {
                new
                {
                    runId = "d88358542756",
                    configurationHash = "d2328888b2c24d32",
                    compatible = false,
                    reason =
                        "Different Target1R/MinRR (≈1.05/0.8 vs corrected effective). Outcomes must not be reused."
                }
            },
            policy =
                "Cached outcomes are compatible only when all outcome-affecting fields match. Cross-hash reuse is forbidden."
        };
    }

    public static object BuildEffectivePayload(LoadResult load) => new
    {
        schemaVersion = "effective-config-1.0.0",
        generatedUtc = DateTimeOffset.UtcNow,
        sourceConfigPath = load.SourcePath,
        rawConfigHash = load.RawFileHash,
        deserializedPreNormalizeHash = load.DeserializedPreNormalizeHash,
        effectiveConfigHash = load.EffectiveConfigHash,
        usedBuiltInDefaults = load.UsedBuiltInDefaults,
        normalizationChanges = load.NormalizationChanges,
        fillModel = load.FillModel,
        ambiguityPolicy = load.AmbiguityPolicy,
        sessionFilters = load.SessionFiltersNote,
        costModelDisclosure =
            "$5 round-trip commission per fill; 1 adverse tick on entry; no exit slippage (configured model).",
        effective = SnapshotEffective(load.Effective)
    };

    private static object SnapshotEffective(OpportunityEngineConfig c) => new
    {
        c.Version,
        c.Target1R,
        c.Target2R,
        c.MinRewardToRisk,
        c.SlippageTicks,
        commissionRoundTripUsd = c.CommissionRoundTrip,
        c.MaxRiskPoints,
        c.MaxRiskPointsMnq,
        c.MaxRiskPointsNq,
        c.MaxRiskAtrMultiple,
        c.MaxTriggerDistanceAtrMultiple,
        c.SetupExpiryBars,
        c.MinTrendEfficiency15m,
        c.StopBufferTicks,
        c.TriggerBufferTicks,
        sameBarAmbiguity = c.SameBarAmbiguity.ToString(),
        newsPolicy = c.NewsPolicy.ToString(),
        patternEnabled = c.PatternEnabled
    };

    private static void LogEffective(LoadResult load, TextWriter? log)
    {
        if (log is null) return;
        var c = load.Effective;
        log.WriteLine("[config] === Effective research configuration ===");
        log.WriteLine($"[config] source: {load.SourcePath}");
        log.WriteLine($"[config] rawFileHash={load.RawFileHash}");
        log.WriteLine($"[config] effectiveHash={load.EffectiveConfigHash}");
        log.WriteLine($"[config] usedDefaults={load.UsedBuiltInDefaults}");
        log.WriteLine($"[config] target1R={c.Target1R} target2R={c.Target2R} minRewardToRisk={c.MinRewardToRisk}");
        log.WriteLine($"[config] slippageTicks={c.SlippageTicks} commissionRoundTripUsd={c.CommissionRoundTrip}");
        log.WriteLine($"[config] fillModel={load.FillModel} ambiguity={load.AmbiguityPolicy}");
        log.WriteLine($"[config] maxRiskPointsMnq={c.MaxRiskPointsMnq} maxRiskPointsNq={c.MaxRiskPointsNq} maxRiskPoints={c.MaxRiskPoints}");
        log.WriteLine($"[config] setupExpiryBars={c.SetupExpiryBars}");
        log.WriteLine($"[config] patterns: {string.Join(", ", c.PatternEnabled.Where(kv => kv.Value).Select(kv => kv.Key))}");
        log.WriteLine($"[config] sessionFilters: {load.SessionFiltersNote}");
        if (load.NormalizationChanges.Count > 0)
            log.WriteLine($"[config] normalization: {string.Join("; ", load.NormalizationChanges)}");
        else
            log.WriteLine("[config] normalization: (none)");
    }

    private static void AssertBound(
        string path, IReadOnlyDictionary<string, JsonElement> bound,
        string key, decimal actual, decimal factoryDefault)
    {
        if (!TryGetDecimal(bound, key, out var expected))
            throw new ConfigLoadException($"Key '{key}' present but not a number in {path}");
        if (actual != expected)
        {
            throw new ConfigLoadException(
                $"Config binding failed for '{key}' in {path}: JSON={expected}, bound={actual}. " +
                "Silent default fallback is not allowed.");
        }
        // If JSON equals factory default, that's fine — user intentionally set that value.
        _ = factoryDefault;
    }

    private static void AssertBoundInt(
        string path, IReadOnlyDictionary<string, JsonElement> bound,
        string key, int actual, int factoryDefault)
    {
        if (!TryGetDecimal(bound, key, out var expectedDec))
            throw new ConfigLoadException($"Key '{key}' present but not a number in {path}");
        var expected = (int)expectedDec;
        if (actual != expected)
        {
            throw new ConfigLoadException(
                $"Config binding failed for '{key}' in {path}: JSON={expected}, bound={actual}.");
        }
        _ = factoryDefault;
    }

    private static void AssertBoundNullable(
        string path, IReadOnlyDictionary<string, JsonElement> bound,
        string key, decimal? actual, decimal? factoryDefault)
    {
        if (!TryGetDecimal(bound, key, out var expected))
            throw new ConfigLoadException($"Key '{key}' present but not a number in {path}");
        if (actual != expected)
        {
            throw new ConfigLoadException(
                $"Config binding failed for '{key}' in {path}: JSON={expected}, bound={actual}.");
        }
        _ = factoryDefault;
    }

    private static bool TryGetDecimal(IReadOnlyDictionary<string, JsonElement> bound, string key, out decimal value)
    {
        value = 0;
        if (!bound.TryGetValue(key, out var el))
            return false;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetDecimal(out value))
            return true;
        if (el.ValueKind == JsonValueKind.String
            && decimal.TryParse(el.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out value))
            return true;
        return false;
    }

    private static OpportunityEngineConfig Clone(OpportunityEngineConfig src) =>
        JsonSerializer.Deserialize<OpportunityEngineConfig>(
            JsonSerializer.Serialize(src, SerializerOptions), SerializerOptions)
        ?? throw new ConfigLoadException("Clone failed");

    private static string Sha16(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes))[..16].ToLowerInvariant();

    /// <summary>
    /// True when a persisted candidate's configuration hash matches the current effective hash.
    /// </summary>
    public static bool OutcomesCompatibleWithEffectiveHash(
        string? candidateConfigHash,
        string effectiveConfigHash) =>
        !string.IsNullOrWhiteSpace(candidateConfigHash)
        && string.Equals(candidateConfigHash, effectiveConfigHash, StringComparison.OrdinalIgnoreCase);

    /// <summary>Known runs that must never be reused under corrected geometry.</summary>
    public static bool IsKnownIncompatibleLegacyRun(string? runId) =>
        string.Equals(runId, "d88358542756", StringComparison.OrdinalIgnoreCase);
}
