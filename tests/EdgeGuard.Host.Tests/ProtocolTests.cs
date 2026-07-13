using System.Text;
using EdgeGuard.Host.Protocol;
using EdgeGuard.Host.State;

namespace EdgeGuard.Host.Tests;

public class NdjsonFramerTests
{
    [Fact]
    public void Frames_newline_delimited_messages()
    {
        var framer = new NdjsonFramer();
        var chunk = Encoding.UTF8.GetBytes("{\"a\":1}\n{\"b\":2}\n");
        var messages = framer.Push(chunk).ToList();
        Assert.Equal(2, messages.Count);
        Assert.Equal("{\"a\":1}", messages[0]);
        Assert.Equal("{\"b\":2}", messages[1]);
    }

    [Fact]
    public void Rejects_oversized_messages()
    {
        var framer = new NdjsonFramer();
        var huge = new string('x', ProtocolConstants.MaxMessageBytes + 10);
        var bytes = Encoding.UTF8.GetBytes(huge + "\n");
        Assert.Throws<OversizedMessageException>(() => framer.Push(bytes).ToList());
    }
}

public class MessageValidatorTests
{
    private static string ValidSnapshot(long sequence = 1)
    {
        var sentAt = DateTimeOffset.UtcNow.ToString("O");
        return
            "{\"schemaVersion\":1,\"type\":\"snapshot\",\"source\":\"mock\",\"sequence\":" + sequence +
            ",\"sentAtUtc\":\"" + sentAt +
            "\",\"connection\":{\"state\":\"live\",\"provider\":\"MB EdgeGuard Mock Bridge\"}," +
            "\"market\":{\"instrument\":\"MNQ DEMO\",\"last\":22450.25,\"bid\":22450.00,\"ask\":22450.25," +
            "\"sessionVolume\":100,\"direction\":\"unclear\",\"activity\":\"normal\",\"speed\":\"normal\"," +
            "\"condition\":\"ranging\"},\"decision\":{\"state\":\"wait\",\"headline\":\"WAIT\"," +
            "\"explanation\":\"demo\",\"whatToWaitFor\":[],\"blockers\":[]},\"risk\":{\"accountName\":null," +
            "\"position\":\"flat\",\"quantity\":0,\"unrealizedPnl\":null,\"bufferRemaining\":null," +
            "\"maximumPlannedRisk\":null,\"suggestedContracts\":null}}";
    }

    [Fact]
    public void Accepts_valid_snapshot()
    {
        var validator = new MessageValidator();
        var result = validator.Validate(ValidSnapshot());
        Assert.Equal(MessageAcceptResult.Accepted, result.Result);
        Assert.NotNull(result.Snapshot);
        Assert.Null(result.Snapshot!.Risk.AccountName);
        Assert.Null(result.Snapshot.Risk.UnrealizedPnl);
    }

    [Fact]
    public void Rejects_malformed_json()
    {
        var validator = new MessageValidator();
        var result = validator.Validate("{not-json");
        Assert.Equal(MessageAcceptResult.RejectedMalformed, result.Result);
    }

    [Fact]
    public void Rejects_duplicate_sequences()
    {
        var validator = new MessageValidator();
        Assert.Equal(MessageAcceptResult.Accepted, validator.Validate(ValidSnapshot(5)).Result);
        Assert.Equal(MessageAcceptResult.RejectedDuplicateSequence, validator.Validate(ValidSnapshot(5)).Result);
    }

    [Fact]
    public void Rejects_out_of_order_sequences()
    {
        var validator = new MessageValidator();
        Assert.Equal(MessageAcceptResult.Accepted, validator.Validate(ValidSnapshot(10)).Result);
        Assert.Equal(MessageAcceptResult.RejectedOutOfOrder, validator.Validate(ValidSnapshot(9)).Result);
    }

    [Fact]
    public void Rejects_invalid_timestamps()
    {
        var validator = new MessageValidator();
        var json =
            "{\"schemaVersion\":1,\"type\":\"snapshot\",\"source\":\"mock\",\"sequence\":1," +
            "\"sentAtUtc\":\"not-a-date\",\"connection\":{\"state\":\"live\",\"provider\":\"x\"}," +
            "\"market\":{\"instrument\":\"MNQ DEMO\",\"last\":1,\"bid\":1,\"ask\":1,\"sessionVolume\":1," +
            "\"direction\":\"unclear\",\"activity\":\"normal\",\"speed\":\"normal\",\"condition\":\"ranging\"}," +
            "\"decision\":{\"state\":\"wait\",\"headline\":\"h\",\"explanation\":\"e\",\"whatToWaitFor\":[]," +
            "\"blockers\":[]},\"risk\":{\"accountName\":null,\"position\":\"flat\",\"quantity\":0," +
            "\"unrealizedPnl\":null,\"bufferRemaining\":null,\"maximumPlannedRisk\":null,\"suggestedContracts\":null}}";
        var result = validator.Validate(json);
        Assert.Equal(MessageAcceptResult.RejectedInvalidTimestamp, result.Result);
    }

