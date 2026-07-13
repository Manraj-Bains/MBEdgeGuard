using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using EdgeGuard.Analytics;

namespace EdgeGuard.Validation;

public sealed class ResearchReport
{
    public int SchemaVersion { get; set; } = 1;
    public string StrategyVersion { get; set; } = string.Empty;
    public string AnalyticsVersion { get; set; } = string.Empty;
    public string Instrument { get; set; } = string.Empty;
    public string? ContractDetails { get; set; }
    public string DateRange { get; set; } = string.Empty;
    public string InSampleRange { get; set; } = string.Empty;
    public string OutOfSampleRange { get; set; } = string.Empty;
    public string WalkForwardConfiguration { get; set; } = string.Empty;
    public int TotalTrades { get; set; }
    public int LongTrades { get; set; }
    public int ShortTrades { get; set; }
    public decimal GrossPnl { get; set; }
    public decimal NetPnl { get; set; }
    public decimal Commissions { get; set; }
    public decimal SlippageAssumption { get; set; }
    public decimal ExpectancyR { get; set; }
    public decimal ProfitFactor { get; set; }
    public decimal WinRate { get; set; }
    public decimal AverageWin { get; set; }
    public decimal AverageLoss { get; set; }
    public decimal MaximumDrawdown { get; set; }
    public int ConsecutiveLosses { get; set; }
    public List<string> WalkForwardSegmentResults { get; set; } = [];
    public string ParameterSensitivitySummary { get; set; } = string.Empty;
    public string ReviewerNotes { get; set; } = string.Empty;
    public string SourceExportHash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }
}

public sealed class ValidationRequirements
{
    public int MinimumTrades { get; init; } = 30;
    public bool RequireOutOfSample { get; init; } = true;
    public bool RequireFeesAndSlippage { get; init; } = true;
    public bool RequireWalkForward { get; init; } = true;
    public string ExpectedStrategyVersion { get; init; } = AnalyticsVersions.StrategyVersion;
    public string ExpectedAnalyticsVersion { get; init; } = AnalyticsVersions.AnalyticsVersion;
    public string ExpectedInstrument { get; init; } = string.Empty;
}

public sealed class ValidationResult
{
    public bool SchemaValid { get; init; }
    public bool MeetsAutomatedGates { get; init; }
    public List<string> Failures { get; init; } = [];
    public string ReportHash { get; init; } = string.Empty;
}

public sealed class GuidanceActivation
{
    public bool HumanReviewed { get; set; }
    public bool ExplicitlyEnabled { get; set; }
    public string ReportHash { get; set; } = string.Empty;
    public string StrategyVersion { get; set; } = string.Empty;
    public string AnalyticsVersion { get; set; } = string.Empty;
    public DateTimeOffset ActivatedAtUtc { get; set; }
    public DateTimeOffset? ReviewByUtc { get; set; }
    public string? ActivatedBy { get; set; }
}

