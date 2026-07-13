using System.Text.Json;
using System.Windows.Threading;
using EdgeGuard.Host.Logging;
using EdgeGuard.Host.Pipe;
using EdgeGuard.Host.Platform;
using EdgeGuard.Host.Protocol;
using EdgeGuard.Host.State;

namespace EdgeGuard.Host.Bridge;

/// <summary>
/// Coordinates named-pipe I/O, validation, stale detection, platform enrichment, and UI forwarding.
/// </summary>
public sealed class ConnectionManager : IAsyncDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly NamedPipeClientService _pipe;
    private readonly MessageValidator _validator = new();
    private readonly ConnectionStateTracker _stateTracker = new();
    private readonly PlatformServices _platform;
    private readonly JsonlLogger _logger;
    private readonly Dispatcher _dispatcher;
    private readonly CancellationTokenSource _cts = new();
    private readonly DispatcherTimer _staleTimer;
    private Task? _pipeTask;
    private string? _lastDecisionState;
    private string? _lastSource;
    private string? _lastExecution;
    private SnapshotMessage? _latestSnapshot;

    public ConnectionManager(Dispatcher dispatcher, JsonlLogger logger, string? pipeName = null, PlatformServices? platform = null)
    {
        _dispatcher = dispatcher;
        _logger = logger;
        _platform = platform ?? new PlatformServices();
        _pipe = new NamedPipeClientService(pipeName);

        _pipe.Connected += OnPipeConnected;
        _pipe.Disconnected += OnPipeDisconnected;
        _pipe.MessageReceived += OnMessageReceived;
        _pipe.ErrorOccurred += OnPipeError;

        _stateTracker.StateChanged += OnStateChanged;

        _staleTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _staleTimer.Tick += (_, _) => EvaluateStaleAndPush();
    }

    public ConnectionStateTracker StateTracker => _stateTracker;
    public SnapshotMessage? LatestSnapshot => _latestSnapshot;
    public PlatformServices Platform => _platform;

    public event Action<HostToUiEnvelope>? UiMessage;
    public event Action<string, string>? SessionEvent;

    public void Start()
    {
        _staleTimer.Start();
        _pipeTask = Task.Run(() => _pipe.RunAsync(_cts.Token));
        PushOfflineEnvelope();
        RaiseSession("offline", "Waiting for local market-data bridge.");
    }

    public void ApplySettings(UiSettingsMessage settings)
    {
        if (settings.StaleThresholdMs is int threshold)
        {
            _stateTracker.StaleThresholdMs = threshold;
            _logger.Log("settings.staleThreshold", new { threshold });
        }

        _platform.ApplyUiSettings(new UiPlatformSettings
        {
            HumanReviewedResearch = settings.HumanReviewedResearch ?? false,
            EvidenceGuidanceEnabled = settings.EvidenceGuidanceEnabled ?? false,
            ResearchReportJson = settings.ResearchReportJson,
            NewsCalendarCsv = settings.NewsCalendarCsv,
            RiskProfileJson = settings.RiskProfileJson
        });

        if (_latestSnapshot is not null)
        {
            _dispatcher.BeginInvoke(() =>
                PushSnapshot(_latestSnapshot, _stateTracker.LastSnapshotUtc ?? DateTimeOffset.UtcNow));
        }
    }

    private void OnPipeConnected()
    {
        _validator.Reset();
        _stateTracker.SetPipeConnected(true);
        _logger.Log("connection.established");
        RaiseSession("connected", "Connected to local market-data bridge.");
        _dispatcher.BeginInvoke(EvaluateStaleAndPush);
    }

    private void OnPipeDisconnected()
    {
        _stateTracker.SetPipeConnected(false);
        _latestSnapshot = null;
        _lastSource = null;
        _logger.Log("connection.lost");
        RaiseSession("disconnected", "Disconnected from local market-data bridge.");
        _dispatcher.BeginInvoke(PushOfflineEnvelope);
    }

    private void OnPipeError(string error)
    {
        _logger.Log("connection.error", new { error });
    }

    private void OnMessageReceived(string raw)
    {
        var validation = _validator.Validate(raw);
        if (validation.Result != MessageAcceptResult.Accepted)
        {
            _logger.Log("protocol.validation_failure", new
            {
                result = validation.Result.ToString(),
                error = validation.Error
            });

            if (validation.Result is MessageAcceptResult.RejectedMalformed
                or MessageAcceptResult.RejectedOversized
                or MessageAcceptResult.RejectedInvalidTimestamp)
            {
                RaiseSession("malformed", validation.Error ?? "Malformed message ignored.");
            }

            return;
        }

        var receivedAt = DateTimeOffset.UtcNow;

            if (validation.Snapshot is { } snapshot)
            {
                SnapshotDecisionEnricher.EnrichForHost(snapshot, _platform, dataStale: false, DateTimeOffset.UtcNow);
                _latestSnapshot = snapshot;
                _stateTracker.NoteSnapshot(receivedAt);

                if (_lastDecisionState != snapshot.Decision.State)
                {
                    _lastDecisionState = snapshot.Decision.State;
                    _logger.Log("decision.state_change", new { state = snapshot.Decision.State, source = snapshot.Source });
                    RaiseSession("decision", $"Decision state changed to {snapshot.Decision.State.ToUpperInvariant()}.");
                }

                if (_lastSource != snapshot.Source)
                {
                    _lastSource = snapshot.Source;
                    if (string.Equals(snapshot.Source, "ninjatrader", StringComparison.OrdinalIgnoreCase))
                    {
                        RaiseSession("ninjatrader", "NinjaTrader bridge connected.");
                    }
                    else if (string.Equals(snapshot.Source, "mock", StringComparison.OrdinalIgnoreCase))
                    {
                        RaiseSession("mock", "Mock bridge connected (DEMO DATA).");
                    }
                }

                _dispatcher.BeginInvoke(() => PushSnapshot(snapshot, receivedAt));
                return;
            }

        if (validation.Heartbeat is not null)
        {
            // Heartbeats keep the pipe alive but do not refresh snapshot age.
            return;
        }

        if (validation.Status is { } status)
        {
            RaiseSession("status", status.Message);
        }
    }

    private void OnStateChanged(EffectiveConnectionState previous, EffectiveConnectionState next)
    {
        _logger.Log("connection.state", new { from = previous.ToString(), to = next.ToString() });

        if (next == EffectiveConnectionState.Stale)
        {
            RaiseSession("stale", "Market data became stale.");
        }
        else if (previous == EffectiveConnectionState.Stale && next == EffectiveConnectionState.Live)
        {
            RaiseSession("reconnected", "Fresh market data resumed.");
        }
        else if (previous == EffectiveConnectionState.Offline && next == EffectiveConnectionState.Live)
        {
            RaiseSession("reconnected", "Bridge connection is live.");
        }
    }

    private void EvaluateStaleAndPush()
    {
        var now = DateTimeOffset.UtcNow;
        var state = _stateTracker.Evaluate(now);

        if (state == EffectiveConnectionState.Offline)
        {
            PushOfflineEnvelope();
            return;
        }

        if (_latestSnapshot is null)
        {
            PushOfflineEnvelope();
            return;
        }

        PushSnapshot(_latestSnapshot, _stateTracker.LastSnapshotUtc ?? now);
    }

    private void PushOfflineEnvelope()
    {
        var envelope = new HostToUiEnvelope
        {
            Kind = "connection",
            EffectiveConnectionState = "offline",
            DataAgeMs = null,
            ReceivedAtUtc = DateTimeOffset.UtcNow,
            StaleThresholdMs = _stateTracker.StaleThresholdMs,
            Payload = new
            {
                decision = new
                {
                    state = "offline",
                    headline = "BRIDGE OFFLINE",
                    explanation = "The local market-data bridge is not connected.",
                    whatToWaitFor = Array.Empty<string>(),
                    blockers = Array.Empty<string>()
                }
            }
        };

        UiMessage?.Invoke(envelope);
    }

    private void PushSnapshot(SnapshotMessage snapshot, DateTimeOffset receivedAt)
    {
        var now = DateTimeOffset.UtcNow;
        var state = _stateTracker.CurrentState;
        var ageMs = _stateTracker.GetDataAgeMs(now);
        var dataStale = state == EffectiveConnectionState.Stale;

        // Clone-like enrichment on a shallow copy of nested objects we mutate.
        SnapshotDecisionEnricher.EnrichForHost(snapshot, _platform, dataStale, now);

        if (!string.IsNullOrWhiteSpace(snapshot.Risk.LatestExecution) &&
            !string.Equals(_lastExecution, snapshot.Risk.LatestExecution, StringComparison.Ordinal))
        {
            _lastExecution = snapshot.Risk.LatestExecution;
            _platform.SessionReview.NoteObservedExecution(
                snapshot.Risk.LatestExecution,
                snapshot.Risk.Position,
                snapshot.Risk.Quantity,
                snapshot.Risk.AveragePrice,
                wasEligible: string.Equals(snapshot.Decision.State, "ready", StringComparison.OrdinalIgnoreCase),
                setupVersion: snapshot.Context?.StrategyVersion,
                plannedStop: snapshot.Context?.StopDistancePoints,
                plannedTarget: null,
                ruleStatus: snapshot.Context?.ValidationStatus ?? "unknown");
            RaiseSession("execution", $"Observed account execution: {snapshot.Risk.LatestExecution}");
        }

        // Host overrides decision presentation for offline/stale.
        var effectiveDecision = snapshot.Decision;
        if (state == EffectiveConnectionState.Stale)
        {
            effectiveDecision = new DecisionInfo
            {
                State = "stale",
                Headline = "DATA IS STALE",
                Explanation =
                    $"The most recent snapshot is {ageMs ?? 0} ms old, which exceeds the stale threshold. Guidance is disabled until fresh data arrives.",
                WhatToWaitFor = ["Wait for a fresh snapshot from the local bridge"],
                Blockers = snapshot.Decision.Blockers
            };
        }
        else if (state == EffectiveConnectionState.Offline)
        {
            effectiveDecision = new DecisionInfo
            {
                State = "offline",
                Headline = "BRIDGE OFFLINE",
                Explanation = "The local market-data bridge is not connected.",
                WhatToWaitFor = [],
                Blockers = []
            };
        }

        var sessionSummary = _platform.SessionReview.BuildSummary();

        var payload = new
        {
            schemaVersion = snapshot.SchemaVersion,
            type = snapshot.Type,
            source = snapshot.Source,
            sequence = snapshot.Sequence,
            sentAtUtc = snapshot.SentAtUtc,
            connection = new
            {
                state = ToWireState(state),
                provider = snapshot.Connection.Provider
            },
            market = snapshot.Market,
            decision = effectiveDecision,
            risk = snapshot.Risk,
            context = snapshot.Context,
            bridge = snapshot.Bridge,
            sessionReview = sessionSummary
        };

        var envelope = new HostToUiEnvelope
        {
            Kind = "snapshot",
            Payload = payload,
            EffectiveConnectionState = ToWireState(state),
            DataAgeMs = ageMs,
            ReceivedAtUtc = receivedAt,
            StaleThresholdMs = _stateTracker.StaleThresholdMs
        };

        UiMessage?.Invoke(envelope);
    }

    private static string ToWireState(EffectiveConnectionState state) =>
        state switch
        {
            EffectiveConnectionState.Live => "live",
            EffectiveConnectionState.Stale => "stale",
            _ => "offline"
        };

    private void RaiseSession(string type, string message)
    {
        _dispatcher.BeginInvoke(() => SessionEvent?.Invoke(type, message));
    }

    public string SerializeEnvelope(HostToUiEnvelope envelope) =>
        JsonSerializer.Serialize(envelope, JsonOptions);

    public async ValueTask DisposeAsync()
    {
        _staleTimer.Stop();
        _cts.Cancel();

        if (_pipeTask is not null)
        {
            try
            {
                await _pipeTask.ConfigureAwait(false);
            }
            catch
            {
                // ignored
            }
        }

        await _pipe.DisposeAsync().ConfigureAwait(false);
        _cts.Dispose();
    }
}
