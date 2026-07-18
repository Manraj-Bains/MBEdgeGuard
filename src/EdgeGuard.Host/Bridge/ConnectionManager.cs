using System.Text.Json;
using System.Windows.Threading;
using EdgeGuard.Host.Logging;
using EdgeGuard.Host.Pipe;
using EdgeGuard.Host.Platform;
using EdgeGuard.Host.Protocol;
using EdgeGuard.Host.State;
using EdgeGuard.Opportunity.FrozenScalperOnly;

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
    private readonly HostDiagnostics _diagnostics;
    private readonly RendererStateCache _renderer = new();
    private readonly Dispatcher _dispatcher;
    private readonly CancellationTokenSource _cts = new();
    private readonly DispatcherTimer _staleTimer;
    private Task? _pipeTask;
    private string? _lastDecisionState;
    private string? _lastSource;
    private string? _lastExecution;
    private SnapshotMessage? _latestSnapshot;
    private long _sourceSessionId;

    public ConnectionManager(
        Dispatcher dispatcher,
        JsonlLogger logger,
        string? pipeName = null,
        PlatformServices? platform = null,
        FrozenScalperRuntimeOptions? runtimeOptions = null)
    {
        _dispatcher = dispatcher;
        _logger = logger;
        _diagnostics = new HostDiagnostics(logger);
        _platform = platform ?? new PlatformServices(runtimeOptions: runtimeOptions);
        _pipe = new NamedPipeClientService(pipeName);

        _platform.BindNinjaTraderTransport(SendExecutionCommandAsync);

        _pipe.Connected += OnPipeConnected;
        _pipe.Disconnected += OnPipeDisconnected;
        _pipe.MessageReceived += OnMessageReceived;
        _pipe.ErrorOccurred += OnPipeError;

        _stateTracker.StateChanged += OnStateChanged;

        _staleTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _staleTimer.Tick += (_, _) =>
        {
            EvaluateStaleAndPush();
            _diagnostics.MaybePublishAggregate(TimeSpan.FromSeconds(15));
        };
    }

    public ConnectionStateTracker StateTracker => _stateTracker;
    public SnapshotMessage? LatestSnapshot => _latestSnapshot;
    public PlatformServices Platform => _platform;
    public HostDiagnostics Diagnostics => _diagnostics;
    public RendererStateCache Renderer => _renderer;
    public long SourceSessionId => Interlocked.Read(ref _sourceSessionId);

    public event Action<HostToUiEnvelope>? UiMessage;
    public event Action<string, string>? SessionEvent;

    public void Start()
    {
        _staleTimer.Start();
        _pipeTask = Task.Run(() => _pipe.RunAsync(_cts.Token));
        PushOfflineEnvelope();
        RaiseSession("offline", "Waiting for local market-data bridge.");
    }

    public Task SendExecutionCommandAsync(ExecutionCommandMessage message)
    {
        var json = JsonSerializer.Serialize(message, JsonOptions);
        _ = Task.Run(async () =>
        {
            try
            {
                await _pipe.WriteLineAsync(json, _cts.Token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _diagnostics.Event("execution.command_send_failed", new { error = ex.Message });
            }
        });
        return Task.CompletedTask;
    }

    public void AttachExecutionAdapter() =>
        _platform.BindNinjaTraderTransport(SendExecutionCommandAsync);

    public void ApplySettings(UiSettingsMessage settings)
    {
        if (settings.StaleThresholdMs is int threshold)
        {
            _stateTracker.StaleThresholdMs = threshold;
            _diagnostics.Event("settings.staleThreshold", new { threshold });
        }

        _platform.ApplyUiSettings(new UiPlatformSettings
        {
            HumanReviewedResearch = settings.HumanReviewedResearch ?? false,
            EvidenceGuidanceEnabled = settings.EvidenceGuidanceEnabled ?? false,
            ResearchReportJson = settings.ResearchReportJson,
            NewsCalendarCsv = settings.NewsCalendarCsv,
            RiskProfileJson = settings.RiskProfileJson,
            TradingMode = settings.TradingMode
        });

        ReplayLatestToRenderer("settings-applied");
    }

    public void NotifyRendererReady(string? rendererVersion, int[]? supportedSchemaVersions)
    {
        _renderer.MarkRendererReady(rendererVersion);
        _diagnostics.Increment("renderer_ready_received");
        _diagnostics.Event("renderer.ready", new
        {
            rendererVersion,
            supportedSchemaVersions,
            hasSnapshot = _latestSnapshot is not null,
            connection = ToWireState(_stateTracker.CurrentState),
            sourceSessionId = SourceSessionId
        }, mirrorConsole: true);

        ReplayLatestToRenderer("renderer-ready");
    }

    public void NotifyRendererNotReady(string reason)
    {
        _renderer.MarkRendererNotReady();
        _diagnostics.Increment("renderer_not_ready");
        _diagnostics.Event("renderer.not_ready", new { reason }, mirrorConsole: true);
    }

    public void NotifyRendererSnapshotAccepted(long sequence, string? source)
    {
        _diagnostics.Increment("renderer_snapshot_accepted");
        _diagnostics.Event("renderer.snapshot_accepted", new { sequence, source });
    }

    public void NotifyRendererSnapshotRejected(long? sequence, object? issues)
    {
        _diagnostics.Increment("renderer_snapshot_rejected");
        _diagnostics.Event("renderer.snapshot_rejected", new { sequence, issues }, mirrorConsole: true);
    }

    public void ReplayLatestToRenderer(string reason)
    {
        _dispatcher.BeginInvoke(() =>
        {
            if (!_renderer.RendererReady)
            {
                _diagnostics.Event("renderer.replay_skipped", new { reason, cause = "renderer_not_ready" });
                return;
            }

            var state = _stateTracker.CurrentState;
            _diagnostics.Increment("renderer_replay");
            _diagnostics.Event("renderer.replay", new
            {
                reason,
                state = ToWireState(state),
                hasSnapshot = _latestSnapshot is not null,
                sequence = _latestSnapshot?.Sequence
            }, mirrorConsole: true);

            if (state == EffectiveConnectionState.Offline || _latestSnapshot is null)
            {
                PushOfflineEnvelope();
                return;
            }

            PushSnapshot(_latestSnapshot, _stateTracker.LastSnapshotUtc ?? DateTimeOffset.UtcNow);
        });
    }

    private void OnPipeConnected()
    {
        _validator.Reset();
        Interlocked.Increment(ref _sourceSessionId);
        _stateTracker.SetPipeConnected(true);
        _renderer.SetConnectionState("live");
        _diagnostics.Increment("pipe_connected");
        _diagnostics.Event("connection.established", new { sourceSessionId = SourceSessionId }, mirrorConsole: true);
        RaiseSession("connected", "Connected to local market-data bridge.");
        _platform.OnBridgePipeConnected();
        _dispatcher.BeginInvoke(EvaluateStaleAndPush);
    }

    private void OnPipeDisconnected()
    {
        _stateTracker.SetPipeConnected(false);
        var lastSource = _lastSource;
        _latestSnapshot = null;
        _renderer.ClearSnapshotOnDisconnect(preserveSourceIdentity: string.Equals(lastSource, "ninjatrader", StringComparison.OrdinalIgnoreCase));
        _lastSource = lastSource; // keep identity for UI until mock arrives
        _diagnostics.Increment("pipe_disconnected");
        _diagnostics.Event("connection.lost", new { lastSource }, mirrorConsole: true);
        RaiseSession("disconnected", "Disconnected from local market-data bridge.");
        _platform.OnBridgePipeDisconnected();
        _dispatcher.BeginInvoke(PushOfflineEnvelope);
    }

    private void OnPipeError(string error)
    {
        _diagnostics.Increment("pipe_errors");
        _diagnostics.Event("connection.error", new { error }, mirrorConsole: true);
    }

    private void OnMessageReceived(string raw)
    {
        _diagnostics.Increment("frames_received");
        var validation = _validator.Validate(raw);
        if (validation.Result != MessageAcceptResult.Accepted)
        {
            _diagnostics.Increment("frames_rejected_" + validation.Result);
            var excerpt = raw.Length <= 400 ? raw : raw[..400] + "…";
            long? seq = null;
            string? source = null;
            try
            {
                using var doc = JsonDocument.Parse(raw);
                if (doc.RootElement.TryGetProperty("sequence", out var s) && s.TryGetInt64(out var sv))
                    seq = sv;
                if (doc.RootElement.TryGetProperty("source", out var src))
                    source = src.GetString();
            }
            catch
            {
                // ignore excerpt parse
            }

            _diagnostics.LogValidationFailure(
                validation.Result.ToString(),
                validation.Error,
                source,
                seq,
                excerpt);

            if (validation.Result is MessageAcceptResult.RejectedMalformed
                or MessageAcceptResult.RejectedOversized
                or MessageAcceptResult.RejectedInvalidTimestamp)
            {
                RaiseSession("malformed", validation.Error ?? "Malformed message ignored.");
            }

            return;
        }

        var receivedAt = DateTimeOffset.UtcNow;
        _diagnostics.Increment("frames_accepted");

        if (validation.Snapshot is { } snapshot)
        {
            SnapshotDecisionEnricher.EnrichForHost(snapshot, _platform, dataStale: false, DateTimeOffset.UtcNow);
            _latestSnapshot = snapshot;
            _renderer.NoteValidSnapshot(snapshot, receivedAt);
            _stateTracker.NoteSnapshot(receivedAt);
            _diagnostics.Increment("snapshots_stored");

            if (_lastDecisionState != snapshot.Decision.State)
            {
                _lastDecisionState = snapshot.Decision.State;
                _diagnostics.Event("decision.state_change", new { state = snapshot.Decision.State, source = snapshot.Source });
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
            _diagnostics.Increment("heartbeats_accepted");
            return;
        }

        if (validation.ExecutionEvent is { } executionEvent)
        {
            _diagnostics.Increment("execution_events_accepted");
            _platform.HandleExecutionEvent(executionEvent);
            return;
        }

        if (validation.Status is { } status)
        {
            RaiseSession("status", status.Message);
        }
    }

    private void OnStateChanged(EffectiveConnectionState previous, EffectiveConnectionState next)
    {
        _renderer.SetConnectionState(ToWireState(next));
        _diagnostics.Event("connection.state", new { from = previous.ToString(), to = next.ToString() }, mirrorConsole: true);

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
        var lastSource = _renderer.LastSource ?? _lastSource;
        var envelope = new HostToUiEnvelope
        {
            Kind = "connection",
            EffectiveConnectionState = "offline",
            DataAgeMs = null,
            ReceivedAtUtc = DateTimeOffset.UtcNow,
            StaleThresholdMs = _stateTracker.StaleThresholdMs,
            Payload = new
            {
                type = "connection",
                message = "Bridge offline",
                lastSource,
                sourceSessionId = SourceSessionId
            }
        };

        EmitUi(envelope);
    }

    private void PushSnapshot(SnapshotMessage snapshot, DateTimeOffset receivedAt)
    {
        var now = DateTimeOffset.UtcNow;
        var state = _stateTracker.CurrentState;
        var ageMs = _stateTracker.GetDataAgeMs(now);
        var dataStale = state == EffectiveConnectionState.Stale;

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
            sessionReview = sessionSummary,
            sourceSessionId = SourceSessionId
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

        EmitUi(envelope);
    }

    private void EmitUi(HostToUiEnvelope envelope)
    {
        if (!_renderer.RendererReady)
        {
            _diagnostics.Increment("ui_post_deferred_renderer_not_ready");
            return;
        }

        _diagnostics.Increment("ui_post_attempted");
        try
        {
            UiMessage?.Invoke(envelope);
            _diagnostics.Increment("ui_post_invoked");
        }
        catch (Exception ex)
        {
            _diagnostics.Increment("ui_post_failed");
            _diagnostics.Event("webview.post_invoke_failed", new { error = ex.Message }, mirrorConsole: true);
        }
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