    [Fact]
    public void Integration_valid_mock_snapshot_flows_through_validator()
    {
        var validator = new MessageValidator();
        var result = validator.Validate(ValidSnapshot(42));
        Assert.Equal(MessageAcceptResult.Accepted, result.Result);
        Assert.Equal("snapshot", result.MessageType);
        Assert.Equal(42, result.Snapshot!.Sequence);
        Assert.Equal("mock", result.Snapshot.Source);
        Assert.Equal("wait", result.Snapshot.Decision.State);
        Assert.Equal(0, result.Snapshot.Risk.Quantity);
        Assert.Null(result.Snapshot.Risk.SuggestedContracts);
    }

    [Fact]
    public void Accepts_ninjatrader_source_with_nullable_prices()
    {
        var validator = new MessageValidator();
        var sentAt = DateTimeOffset.UtcNow.ToString("O");
        var json =
            "{\"schemaVersion\":1,\"type\":\"snapshot\",\"source\":\"ninjatrader\",\"sequence\":7," +
            "\"sentAtUtc\":\"" + sentAt + "\"," +
            "\"connection\":{\"state\":\"live\",\"provider\":\"NinjaTrader\"}," +
            "\"market\":{\"instrument\":\"MNQ 09-26\",\"tickSize\":0.25,\"last\":null,\"bid\":null,\"ask\":22450.25," +
            "\"lastTradeVolume\":null,\"sessionVolume\":null,\"marketDataTimeUtc\":null," +
            "\"direction\":\"unclear\",\"activity\":\"normal\",\"speed\":\"normal\",\"condition\":\"unclear\"}," +
            "\"decision\":{\"state\":\"wait\",\"headline\":\"LIVE DATA CONNECTED\"," +
            "\"explanation\":\"Real NinjaTrader data is flowing. Trading analysis has not been enabled yet.\"," +
            "\"whatToWaitFor\":[\"Market-analysis engine will be added and tested in a later checkpoint.\"],\"blockers\":[]}," +
            "\"risk\":{\"accountName\":\"Sim101\",\"accountProvider\":null,\"accountStatus\":null,\"position\":\"flat\"," +
            "\"quantity\":0,\"averagePrice\":null,\"unrealizedPnl\":null,\"realizedPnl\":null,\"workingOrderCount\":0," +
            "\"latestExecution\":null,\"bufferRemaining\":null,\"maximumPlannedRisk\":null,\"suggestedContracts\":null}," +
            "\"bridge\":{\"configured\":true,\"running\":true,\"dashboardConnected\":true,\"instrumentSubscribed\":true," +
            "\"accountSubscribed\":true,\"lastError\":null}}";

        var result = validator.Validate(json);
        Assert.Equal(MessageAcceptResult.Accepted, result.Result);
        Assert.Equal("ninjatrader", result.Snapshot!.Source);
        Assert.Null(result.Snapshot.Market.Last);
        Assert.Null(result.Snapshot.Market.Bid);
        Assert.Equal(0, result.Snapshot.Risk.Quantity);
        Assert.Null(result.Snapshot.Risk.AveragePrice);
        Assert.Equal("wait", result.Snapshot.Decision.State);
    }

    [Fact]
    public void Rejects_ready_decision_from_ninjatrader_source()
    {
        var validator = new MessageValidator();
        var sentAt = DateTimeOffset.UtcNow.ToString("O");
        var json =
            "{\"schemaVersion\":1,\"type\":\"snapshot\",\"source\":\"ninjatrader\",\"sequence\":8," +
            "\"sentAtUtc\":\"" + sentAt + "\"," +
            "\"connection\":{\"state\":\"live\",\"provider\":\"NinjaTrader\"}," +
            "\"market\":{\"instrument\":\"X\",\"last\":1,\"bid\":1,\"ask\":1,\"sessionVolume\":1," +
            "\"direction\":\"unclear\",\"activity\":\"normal\",\"speed\":\"normal\",\"condition\":\"unclear\"}," +
            "\"decision\":{\"state\":\"ready\",\"headline\":\"NO\",\"explanation\":\"NO\",\"whatToWaitFor\":[],\"blockers\":[]}," +
            "\"risk\":{\"accountName\":null,\"position\":\"flat\",\"quantity\":0,\"unrealizedPnl\":null," +
            "\"bufferRemaining\":null,\"maximumPlannedRisk\":null,\"suggestedContracts\":null}}";

        var result = validator.Validate(json);
        Assert.Equal(MessageAcceptResult.RejectedMalformed, result.Result);
    }
}

public class ConnectionStateTrackerTests
{
    [Fact]
    public void Offline_when_disconnected()
    {
        var tracker = new ConnectionStateTracker();
        tracker.SetPipeConnected(false);
        Assert.Equal(EffectiveConnectionState.Offline, tracker.CurrentState);
    }

    [Fact]
    public void Live_when_fresh_snapshot()
    {
        var tracker = new ConnectionStateTracker { StaleThresholdMs = 2000 };
        tracker.SetPipeConnected(true);
        var now = DateTimeOffset.UtcNow;
        tracker.NoteSnapshot(now);
        Assert.Equal(EffectiveConnectionState.Live, tracker.Evaluate(now));
    }

    [Fact]
    public void Stale_when_threshold_exceeded()
    {
        var tracker = new ConnectionStateTracker { StaleThresholdMs = 2000 };
        tracker.SetPipeConnected(true);
        var received = DateTimeOffset.UtcNow.AddSeconds(-5);
        tracker.NoteSnapshot(received);
        Assert.Equal(EffectiveConnectionState.Stale, tracker.Evaluate(DateTimeOffset.UtcNow));
    }
}
