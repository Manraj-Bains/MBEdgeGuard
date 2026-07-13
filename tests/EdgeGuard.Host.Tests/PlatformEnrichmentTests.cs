using EdgeGuard.Host.Platform;
using EdgeGuard.Host.Protocol;
using EdgeGuard.Validation;

namespace EdgeGuard.Host.Tests;

public class PlatformEnrichmentTests
{
    [Fact]
    public void NinjaTrader_ready_is_not_emitted_without_activation()
    {
        var root = Path.Combine(Path.GetTempPath(), "mbedgeguard-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var platform = new PlatformServices(root);
            var snapshot = new SnapshotMessage
            {
                Source = "ninjatrader",
                Market = { Instrument = "MNQ 09-26", Direction = "up", Condition = "trending" },
                Decision =
                {
                    State = "wait",
                    Headline = "LIVE DATA CONNECTED",
                    Explanation = "bridge"
                },
                Bridge = new BridgeInfo { Running = true, Configured = true },
                Context = new MarketContextInfo
                {
                    SeriesHealth = new SeriesHealthInfo
                    {
                        M1 = "Healthy",
                        M5 = "Healthy",
                        M15 = "Healthy"
                    },
                    CandidateObserved = true
                }
            };

            SnapshotDecisionEnricher.EnrichForHost(snapshot, platform, dataStale: false, DateTimeOffset.UtcNow);

            Assert.NotEqual("ready", snapshot.Decision.State);
            Assert.Equal("CANDIDATE SETUP OBSERVED", snapshot.Decision.Headline);
            Assert.False(platform.IsGuidanceAllowed(DateTimeOffset.UtcNow));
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
}
