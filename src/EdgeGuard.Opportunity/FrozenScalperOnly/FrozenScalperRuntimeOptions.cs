using System.Text.Json;
using System.Text.Json.Serialization;
using EdgeGuard.Opportunity.FrozenLiveDebug;

namespace EdgeGuard.Opportunity.FrozenScalperOnly;

/// <summary>
/// Host-enforced Frozen Scalper Only runtime policy.
/// Separate from OpportunityEngineConfig so it cannot change the sealed config hash.
/// </summary>
public sealed class FrozenScalperRuntimeOptions
{
    public const string FileName = "frozen-scalper-runtime.json";

    public bool FrozenScalperOnly { get; set; } = true;
    public bool EnableSelectiveScalper { get; set; } = false;
    public bool EnableForwardSelectiveTracker { get; set; } = false;
    public bool EnableForwardIntradayTracker { get; set; } = false;
    public bool EnableResearchOpportunityTracker { get; set; } = false;
    public bool EnableExperimentalPatterns { get; set; } = false;
    public bool EnableNotifications { get; set; } = false;
    public bool EnableBrokerExecution { get; set; } = false;
    public bool EnableExtendedAnalytics { get; set; } = false;
    public bool EnableOrderFlowRecorder { get; set; } = false;
    public bool EnableActiveScalper { get; set; } = false;
    public bool EnableResearchPersistence { get; set; } = false;
    public bool EnableLearning { get; set; } = false;

    public string FrozenProfileHash { get; set; } = FrozenLiveDebugConstants.FrozenProfileHash;
    public string FrozenConfigHash { get; set; } = FrozenLiveDebugConstants.FrozenConfigHash;

    public static FrozenScalperRuntimeOptions CreateDefaults() => new();

    public static string DefaultPath(string? appDataRoot = null)
    {
        var root = appDataRoot ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MBEdgeGuard");
        return Path.Combine(root, "opportunity", FileName);
    }

    public static FrozenScalperRuntimeOptions LoadOrDefault(string? path = null)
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

            var loaded = JsonSerializer.Deserialize<FrozenScalperRuntimeOptions>(
                File.ReadAllText(p), JsonOpts);
            if (loaded is null) return CreateDefaults();
            // Always re-assert sealed identity — never allow file to drift hashes.
            loaded.FrozenProfileHash = FrozenLiveDebugConstants.FrozenProfileHash;
            loaded.FrozenConfigHash = FrozenLiveDebugConstants.FrozenConfigHash;
            // Broker execution is permanently refused regardless of file contents.
            loaded.EnableBrokerExecution = false;
            return loaded;
        }
        catch
        {
            return CreateDefaults();
        }
    }

    public static void TrySave(FrozenScalperRuntimeOptions options, string? path = null)
    {
        try
        {
            var p = path ?? DefaultPath();
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            options.EnableBrokerExecution = false;
            options.FrozenProfileHash = FrozenLiveDebugConstants.FrozenProfileHash;
            options.FrozenConfigHash = FrozenLiveDebugConstants.FrozenConfigHash;
            File.WriteAllText(p, JsonSerializer.Serialize(options, JsonPretty));
        }
        catch
        {
            /* never break Host startup */
        }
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
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
}
