using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EdgeGuard.Opportunity.FrozenLiveDebug;

/// <summary>
/// Ensures the live Opportunity Engine binds to the exact frozen research config
/// (hash 8642781541a42b02). Does not alter strategy thresholds — it loads the
/// already-frozen production research config that produced the verified result.
/// </summary>
public static class FrozenLiveConfigBinder
{
    public const string FrozenConfigHash = FrozenLiveDebugConstants.FrozenConfigHash;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// Load or seed AppData engine-config.json so its effective hash equals the frozen hash.
    /// Returns the bound config and a diagnostic note.
    /// </summary>
    public static (OpportunityEngineConfig Config, string Note, bool WasSeeded) EnsureBound(
        string engineConfigPath,
        TextWriter? log = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(engineConfigPath)!);

        if (File.Exists(engineConfigPath))
        {
            try
            {
                var existing = OpportunityConfigStore.LoadOrDefault(engineConfigPath);
                var hash = existing.ComputeConfigurationHash();
                if (string.Equals(hash, FrozenConfigHash, StringComparison.OrdinalIgnoreCase))
                {
                    log?.WriteLine($"[frozen-live-config] already bound hash={hash}");
                    return (existing, "already-bound", false);
                }

                log?.WriteLine(
                    $"[frozen-live-config] WRONG HASH live={hash} expected={FrozenConfigHash} — reseeding from frozen research production config");
            }
            catch (Exception ex)
            {
                log?.WriteLine($"[frozen-live-config] corrupt engine-config ({ex.Message}) — reseeding");
            }
        }
        else
        {
            log?.WriteLine("[frozen-live-config] engine-config.json missing — seeding from frozen research production config");
        }

        var frozen = LoadFrozenResearchConfig(log);
        OpportunityConfigStore.Save(frozen, engineConfigPath);
        var verify = frozen.ComputeConfigurationHash();
        if (!string.Equals(verify, FrozenConfigHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"Frozen config binder produced hash {verify}, expected {FrozenConfigHash}. Refusing to start with wrong binding.");

        // Also persist a provenance sidecar (does not affect hash).
        File.WriteAllText(
            Path.Combine(Path.GetDirectoryName(engineConfigPath)!, "frozen-config-binding.json"),
            JsonSerializer.Serialize(new
            {
                schemaVersion = FrozenLiveDebugConstants.SchemaVersion,
                boundUtc = DateTimeOffset.UtcNow,
                effectiveConfigHash = verify,
                frozenProfileHash = FrozenLiveDebugConstants.FrozenProfileHash,
                hypothesisId = FrozenLiveDebugConstants.HypothesisId,
                source = "opportunity-research-production.json / embedded frozen effective",
                note = "Live Opportunity Engine bound to verified Frozen Scalper config. Thresholds unchanged."
            }, Json));

        log?.WriteLine($"[frozen-live-config] seeded hash={verify} path={engineConfigPath}");
        return (frozen, "seeded-from-frozen-research", true);
    }

    public static OpportunityEngineConfig LoadFrozenResearchConfig(TextWriter? log = null)
    {
        foreach (var path in CandidateResearchConfigPaths())
        {
            if (!File.Exists(path)) continue;
            try
            {
                var load = OpportunityEngineConfigLoader.LoadResearchConfig(path, log);
                if (string.Equals(load.EffectiveConfigHash, FrozenConfigHash, StringComparison.OrdinalIgnoreCase))
                {
                    log?.WriteLine($"[frozen-live-config] loaded research config from {path}");
                    return load.Effective;
                }
                log?.WriteLine($"[frozen-live-config] skip {path} hash={load.EffectiveConfigHash}");
            }
            catch (Exception ex)
            {
                log?.WriteLine($"[frozen-live-config] skip {path}: {ex.Message}");
            }
        }

        // Embedded fallback — values that produce hash 8642781541a42b02 (verified).
        var embedded = BuildEmbeddedFrozenConfig();
        var h = embedded.ComputeConfigurationHash();
        if (!string.Equals(h, FrozenConfigHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"Embedded frozen config hash {h} != {FrozenConfigHash}. Refusing.");
        log?.WriteLine("[frozen-live-config] using embedded frozen effective config");
        return embedded;
    }

    /// <summary>
    /// Exact frozen research production values (Target1R=1.5, MinRR=1.2, MaxTrig=2.5, …).
    /// Must remain byte-compatible with config/opportunity-research-production.json.
    /// </summary>
    public static OpportunityEngineConfig BuildEmbeddedFrozenConfig()
    {
        var cfg = OpportunityEngineConfig.CreateDefaults();
        cfg.Version = "opportunity-engine-1.0.0";
        cfg.MinTrendEfficiency15m = 0.45m;
        cfg.PullbackRetraceFraction = 0.35m;
        cfg.Target1R = 1.5m;
        cfg.Target2R = 2.5m;
        cfg.MinRewardToRisk = 1.2m;
        cfg.SlippageTicks = 1;
        cfg.CommissionRoundTrip = 5.0m;
        cfg.MaxRiskPoints = 40m;
        cfg.MaxRiskPointsMnq = 20m;
        cfg.MaxRiskPointsNq = 40m;
        cfg.MaxRiskAtrMultiple = 2.0m;
        cfg.MaxTriggerDistanceAtrMultiple = 2.5m;
        cfg.SetupExpiryBars = 12;
        cfg.HysteresisScoreMargin = 8;
        cfg.MinimumRuleAlignmentForRanking = 45;
        cfg.ResearchEligibleObservationCount = 25;
        cfg.SameBarAmbiguity = SameBarAmbiguityPolicy.StopFirst;
        cfg.NewsPolicy = NewsPolicy.Informational;
        cfg.PatternEnabled = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
        {
            [nameof(OpportunityPatternId.TrendPullbackContinuation)] = true,
            [nameof(OpportunityPatternId.VwapReclaim)] = true,
            [nameof(OpportunityPatternId.VwapRejection)] = true,
            [nameof(OpportunityPatternId.RangeBreakoutRetest)] = true,
            [nameof(OpportunityPatternId.FailedBreakoutReversal)] = true,
            [nameof(OpportunityPatternId.CompressionExpansion)] = true
        };
        return cfg;
    }

    private static IEnumerable<string> CandidateResearchConfigPaths()
    {
        // Repo checkout (dev)
        yield return Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "config", "opportunity-research-production.json"));
        yield return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "OneDrive", "Desktop", "MBEdgeGuard", "config", "opportunity-research-production.json");
        // AppData mirror
        yield return Path.Combine(FrozenLiveDebugConstants.AppDataRoot, "opportunity", "opportunity-research-production.json");
        // Next to Host release
        yield return Path.Combine(AppContext.BaseDirectory, "config", "opportunity-research-production.json");
        yield return Path.Combine(AppContext.BaseDirectory, "opportunity-research-production.json");
    }

    public static string FormatPacific(DateTimeOffset utc)
    {
        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById(
                OperatingSystem.IsWindows() ? "Pacific Standard Time" : "America/Los_Angeles");
            return TimeZoneInfo.ConvertTime(utc, tz).ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);
        }
        catch
        {
            return utc.ToString("o", CultureInfo.InvariantCulture);
        }
    }
}
