using EdgeGuard.Analytics;
using EdgeGuard.Validation;

namespace EdgeGuard.Validation.Tests;

public class ValidationTests
{
    private static ResearchReport ValidReport() => new()
    {
        SchemaVersion = 1,
        StrategyVersion = AnalyticsVersions.StrategyVersion,
        AnalyticsVersion = AnalyticsVersions.AnalyticsVersion,
        Instrument = "MNQ 09-26",
        DateRange = "2025-01-01/2025-12-31",
        InSampleRange = "2025-01-01/2025-06-30",
        OutOfSampleRange = "2025-07-01/2025-12-31",
        WalkForwardConfiguration = "3 folds",
        WalkForwardSegmentResults = ["fold1", "fold2", "fold3"],
        TotalTrades = 40,
        LongTrades = 20,
        ShortTrades = 20,
        GrossPnl = 1000,
        NetPnl = 800,
        Commissions = 100,
        SlippageAssumption = 1,
        CreatedAtUtc = DateTimeOffset.UtcNow,
        SourceExportHash = "abc"
    };

    [Fact]
    public void Positive_pnl_alone_does_not_validate_incomplete_report()
    {
        var report = ValidReport();
        report.OutOfSampleRange = "";
        report.WalkForwardSegmentResults = [];
        report.WalkForwardConfiguration = "";
        var result = ResearchReportValidator.Validate(report, new ValidationRequirements
        {
            ExpectedInstrument = "MNQ 09-26"
        });
        Assert.False(result.MeetsAutomatedGates);
    }

    [Fact]
    public void Strategy_version_mismatch_fails()
    {
        var report = ValidReport();
        report.StrategyVersion = "other";
        var result = ResearchReportValidator.Validate(report, new ValidationRequirements
        {
            ExpectedInstrument = "MNQ 09-26"
        });
        Assert.Contains(result.Failures, f => f.Contains("Strategy version", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Guidance_requires_human_review_and_explicit_enable()
    {
        var report = ValidReport();
        var validation = ResearchReportValidator.Validate(report, new ValidationRequirements
        {
            ExpectedInstrument = "MNQ 09-26"
        });
        Assert.True(validation.MeetsAutomatedGates);

        var activation = new GuidanceActivation
        {
            HumanReviewed = false,
            ExplicitlyEnabled = true,
            ReportHash = validation.ReportHash,
            StrategyVersion = report.StrategyVersion,
            AnalyticsVersion = report.AnalyticsVersion,
            ActivatedAtUtc = DateTimeOffset.UtcNow
        };
        Assert.False(ResearchReportValidator.IsGuidanceAllowed(
            activation, validation, report.StrategyVersion, report.AnalyticsVersion, DateTimeOffset.UtcNow));

        activation.HumanReviewed = true;
        Assert.True(ResearchReportValidator.IsGuidanceAllowed(
            activation, validation, report.StrategyVersion, report.AnalyticsVersion, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Parameter_change_invalidates_activation_via_version_mismatch()
    {
        var report = ValidReport();
        var validation = ResearchReportValidator.Validate(report, new ValidationRequirements
        {
            ExpectedInstrument = "MNQ 09-26"
        });
        var activation = new GuidanceActivation
        {
            HumanReviewed = true,
            ExplicitlyEnabled = true,
            ReportHash = validation.ReportHash,
            StrategyVersion = report.StrategyVersion,
            AnalyticsVersion = report.AnalyticsVersion,
            ActivatedAtUtc = DateTimeOffset.UtcNow
        };
        Assert.False(ResearchReportValidator.IsGuidanceAllowed(
            activation, validation, "strategy-changed", report.AnalyticsVersion, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Live_decision_never_setup_eligible_without_activation()
    {
        var decision = LiveDecisionEngine.Evaluate(
            pipeConnected: true,
            dataStale: false,
            seriesLoading: false,
            seriesHealthy: true,
            analyticsUnavailable: false,
            candidateObserved: true,
            blockers: [],
            guidanceActivated: false,
            validationStatus: "disabled");
        Assert.Equal(LiveDecisionState.CandidateObserved, decision.State);
        Assert.NotEqual(LiveDecisionState.SetupEligible, decision.State);
    }

    [Fact]
    public void Setup_eligible_maps_to_protocol_ready_only_when_activated()
    {
        var decision = LiveDecisionEngine.Evaluate(
            true, false, false, true, false, true, [], true, "activated");
        Assert.Equal(LiveDecisionState.SetupEligible, decision.State);
        Assert.Equal("ready", decision.ProtocolDecisionState);
    }

    [Fact]
    public void Context_active_impossible_when_analytics_unavailable()
    {
        var decision = LiveDecisionEngine.Evaluate(
            true, false, false, false, true, false, ["primary1m missing"], false, "disabled");
        Assert.Equal(LiveDecisionState.Blocked, decision.State);
        Assert.Equal("ANALYTICS UNAVAILABLE", decision.Headline);
    }
}
