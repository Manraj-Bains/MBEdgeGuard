using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EdgeGuard.Opportunity;

public enum TradingMode
{
    OpportunityEngine = 0,
    SelectiveScalper = 1
}

public sealed class TradingModeDefinition
{
    public required TradingMode Mode { get; init; }
    public required string DisplayName { get; init; }
    public required string ShortLabel { get; init; }
    public required string Summary { get; init; }
    public required string Version { get; init; }
}

public sealed class TradingModeRiskPolicy
{
    public decimal MinRewardToRisk { get; init; } = 1.5m;
    public decimal MaxRiskPointsMnq { get; init; } = 12m;
    public decimal MaxRiskPointsNq { get; init; } = 24m;
    public decimal MaxTriggerDistanceAtrMultiple { get; init; } = 1.25m;
    public decimal? MinRelativeVolume { get; init; } = 1.0m;
    public decimal MinTrendEfficiency15m { get; init; } = 0.50m;
    public bool RequireMesAgreement { get; init; } = true;
    public decimal? MinAtr5 { get; init; }
    public decimal? MaxAtr5 { get; init; }
}

public sealed class TradingModeLifecyclePolicy
{
    public int MaxSetupAgeBars { get; init; } = 8;
    public int MaxHoldingBars { get; init; } = 10;
    public int CooldownBarsAfterInvalidation { get; init; } = 6;
    public int CooldownMinutesAfterInvalidation { get; init; } = 15;
    public int MaxPromotedCandidatesPerDay { get; init; } = 3;
    public bool OnePositionPerInstrument { get; init; } = true;
    public bool BestRankedOnly { get; init; } = true;
}

public sealed class TradingModeEligibilityPolicy
{
    /// <summary>Only ResearchSupported / Validated may become Today's Best.</summary>
    public bool RequireResearchSupportedOrValidated { get; init; } = true;
    public bool RejectPreliminaryAndNegative { get; init; } = true;
    public bool RequireFreshData { get; init; } = true;
    public bool RequireHealthyPrimaries { get; init; } = true;
    public HashSet<string> PromotablePatternDirections { get; init; } =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "VwapReclaim:Long",
            "VwapReclaim:Short"
        };
    public List<string> AllowedSessions { get; init; } = ["Opening drive", "Regular session", "Power hour"];
    public List<string> ExcludedSessions { get; init; } = ["Lunch", "Closing auction"];
}

public sealed class TradingModeRankingPolicy
{
    public bool ResearchFirst { get; init; } = true;
    public bool BestRankedOnly { get; init; } = true;
    public int HysteresisScoreMargin { get; init; } = 10;
}

public sealed class TradingModeAlertPolicy
{
    public bool AlertOnCandidateReady { get; init; } = true;
    public bool AlertOnTriggerPending { get; init; } = false;
    public bool SoundEnabled { get; init; } = false;
    public int CooldownSeconds { get; init; } = 120;
}

public sealed class TradingModeResearchBinding
{
    public TradingMode Mode { get; init; }
    public string ModeVersion { get; init; } = string.Empty;
    public string StrategyConfigHash { get; set; } = string.Empty;
    public string PatternVersion { get; init; } = OpportunityVersions.PatternSetVersion;
    public string FillModel { get; init; } = "ConfirmationClose";
    public string CostModel { get; init; } = "CommissionPlusSlippageTicks";
    public string SessionTemplate { get; init; } = "CME-EquityIndex-RTH-Approx";
    public string ExposureMode { get; init; } = "OneInstrumentHypothetical";
    public string LiveProfilesRelativePath { get; init; } = string.Empty;
}

public sealed class TradingModeConfig
{
    public TradingMode Mode { get; init; }
    public string ModeVersion { get; init; } = "1.0.0";
    public string DisplayName { get; init; } = string.Empty;
    public OpportunityEngineConfig Engine { get; init; } = OpportunityEngineConfig.CreateDefaults();
    public TradingModeEligibilityPolicy Eligibility { get; init; } = new();
    public TradingModeRiskPolicy Risk { get; init; } = new();
    public TradingModeLifecyclePolicy Lifecycle { get; init; } = new();
    public TradingModeRankingPolicy Ranking { get; init; } = new();
    public TradingModeAlertPolicy Alerts { get; init; } = new();
    public TradingModeResearchBinding Research { get; init; } = new();