public static class ResearchReportValidator
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static ResearchReport? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<ResearchReport>(json, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public static string ComputeHash(ResearchReport report)
    {
        var canonical = JsonSerializer.Serialize(report);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    public static ValidationResult Validate(ResearchReport? report, ValidationRequirements requirements)
    {
        var failures = new List<string>();
        if (report is null)
        {
            return new ValidationResult
            {
                SchemaValid = false,
                MeetsAutomatedGates = false,
                Failures = ["Report JSON is invalid."],
                ReportHash = string.Empty
            };
        }

        if (report.SchemaVersion != 1)
            failures.Add("Unsupported report schemaVersion.");
        if (string.IsNullOrWhiteSpace(report.StrategyVersion))
            failures.Add("Missing strategyVersion.");
        if (string.IsNullOrWhiteSpace(report.AnalyticsVersion))
            failures.Add("Missing analyticsVersion.");
        if (string.IsNullOrWhiteSpace(report.Instrument))
            failures.Add("Missing instrument.");

        var schemaValid = failures.Count == 0;
        if (requirements.RequireOutOfSample && string.IsNullOrWhiteSpace(report.OutOfSampleRange))
            failures.Add("Out-of-sample results are required.");
        if (requirements.RequireFeesAndSlippage && report.Commissions <= 0 && report.SlippageAssumption <= 0)
            failures.Add("Fees and slippage assumptions must be included.");
        if (report.TotalTrades < requirements.MinimumTrades)
            failures.Add($"Minimum sample size not met ({report.TotalTrades}/{requirements.MinimumTrades}).");
        if (requirements.RequireWalkForward &&
            (string.IsNullOrWhiteSpace(report.WalkForwardConfiguration) || report.WalkForwardSegmentResults.Count == 0))
            failures.Add("Walk-forward or rolling validation results are required.");
        if (!string.Equals(report.StrategyVersion, requirements.ExpectedStrategyVersion, StringComparison.Ordinal))
            failures.Add("Strategy version does not match the live engine.");
        if (!string.Equals(report.AnalyticsVersion, requirements.ExpectedAnalyticsVersion, StringComparison.Ordinal))
            failures.Add("Analytics version does not match the live engine.");
        if (!string.IsNullOrWhiteSpace(requirements.ExpectedInstrument) &&
            !string.Equals(report.Instrument, requirements.ExpectedInstrument, StringComparison.OrdinalIgnoreCase))
            failures.Add("Instrument/session settings do not match.");

        // Positive net P&L alone never validates.
        var meets = schemaValid && failures.Count == 0;
        return new ValidationResult
        {
            SchemaValid = schemaValid,
            MeetsAutomatedGates = meets,
            Failures = failures,
            ReportHash = ComputeHash(report)
        };
    }

    public static bool IsGuidanceAllowed(
        GuidanceActivation activation,
        ValidationResult validation,
        string liveStrategyVersion,
        string liveAnalyticsVersion,
        DateTimeOffset nowUtc)
    {
        if (!activation.HumanReviewed || !activation.ExplicitlyEnabled)
            return false;
        if (!validation.MeetsAutomatedGates)
            return false;
        if (!string.Equals(activation.ReportHash, validation.ReportHash, StringComparison.Ordinal))
            return false;
        if (!string.Equals(activation.StrategyVersion, liveStrategyVersion, StringComparison.Ordinal))
            return false;
        if (!string.Equals(activation.AnalyticsVersion, liveAnalyticsVersion, StringComparison.Ordinal))
            return false;
        if (activation.ReviewByUtc is not null && nowUtc > activation.ReviewByUtc)
            return false;
        return true;
    }
}

public enum LiveDecisionState
{
    Offline,
    Stale,
    DataLoading,
    ContextActive,
    CandidateObserved,
    Wait,
    Blocked,
    SetupEligible
}

public sealed class LiveDecision
{
    public LiveDecisionState State { get; init; }
    public string Headline { get; init; } = string.Empty;
    public string Explanation { get; init; } = string.Empty;
    public List<string> WhatIsMissing { get; init; } = [];
    public List<string> Blockers { get; init; } = [];
    public List<string> TechnicalEvidence { get; init; } = [];
    public string AnalyticsVersion { get; init; } = AnalyticsVersions.AnalyticsVersion;
    public string ValidationStatus { get; init; } = "disabled";
    public string ProtocolDecisionState => State switch
    {
        LiveDecisionState.Offline => "offline",
        LiveDecisionState.Stale => "stale",
        LiveDecisionState.Blocked => "blocked",
        LiveDecisionState.SetupEligible => "ready",
        _ => "wait"
    };
}

public static class LiveDecisionEngine
{
    public static LiveDecision Evaluate(
        bool pipeConnected,
        bool dataStale,
        bool seriesLoading,
        bool seriesHealthy,
        bool analyticsUnavailable,
        bool candidateObserved,
        IEnumerable<string> blockers,
        bool guidanceActivated,
        string validationStatus)
    {
        var blockerList = blockers.ToList();
        if (!pipeConnected)
        {
            return new LiveDecision
            {
                State = LiveDecisionState.Offline,
                Headline = "BRIDGE OFFLINE",
                Explanation = "The local market-data bridge is not connected.",
                ValidationStatus = validationStatus
            };
        }

        if (dataStale)
        {
            return new LiveDecision
            {
                State = LiveDecisionState.Stale,
                Headline = "DATA IS STALE",
                Explanation = "Fresh snapshots are not arriving within the stale threshold.",
                ValidationStatus = validationStatus
            };
        }

        if (seriesLoading)
        {
            return new LiveDecision
            {
                State = LiveDecisionState.DataLoading,
                Headline = "DATA LOADING",
                Explanation = "Historical market context is still being loaded from NinjaTrader.",
                ValidationStatus = validationStatus
            };
        }

        if (analyticsUnavailable)
        {
            return new LiveDecision
            {
                State = LiveDecisionState.Blocked,
                Headline = "ANALYTICS UNAVAILABLE",
                Explanation = "Required market context could not be calculated.",
                Blockers = blockerList.Count > 0
                    ? blockerList
                    : ["Required primary multi-timeframe series are missing or in error."],
                ValidationStatus = validationStatus
            };
        }

        if (blockerList.Count > 0)
        {
            return new LiveDecision
            {
                State = LiveDecisionState.Blocked,
                Headline = "BLOCKED",
                Explanation = "One or more safety or data blockers are active.",
                Blockers = blockerList,
                ValidationStatus = validationStatus
            };
        }

        if (candidateObserved && !guidanceActivated)
        {
            return new LiveDecision
            {
                State = LiveDecisionState.CandidateObserved,
                Headline = "CANDIDATE SETUP OBSERVED",
                Explanation = "This setup is being recorded for research. Live trade guidance is not enabled.",
                ValidationStatus = validationStatus,
                TechnicalEvidence = ["candidate observed", "guidance locked"]
            };
        }

        if (candidateObserved && guidanceActivated && seriesHealthy)
        {
            return new LiveDecision
            {
                State = LiveDecisionState.SetupEligible,
                Headline = "SETUP ELIGIBLE",
                Explanation = "Validated research activation is enabled and current conditions match the activated strategy version.",
                ValidationStatus = validationStatus,
                TechnicalEvidence = ["candidate observed", "guidance activated", "series healthy"]
            };
        }

        if (seriesHealthy)
        {
            return new LiveDecision
            {
                State = LiveDecisionState.ContextActive,
                Headline = "CONTEXT ACTIVE",
                Explanation = "Market context is available. No eligible setup is active.",
                ValidationStatus = validationStatus
            };
        }

        return new LiveDecision
        {
            State = LiveDecisionState.Wait,
            Headline = "WAIT",
            Explanation = "Waiting for healthier context or clearer conditions.",
            WhatIsMissing = ["healthy multi-timeframe context"],
            ValidationStatus = validationStatus
        };
    }
}
