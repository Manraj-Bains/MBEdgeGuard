using System.Text.Json;
using System.Text.Json.Serialization;
using EdgeGuard.Opportunity.FrozenLiveDebug;

namespace EdgeGuard.Opportunity.AutonomousExecution;

public enum ExecutionAdapterKind
{
    InternalPaperSim = 0,
    NinjaTraderSim = 1
}

/// <summary>
/// Host-enforced autonomous execution policy. Separate from frozen strategy config.
/// Never enables live-account submission.
/// </summary>
public sealed class AutonomousExecutionOptions
{
    public const string FileName = "autonomous-execution.json";

    /// <summary>Master feature flag. When false, coordinator is inert.</summary>
    public bool FeatureEnabled { get; set; }

    public ExecutionMode Mode { get; set; } = ExecutionMode.Disabled;

    public string InstrumentFilter { get; set; } = "MNQ";
    public int Quantity { get; set; } = 1;
    public int MaxConcurrentPositions { get; set; } = 1;
    public bool AllowPyramiding { get; set; }
    public bool AllowAddToLosers { get; set; }

    public decimal DailyBotLossLimitUsd { get; set; } = 150m;
    public int ConsecutiveLossLock { get; set; } = 3;
    public int DailyCompletedTradeCap { get; set; } = 25;
    public int EntryRetryCount { get; set; }
    public bool AutoRearm { get; set; }

    /// <summary>Approved SIM account names only.</summary>
    public List<string> AllowedSimAccountNames { get; set; } = ["Sim101"];

    public string SelectedAccount { get; set; } = "Sim101";

    /// <summary>Max age of a frozen publication before execution rejects it.</summary>
    public int MaxCandidateAgeSeconds { get; set; } = 120;

    /// <summary>Central Time session cutoff hour (24h). Default 15:45 CT with buffer.</summary>
    public int SessionCutoffHourCt { get; set; } = 15;
    public int SessionCutoffMinuteCt { get; set; } = 45;
    public int SessionCutoffBufferMinutes { get; set; } = 5;
    public bool UseSessionCutoff { get; set; } = true;

    public ExecutionAdapterKind AdapterKind { get; set; } = ExecutionAdapterKind.InternalPaperSim;
    public int CommandAckTimeoutSeconds { get; set; } = 5;
    public int ReconcileTimeoutSeconds { get; set; } = 10;
    public int MarketPublishHz { get; set; } = 5;
    public int CriticalQueueCapacity { get; set; } = 512;
    public int ReplaceableQueueCapacity { get; set; } = 64;
    public int WriteTimeoutMs { get; set; } = 250;
    public int DiagnosticsIntervalSeconds { get; set; } = 2;

    public int ProtectiveConfirmTimeoutSeconds { get; set; } = 5;
    public int OrderAckTimeoutSeconds { get; set; } = 5;
    public int MaxHostBridgeClockSkewSeconds { get; set; } = 30;
    public int MarketDataStaleSeconds { get; set; } = 90;
    public decimal TickSize { get; set; } = 0.25m;
    public decimal PointValueMnq { get; set; } = 2m;

    public string ExpectedProfileHash { get; set; } = FrozenLiveDebugConstants.FrozenProfileHash;
    public string ExpectedConfigHash { get; set; } = FrozenLiveDebugConstants.FrozenConfigHash;

    public static AutonomousExecutionOptions CreateDefaults() => new();

    public static string DefaultPath(string? appDataRoot = null)
    {
        var root = appDataRoot ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MBEdgeGuard");
        return Path.Combine(root, "autonomous-execution", "v1", FileName);
    }

    public static string RootDirectory(string? appDataRoot = null)
    {
        var root = appDataRoot ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MBEdgeGuard");
        return Path.Combine(root, "autonomous-execution", "v1");
    }

    public static AutonomousExecutionOptions LoadOrDefault(string? path = null)
    {
        var p = path ?? DefaultPath();
        try
        {
            if (!File.Exists(p))
            {
                var defaults = CreateDefaults();
                TrySave(defaults, p);
                return defaults;
            }

            var loaded = JsonSerializer.Deserialize<AutonomousExecutionOptions>(File.ReadAllText(p), JsonOpts);
            if (loaded is null) return CreateDefaults();
            Sanitize(loaded);
            // The supervised Sim101 exception is session-scoped and never restored.
            loaded.UseSessionCutoff = true;
            return loaded;
        }
        catch
        {
            return CreateDefaults();
        }
    }

    public static void TrySave(AutonomousExecutionOptions options, string? path = null)
    {
        try
        {
            var p = path ?? DefaultPath();
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            Sanitize(options);
            File.WriteAllText(p, JsonSerializer.Serialize(options, JsonPretty));
        }
        catch
        {
            /* never break Host startup */
        }
    }

    public static void Sanitize(AutonomousExecutionOptions o)
    {
        // Never allow live submission mode.
        if (o.Mode != ExecutionMode.Disabled && o.Mode != ExecutionMode.SimOnly)
            o.Mode = ExecutionMode.Disabled;
        o.Quantity = Math.Clamp(o.Quantity, 1, 1);
        o.MaxConcurrentPositions = 1;
        o.AllowPyramiding = false;
        o.AllowAddToLosers = false;
        o.AutoRearm = false;
        o.EntryRetryCount = 0;
        o.ExpectedProfileHash = FrozenLiveDebugConstants.FrozenProfileHash;
        o.ExpectedConfigHash = FrozenLiveDebugConstants.FrozenConfigHash;
        if (o.AllowedSimAccountNames.Count == 0)
            o.AllowedSimAccountNames = ["Sim101"];
        if (string.IsNullOrWhiteSpace(o.SelectedAccount))
            o.SelectedAccount = o.AllowedSimAccountNames[0];
        if (!o.AllowedSimAccountNames.Any(a => string.Equals(a, o.SelectedAccount, StringComparison.OrdinalIgnoreCase)))
            o.SelectedAccount = o.AllowedSimAccountNames[0];
        if (o.AdapterKind is not (ExecutionAdapterKind.InternalPaperSim or ExecutionAdapterKind.NinjaTraderSim))
            o.AdapterKind = ExecutionAdapterKind.InternalPaperSim;
        o.CommandAckTimeoutSeconds = Math.Clamp(o.CommandAckTimeoutSeconds, 1, 120);
        o.ReconcileTimeoutSeconds = Math.Clamp(o.ReconcileTimeoutSeconds, 1, 120);
        o.MarketPublishHz = Math.Clamp(o.MarketPublishHz, 1, 60);
        o.CriticalQueueCapacity = Math.Clamp(o.CriticalQueueCapacity, 16, 4096);
        o.ReplaceableQueueCapacity = Math.Clamp(o.ReplaceableQueueCapacity, 8, 512);
        o.WriteTimeoutMs = Math.Clamp(o.WriteTimeoutMs, 50, 5000);
        o.DiagnosticsIntervalSeconds = Math.Clamp(o.DiagnosticsIntervalSeconds, 1, 60);
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly JsonSerializerOptions JsonPretty = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };
}
