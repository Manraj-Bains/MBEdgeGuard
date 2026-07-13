using EdgeGuard.MockBridge;
using EdgeGuard.MockBridge.Protocol;

namespace EdgeGuard.MockBridge.Tests;

public class MockMarketGeneratorTests
{
    [Fact]
    public void Generates_mock_source_and_increments_sequence()
    {
        var gen = new MockMarketGenerator(MockScenario.Wait);
        var a = gen.NextSnapshot();
        var b = gen.NextSnapshot();
        Assert.Equal("mock", a.Source);
        Assert.Equal("mock", b.Source);
        Assert.True(b.Sequence > a.Sequence);
    }

    [Fact]
    public void Uses_quarter_point_increments()
    {
        var gen = new MockMarketGenerator(MockScenario.Ready);
        for (var i = 0; i < 50; i++)
        {
            var snap = gen.NextSnapshot();
            Assert.True(MockMarketGenerator.IsValidTickIncrement(snap.Market.Last));
            Assert.True(MockMarketGenerator.IsValidTickIncrement(snap.Market.Bid));
            Assert.True(MockMarketGenerator.IsValidTickIncrement(snap.Market.Ask));
            Assert.True(snap.Market.Bid <= snap.Market.Last);
            Assert.True(snap.Market.Ask >= snap.Market.Last);
        }
    }

    [Fact]
    public void Wait_scenario_sets_wait_decision()
    {
        var snap = new MockMarketGenerator(MockScenario.Wait).NextSnapshot();
        Assert.Equal("wait", snap.Decision.State);
        Assert.Equal("unclear", snap.Market.Direction);
        Assert.Equal("ranging", snap.Market.Condition);
    }

    [Fact]
    public void Blocked_scenario_includes_blocker()
    {
        var snap = new MockMarketGenerator(MockScenario.Blocked).NextSnapshot();
        Assert.Equal("blocked", snap.Decision.State);
        Assert.Contains(snap.Decision.Blockers, b => b.Contains("Simulated high-impact", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Ready_scenario_includes_demo_disclaimer()
    {
        var snap = new MockMarketGenerator(MockScenario.Ready).NextSnapshot();
        Assert.Equal("ready", snap.Decision.State);
        Assert.Contains("DEMO — NOT VALIDATED TRADING ADVICE", snap.Decision.Explanation, StringComparison.Ordinal);
    }

    [Fact]
    public void Account_fields_remain_null()
    {
        var snap = new MockMarketGenerator(MockScenario.Wait).NextSnapshot();
        Assert.Null(snap.Risk.AccountName);
        Assert.Null(snap.Risk.UnrealizedPnl);
        Assert.Null(snap.Risk.BufferRemaining);
        Assert.Null(snap.Risk.MaximumPlannedRisk);
        Assert.Null(snap.Risk.SuggestedContracts);
        Assert.Equal("flat", snap.Risk.Position);
        Assert.Equal(0, snap.Risk.Quantity);
    }

    [Fact]
    public void QuoteAround_preserves_invariants()
    {
        foreach (var last in new[] { 22450.00m, 22450.25m, 22451.50m })
        {
            var (bid, ask) = MockMarketGenerator.QuoteAround(last);
            Assert.True(bid <= last);
            Assert.True(ask >= last);
            Assert.True(MockMarketGenerator.IsValidTickIncrement(bid));
            Assert.True(MockMarketGenerator.IsValidTickIncrement(ask));
        }
    }
}
