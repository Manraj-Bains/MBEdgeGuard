using EdgeGuard.Risk;

namespace EdgeGuard.Risk.Tests;

public class RiskEngineTests
{
    private static RiskProfile Profile() => new()
    {
        ProfileName = "generic",
        AccountNameMapping = "Sim101",
        MaximumUserRiskPerTrade = 100m,
        MaximumContracts = 5,
        DailyLossLimit = 500m,
        ConsecutiveLossLockout = 3,
        CooldownMinutes = 30,
        PermittedInstruments = ["MNQ 09-26"]
    };

    [Fact]
    public void Null_account_values_are_not_treated_as_zero()
    {
        var result = PositionSizingEngine.Evaluate(
            Profile(),
            "MNQ 09-26",
            stopDistancePoints: 2m,
            pointValue: 2m,
            unrealizedOrDailyPnl: null,
            accountBalanceLike: null,
            tradesToday: 0,
            consecutiveLosses: 0,
            dataStale: false,
            lastLossUtc: null,
            nowUtc: DateTimeOffset.UtcNow);

        // Daily P&L unavailable blocks when daily loss limit exists.
        Assert.False(result.CanSuggestQuantity);
        Assert.Contains(result.Blockers, b => b.Contains("P&L", StringComparison.OrdinalIgnoreCase));
        Assert.Null(result.RemainingBuffer);
    }

    [Fact]
    public void Suggests_floor_quantity_when_inputs_valid()
    {
        var profile = new RiskProfile
        {
            ProfileName = "generic",
            AccountNameMapping = "Sim101",
            MaximumUserRiskPerTrade = 100m,
            MaximumContracts = 5,
            ConsecutiveLossLockout = 3,
            CooldownMinutes = 30,
            PermittedInstruments = ["MNQ 09-26"]
        };
        var result = PositionSizingEngine.Evaluate(
            profile,
            "MNQ 09-26",
            2m,
            2m,
            0m,
            10000m,
            0,
            0,
            false,
            null,
            DateTimeOffset.UtcNow);
        Assert.True(result.CanSuggestQuantity);
        Assert.Equal(5, result.SuggestedQuantity); // min(floor(100/(2*2))=25, maxContracts 5)
    }

    [Fact]
    public void Missing_stop_or_point_value_blocks()
    {
        var profile = new RiskProfile
        {
            ProfileName = "generic",
            MaximumUserRiskPerTrade = 100m,
            MaximumContracts = 5,
            PermittedInstruments = ["MNQ 09-26"]
        };
        var result = PositionSizingEngine.Evaluate(
            profile, "MNQ 09-26", null, 2m, 0m, 10000m, 0, 0, false, null, DateTimeOffset.UtcNow);
        Assert.False(result.CanSuggestQuantity);
        Assert.Null(result.SuggestedQuantity);
    }
}