    public string ComputeConfigurationHash()
    {
        // Include mode identity so hashes never collide across modes.
        var payload = new
        {
            mode = Mode.ToString(),
            modeVersion = ModeVersion,
            engine = Engine,
            eligibility = Eligibility,
            risk = Risk,
            lifecycle = Lifecycle,
            ranking = Ranking,
            alerts = Alerts,
            research = new
            {
                Research.FillModel,
                Research.CostModel,
                Research.SessionTemplate,
                Research.ExposureMode,
                Research.PatternVersion
            }
        };
        var json = JsonSerializer.Serialize(payload, HashJson);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(bytes)[..16].ToLowerInvariant();
    }

    private static readonly JsonSerializerOptions HashJson = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };
}

public sealed class TradingModeState
{
    public TradingMode ActiveMode { get; set; } = TradingMode.OpportunityEngine;
    public string ActiveConfigHash { get; set; } = string.Empty;
    public string ActiveModeVersion { get; set; } = string.Empty;
    public DateTimeOffset? LastSwitchUtc { get; set; }
    public DateTimeOffset? CooldownUntilUtc { get; set; }
    public int PromotedReadyCountToday { get; set; }
    public DateOnly? PromotedReadyCountDay { get; set; }
    public string? LastAlertCandidateId { get; set; }
    public DateTimeOffset? LastAlertUtc { get; set; }
    public string? ActiveCandidateId { get; set; }
}

public static class TradingModeCatalog
{
    public const string SelectiveScalperVersion = "selective-scalper-1.0.0";
    public const string OpportunityEngineVersion = "opportunity-engine-1.0.0";

    public static TradingModeDefinition SelectiveScalper { get; } = new()
    {
        Mode = TradingMode.SelectiveScalper,
        DisplayName = "Selective Scalper",
        ShortLabel = "SELECTIVE SCALPER",
        Summary = "Fewer trades, tighter risk, shorter holds — research-gated; not claimed profitable.",
        Version = SelectiveScalperVersion
    };

    public static TradingModeDefinition OpportunityEngine { get; } = new()
    {
        Mode = TradingMode.OpportunityEngine,
        DisplayName = "Opportunity Engine",
        ShortLabel = "OPPORTUNITY ENGINE",
        Summary = "Broader intraday opportunity scanning across existing research-backed patterns.",
        Version = OpportunityEngineVersion
    };

    public static TradingModeDefinition Get(TradingMode mode) =>
        mode == TradingMode.SelectiveScalper ? SelectiveScalper : OpportunityEngine;

    public static bool TryParse(string? raw, out TradingMode mode)
    {
        mode = TradingMode.OpportunityEngine;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var s = raw.Trim().ToLowerInvariant().Replace('_', '-').Replace(' ', '-');
        if (s is "selective-scalper" or "selectivescalper" or "scalper")
        {
            mode = TradingMode.SelectiveScalper;
            return true;
        }
        if (s is "opportunity-engine" or "opportunityengine" or "opportunity")
        {
            mode = TradingMode.OpportunityEngine;
            return true;
        }
        return Enum.TryParse(raw, ignoreCase: true, out mode);
    }

    public static string WireLabel(TradingMode mode) => Get(mode).ShortLabel;

    public static string LiveProfilesPath(TradingMode mode)
    {
        var leaf = mode == TradingMode.SelectiveScalper
            ? Path.Combine("selective-scalper", "active-profiles.json")
            : Path.Combine("opportunity-engine", "active-profiles.json");
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MBEdgeGuard", "research", "live-profiles", leaf);
    }

    /// <summary>
    /// Opportunity Engine keeps loading the legacy default catalog for backward compatibility,
    /// falling back from the mode-specific path when empty.
    /// </summary>
    public static IReadOnlyList<Research.PatternResearchProfile> LoadProfilesForMode(TradingMode mode)
    {
        var modePath = LiveProfilesPath(mode);
        var profiles = Research.LiveResearchProfileCatalog.Load(modePath);
        if (profiles.Count > 0)
            return profiles;
        if (mode == TradingMode.OpportunityEngine)
            return Research.LiveResearchProfileCatalog.Load(); // legacy DefaultPath
        return [];
    }
}
