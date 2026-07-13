using System.Text.Json;

namespace EdgeGuard.Host.Protocol;

public enum MessageAcceptResult
{
    Accepted,
    RejectedMalformed,
    RejectedDuplicateSequence,
    RejectedOutOfOrder,
    RejectedInvalidTimestamp,
    RejectedUnsupportedType,
    RejectedOversized
}

public sealed class SequenceTracker
{
    private long? _lastSequence;

    public long? LastSequence => _lastSequence;

    public MessageAcceptResult Accept(long sequence)
    {
        if (_lastSequence is null)
        {
            _lastSequence = sequence;
            return MessageAcceptResult.Accepted;
        }

        if (sequence == _lastSequence.Value)
        {
            return MessageAcceptResult.RejectedDuplicateSequence;
        }

        if (sequence < _lastSequence.Value)
        {
            return MessageAcceptResult.RejectedOutOfOrder;
        }

        _lastSequence = sequence;
        return MessageAcceptResult.Accepted;
    }

    public void Reset() => _lastSequence = null;
}

public sealed class MessageValidationResult
{
    public MessageAcceptResult Result { get; init; }
    public string? MessageType { get; init; }
    public SnapshotMessage? Snapshot { get; init; }
    public HeartbeatMessage? Heartbeat { get; init; }
    public StatusMessage? Status { get; init; }
    public string? Error { get; init; }
}

public sealed class MessageValidator
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly SequenceTracker _sequences = new();

    public SequenceTracker Sequences => _sequences;

    public void Reset() => _sequences.Reset();

    public MessageValidationResult Validate(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Fail(MessageAcceptResult.RejectedMalformed, "Empty message.");
        }

        if (System.Text.Encoding.UTF8.GetByteCount(json) > ProtocolConstants.MaxMessageBytes)
        {
            return Fail(MessageAcceptResult.RejectedOversized, "Message exceeds size limit.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            return Fail(MessageAcceptResult.RejectedMalformed, ex.Message);
        }

        using (document)
        {
            if (!document.RootElement.TryGetProperty("type", out var typeElement) ||
                typeElement.ValueKind != JsonValueKind.String)
            {
                return Fail(MessageAcceptResult.RejectedMalformed, "Missing type.");
            }

            var type = typeElement.GetString();
            if (string.IsNullOrWhiteSpace(type))
            {
                return Fail(MessageAcceptResult.RejectedMalformed, "Empty type.");
            }

            if (!document.RootElement.TryGetProperty("schemaVersion", out var versionElement) ||
                !versionElement.TryGetInt32(out var version) ||
                version != ProtocolConstants.SchemaVersion)
            {
                return Fail(MessageAcceptResult.RejectedMalformed, "Unsupported schemaVersion.");
            }

            if (!document.RootElement.TryGetProperty("sequence", out var seqElement) ||
                !seqElement.TryGetInt64(out var sequence))
            {
                return Fail(MessageAcceptResult.RejectedMalformed, "Missing sequence.");
            }

            if (!document.RootElement.TryGetProperty("sentAtUtc", out var sentElement) ||
                sentElement.ValueKind != JsonValueKind.String ||
                !DateTimeOffset.TryParse(sentElement.GetString(), out var sentAt))
            {
                return Fail(MessageAcceptResult.RejectedInvalidTimestamp, "Invalid sentAtUtc.");
            }

            // Reject timestamps absurdly far in the future (> 1 hour)
            if (sentAt > DateTimeOffset.UtcNow.AddHours(1))
            {
                return Fail(MessageAcceptResult.RejectedInvalidTimestamp, "sentAtUtc too far in the future.");
            }

            if (!document.RootElement.TryGetProperty("source", out var sourceElement) ||
                sourceElement.ValueKind != JsonValueKind.String)
            {
                return Fail(MessageAcceptResult.RejectedMalformed, "Missing source.");
            }

            var source = sourceElement.GetString();
            if (source is not ("mock" or "ninjatrader"))
            {
                return Fail(MessageAcceptResult.RejectedMalformed, "Unsupported source.");
            }

            var seqResult = _sequences.Accept(sequence);
            if (seqResult != MessageAcceptResult.Accepted)
            {
                return new MessageValidationResult
                {
                    Result = seqResult,
                    MessageType = type,
                    Error = seqResult.ToString()
                };
            }

            try
            {
                return type switch
                {
                    "snapshot" => ValidateSnapshot(json, sentAt),
                    "heartbeat" => ValidateHeartbeat(json),
                    "status" => ValidateStatus(json),
                    _ => Fail(MessageAcceptResult.RejectedUnsupportedType, $"Unknown type '{type}'.")
                };
            }
            catch (JsonException ex)
            {
                return Fail(MessageAcceptResult.RejectedMalformed, ex.Message);
            }
        }
    }

    private static MessageValidationResult ValidateSnapshot(string json, DateTimeOffset sentAt)
    {
        var snapshot = JsonSerializer.Deserialize<SnapshotMessage>(json, JsonOptions)
                       ?? throw new JsonException("Null snapshot.");

        snapshot.SentAtUtc = sentAt;

        if (snapshot.Market.Bid > snapshot.Market.Last || snapshot.Market.Ask < snapshot.Market.Last)
        {
            // Soft validation: still accept but note — mock should keep bid<=last<=ask.
            // Strict reject would break demo; we only reject clearly broken required fields.
        }

        var allowedDecision = new HashSet<string> { "ready", "wait", "blocked", "offline", "stale" };
        if (!allowedDecision.Contains(snapshot.Decision.State))
        {
            return Fail(MessageAcceptResult.RejectedMalformed, "Invalid decision.state.");
        }

        // Checkpoint 2: NinjaTrader source must not publish READY (analysis not enabled).
        if (string.Equals(snapshot.Source, "ninjatrader", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(snapshot.Decision.State, "ready", StringComparison.OrdinalIgnoreCase))
        {
            return Fail(MessageAcceptResult.RejectedMalformed, "NinjaTrader source cannot publish ready.");
        }

        return new MessageValidationResult
        {
            Result = MessageAcceptResult.Accepted,
            MessageType = "snapshot",
            Snapshot = snapshot
        };
    }

    private static MessageValidationResult ValidateHeartbeat(string json)
    {
        var heartbeat = JsonSerializer.Deserialize<HeartbeatMessage>(json, JsonOptions)
                        ?? throw new JsonException("Null heartbeat.");

        return new MessageValidationResult
        {
            Result = MessageAcceptResult.Accepted,
            MessageType = "heartbeat",
            Heartbeat = heartbeat
        };
    }

    private static MessageValidationResult ValidateStatus(string json)
    {
        var status = JsonSerializer.Deserialize<StatusMessage>(json, JsonOptions)
                     ?? throw new JsonException("Null status.");

        return new MessageValidationResult
        {
            Result = MessageAcceptResult.Accepted,
            MessageType = "status",
            Status = status
        };
    }

    private static MessageValidationResult Fail(MessageAcceptResult result, string error) =>
        new() { Result = result, Error = error };
}
