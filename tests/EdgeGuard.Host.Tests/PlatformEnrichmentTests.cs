using EdgeGuard.Host.Platform;
using EdgeGuard.Host.Protocol;
using EdgeGuard.Validation;

namespace EdgeGuard.Host.Tests;

public class PlatformEnrichmentTests
{
    [Fact]
    public void Missing_series_does_not_become_context_active()
    {
        var root = Path.Combine(Path.GetTempPath(), "mbedgeguard-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var platform = new PlatformServices(root);
            var snapshot = new SnapshotMessage
            {
                Source = "ninjatrader",
                Market = { Instrument = "MNQ 09-26", Direction = "unclear", Condition = "unclear" },
                Decision =
                {
                    State = "wait",
                    Headline = "DATA LOADING",
                    Explanation = "bridge"
                },
                Bridge = new BridgeInfo { Running = true, Configured = true },
                Context = new MarketContextInfo
                {
                    ContextReady = false,
                    SeriesHealth = new SeriesHealthInfo
                    {
                        M1 = "missing",
                        M5 = "missing",
                        M15 = "missing",
                        ConfM1 = "missing",
                        ConfM5 = "missing"
                    },
                    ConfirmationAgreement = "unavailable",
                    ConfirmationUnavailableReason = "confirmation 1m series is missing",
                    DiagnosticsErrors = ["primary1m missing"]
                }
            };

            SnapshotDecisionEnricher.EnrichForHost(snapshot, platform, dataStale: false, DateTimeOffset.UtcNow);

            Assert.NotEqual("ready", snapshot.Decision.State);
            Assert.Equal("ANALYTICS UNAVAILABLE", snapshot.Decision.Headline);
            Assert.False(platform.IsGuidanceAllowed(DateTimeOffset.UtcNow));
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public void Healthy_context_with_candidate_stays_locked_without_activation()
    {
        var root = Path.Combine(Path.GetTempPath(), "mbedgeguard-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var platform = new PlatformServices(root);
            var snapshot = new SnapshotMessage
            {
                Source = "ninjatrader",
                Market = { Instrument = "MNQ 09-26", Direction = "up", Condition = "trending", Last = 21000m },
                Decision = { State = "wait", Headline = "CONTEXT ACTIVE", Explanation = "bridge" },
                Bridge = new BridgeInfo { Running = true, Configured = true },
                Context = new MarketContextInfo
                {
                    ContextReady = true,
                    SeriesHealth = new SeriesHealthInfo
                    {
                        M1 = "healthy",
                        M5 = "healthy",
                        M15 = "healthy",
                        ConfM1 = "healthy",
                        ConfM5 = "healthy"
                    },
                    Vwap = 20990m,
                    Atr1 = 4m,
                    Atr5 = 8m,
                    Atr15 = 12m,
                    TrendEfficiency = 0.7m,
                    CandidateObserved = true,
                    ConfirmationAgreement = "agrees"
                }
            };

            SnapshotDecisionEnricher.EnrichForHost(snapshot, platform, dataStale: false, DateTimeOffset.UtcNow);

            Assert.NotEqual("ready", snapshot.Decision.State);
            Assert.Contains(snapshot.Decision.Headline, new[] { "CANDIDATE SETUP OBSERVED", "CONTEXT ACTIVE" });
            Assert.Equal(21000m, snapshot.Market.Last);
            Assert.Equal(4m, snapshot.Context!.Atr1);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public void Missing_calendar_explains_unavailable_not_no_news()
    {
        var root = Path.Combine(Path.GetTempPath(), "mbedgeguard-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var platform = new PlatformServices(root);
            var news = platform.EvaluateNews(DateTimeOffset.UtcNow);
            Assert.Equal(EdgeGuard.Analytics.NewsProtectionStatus.Unavailable, news.Status);
            Assert.Contains("no current calendar has been imported", news.Explanation, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("No news", news.Explanation, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public void Host_preserves_bridge_analytics_when_news_unavailable()
    {
        var root = Path.Combine(Path.GetTempPath(), "mbedgeguard-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var platform = new PlatformServices(root);
            var snapshot = new SnapshotMessage
            {
                Source = "ninjatrader",
                Market = { Instrument = "MNQ 09-26", Last = 1 },
                Bridge = new BridgeInfo { Running = true },
                Context = new MarketContextInfo
                {
                    ContextReady = true,
                    SeriesHealth = new SeriesHealthInfo { M1 = "healthy", M5 = "healthy", M15 = "healthy" },
                    Vwap = 100m,
                    Atr1 = 1.5m,
                    Atr5 = 2.5m,
                    Atr15 = 3.5m
                }
            };
            SnapshotDecisionEnricher.EnrichForHost(snapshot, platform, false, DateTimeOffset.UtcNow);
            Assert.Equal(100m, snapshot.Context!.Vwap);
            Assert.Equal(1.5m, snapshot.Context.Atr1);
            Assert.Equal("unavailable", snapshot.Context.NewsStatus);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { /* ignore */ }
        }
    }
}
