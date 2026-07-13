using EdgeGuard.Analytics;
using EdgeGuard.NewsCalendar;
using EdgeGuard.Research;

namespace EdgeGuard.Research.Tests;

public class ResearchTests
{
    [Fact]
    public void Candidate_engine_emits_reason_lists()
    {
        var result = TrendContinuationPullbackEngine.Evaluate(
            MarketDirectionObservation.Upward,
            0.7m,
            100m,
            99.5m,
            1m,
            MarketDirectionObservation.Upward,
            ConfirmationAgreement.Agrees,
            SessionSegment.Regular,
            NewsProtectionStatus.Clear,
            new CandidateSetupConfig());

        Assert.True(result.IsCandidate);
        Assert.Equal("CANDIDATE SETUP OBSERVED", result.Headline);
        Assert.Contains(result.ConditionsPassed, x => x.Contains("15m"));
        Assert.NotNull(result.StopDistancePoints);
    }

    [Fact]
    public void Candidate_blocked_by_news()
    {
        var result = TrendContinuationPullbackEngine.Evaluate(
            MarketDirectionObservation.Upward,
            0.7m,
            100m,
            99.5m,
            1m,
            MarketDirectionObservation.Upward,
            ConfirmationAgreement.Agrees,
            SessionSegment.Regular,
            NewsProtectionStatus.Blocked,
            new CandidateSetupConfig());
        Assert.False(result.IsCandidate);
        Assert.NotEmpty(result.Blockers);
    }

    [Fact]
    public void Recorder_rejects_duplicate_row_ids()
    {
        var dir = Path.Combine(Path.GetTempPath(), "eg-research-" + Guid.NewGuid().ToString("N"));
        using var recorder = new JsonlResearchRecorder(dir, maxQueue: 10);
        var row = new ResearchObservation
        {
            RowId = "row-1",
            Instrument = "MNQ DEMO",
            BarStartUtc = DateTimeOffset.UtcNow,
            BarEndUtc = DateTimeOffset.UtcNow.AddMinutes(1)
        };
        Assert.True(recorder.Enqueue(row));
        Assert.False(recorder.Enqueue(row));
    }

    [Fact]
    public void Offline_labeller_has_no_lookahead_without_future_bars()
    {
        var rows = new List<ResearchObservation>
        {
            new()
            {
                RowId = "a",
                Close = 100,
                High = 101,
                Low = 99,
                BarEndUtc = DateTimeOffset.Parse("2026-01-01T00:01:00Z")
            }
        };
        var labelled = OfflineForwardLabeller.Label(rows);
        Assert.Equal(0, labelled);
        Assert.Null(rows[0].ForwardReturn1m);
    }

    [Fact]
    public void Offline_labeller_labels_only_when_future_exists()
    {
        var t0 = DateTimeOffset.Parse("2026-01-01T00:00:00Z");
        var rows = Enumerable.Range(0, 35).Select(i => new ResearchObservation
        {
            RowId = "r" + i,
            Close = 100 + i,
            High = 101 + i,
            Low = 99 + i,
            BarEndUtc = t0.AddMinutes(i)
        }).ToList();
        var labelled = OfflineForwardLabeller.Label(rows);
        Assert.True(labelled > 0);
        Assert.NotNull(rows[0].ForwardReturn1m);
        Assert.Equal(1m, rows[0].ForwardReturn1m);
    }
}
