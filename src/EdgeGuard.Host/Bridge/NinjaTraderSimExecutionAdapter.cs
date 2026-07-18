using EdgeGuard.Host.Protocol;
using EdgeGuard.Opportunity.AutonomousExecution;

namespace EdgeGuard.Host.Bridge;

/// <summary>
/// Host-side NinjaTrader SIM101 execution adapter. Commands flow over the named pipe;
/// state is rebuilt from bridge execution events.
/// </summary>
public sealed class NinjaTraderSimExecutionAdapter : IExecutionAdapter
{
    private readonly Func<ExecutionCommandMessage, Task> _sendAsync;
    private readonly object _gate = new();

    private readonly Dictionary<string, AdapterOrder> _orders = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _commandRoleToOrderId = new(StringComparer.Ordinal);
    private AdapterPosition _position = new()
    {
        Account = "Sim101",
        Instrument = "MNQ",
        Side = PositionSide.Flat,
        Quantity = 0
    };

    private string _account = "Sim101";
    private string _instrument = "MNQ";
    private string? _provider;
    private bool _providerVerified;
    private bool _allowlisted;
    private bool _automationLocked;
    private bool _connected;
    private bool _reconciled;
    private string? _bridgePipeHealth;
    private BridgePerformanceInfo? _bridgePerformance;
    private decimal _tickSize = 0.25m;
    private DateTimeOffset? _lastEventUtc;

    public NinjaTraderSimExecutionAdapter(Func<ExecutionCommandMessage, Task> sendAsync)
    {
        _sendAsync = sendAsync;
    }

    public string AdapterName => "NinjaTraderSimExecutionAdapter";
    public bool IsConnected
    {
        get { lock (_gate) return _connected; }
    }

    public bool ProviderVerified
    {
        get { lock (_gate) return _providerVerified; }
    }

    public bool Allowlisted
    {
        get { lock (_gate) return _allowlisted; }
    }

    public bool Reconciled
    {
        get { lock (_gate) return _reconciled; }
    }

    public bool AutomationLocked
    {
        get { lock (_gate) return _automationLocked; }
    }

    public string? BridgePipeHealth
    {
        get { lock (_gate) return _bridgePipeHealth; }
    }

    public BridgePerformanceInfo? BridgePerformance
    {
        get { lock (_gate) return _bridgePerformance; }
    }

    public event Action<AdapterOrder>? OrderUpdated;
    public event Action<AdapterExecution>? ExecutionUpdated;
    public event Action<bool>? ConnectionChanged;

    public void SetTickSize(decimal tickSize)
    {
        lock (_gate) _tickSize = tickSize > 0 ? tickSize : 0.25m;
    }

    public void OnPipeConnected()
    {
        lock (_gate)
        {
            _reconciled = false;
            _connected = true;
        }
        ConnectionChanged?.Invoke(true);
        _ = SendQueryStateAsync();
    }

    /// <summary>
    /// Clears a prior NT automation lock (e.g. after Emergency Stop) so Sim can re-arm
    /// without restarting the AddOn. Host only calls this when not EmergencyStopped.
    /// </summary>
    public void RequestClearAutomationLock()
    {
        _ = SendAsync(new ExecutionCommandMessage
        {
            RequestId = Guid.NewGuid().ToString("N"),
            Command = "clearAutomationLock",
            Account = _account,
            Instrument = _instrument
        });
        _ = SendQueryStateAsync();
    }

    public void OnPipeDisconnected()
    {
        lock (_gate)
        {
            _connected = false;
            _reconciled = false;
        }
        ConnectionChanged?.Invoke(false);
    }

    public void ApplyEvent(BridgeExecutionEventMessage evt)
    {
        AdapterOrder? raisedOrder = null;
        AdapterExecution? raisedExec = null;
        bool? connectionChanged = null;

        lock (_gate)
        {
            _lastEventUtc = evt.SentAtUtc == default ? DateTimeOffset.UtcNow : evt.SentAtUtc;

            switch (evt.Type)
            {
                case "connectionUpdate":
                    _connected = string.Equals(evt.State, "connected", StringComparison.OrdinalIgnoreCase)
                                 || string.Equals(evt.State, "live", StringComparison.OrdinalIgnoreCase);
                    connectionChanged = _connected;
                    break;

                case "bridgeHealth":
                    _bridgePipeHealth = evt.Health;
                    _bridgePerformance = new BridgePerformanceInfo
                    {
                        Health = evt.Health,
                        DegradeReason = evt.DegradeReason,
                        CriticalDepth = evt.CriticalDepth,
                        CriticalCapacity = evt.CriticalCapacity,
                        ReplaceableDepth = evt.ReplaceableDepth,
                        ReplaceableCapacity = evt.ReplaceableCapacity,
                        CriticalProduced = evt.CriticalProduced,
                        CriticalSent = evt.CriticalSent,
                        CriticalDropped = evt.CriticalDropped,
                        ReplaceableProduced = evt.ReplaceableProduced,
                        ReplaceableSent = evt.ReplaceableSent,
                        ReplaceableCoalesced = evt.ReplaceableCoalesced,
                        ReplaceableDropped = evt.ReplaceableDropped,
                        CallbackP95Ms = evt.CallbackP95Ms,
                        WriteP95Ms = evt.WriteP95Ms,
                        ManagedMemoryBytes = evt.ManagedMemoryBytes,
                        WorkerCount = evt.WorkerCount,
                        ActiveSubscriptions = evt.ActiveSubscriptions,
                        DuplicateSubscriptionWarning = evt.DuplicateSubscriptionWarning,
                        UpdatedAtUtc = _lastEventUtc
                    };
                    break;

                case "accountSnapshot":
                    if (!string.IsNullOrWhiteSpace(evt.Account))
                        _account = evt.Account!;
                    if (!string.IsNullOrWhiteSpace(evt.Instrument))
                        _instrument = evt.Instrument!;
                    _provider = evt.Provider;
                    _providerVerified = evt.ProviderVerified == true;
                    _allowlisted = evt.Allowlisted == true;
                    _automationLocked = evt.AutomationLocked == true;
                    EvaluateReconciledUnlocked();
                    break;

                case "positionUpdate":
                    ApplyPositionUnlocked(evt);
                    EvaluateReconciledUnlocked();
                    break;

                case "orderUpdate":
                    raisedOrder = ApplyOrderUnlocked(evt);
                    EvaluateReconciledUnlocked();
                    break;

                case "executionUpdate":
                    raisedExec = ApplyExecutionUnlocked(evt);
                    break;

                case "commandResult":
                    if (evt.Ok == true && !string.IsNullOrWhiteSpace(evt.OrderId)
                        && !string.IsNullOrWhiteSpace(evt.CommandId))
                    {
                        var key = evt.CommandId + "|Entry";
                        if (_commandRoleToOrderId.TryGetValue(key, out var pendingId)
                            && _orders.TryGetValue(pendingId, out var pending))
                        {
                            _orders.Remove(pendingId);
                            var confirmed = Clone(pending);
                            confirmed = MergeOrder(confirmed, orderId: evt.OrderId);
                            _orders[confirmed.OrderId] = confirmed;
                            _commandRoleToOrderId[key] = confirmed.OrderId;
                            raisedOrder = Clone(confirmed);
                        }
                    }
                    else if (evt.Ok == false)
                    {
                        var rejectKey = evt.CommandId + "|" + MapCommandRole(evt.Command);
                        if (!string.IsNullOrWhiteSpace(evt.CommandId)
                            && _commandRoleToOrderId.TryGetValue(rejectKey, out var oid)
                            && _orders.TryGetValue(oid, out var rejected))
                        {
                            var updated = MergeOrder(
                                rejected,
                                state: OrderLifecycleState.Rejected,
                                rejectReason: evt.Code ?? evt.Detail ?? "REJECTED");
                            _orders[oid] = updated;
                            raisedOrder = Clone(updated);
                        }
                    }
                    break;
            }
        }

        if (connectionChanged is { } c) ConnectionChanged?.Invoke(c);
        if (raisedOrder is not null) OrderUpdated?.Invoke(raisedOrder);
        if (raisedExec is not null) ExecutionUpdated?.Invoke(raisedExec);
    }

    public AdapterAccountSnapshot GetAccountSnapshot(string account, string instrument)
    {
        lock (_gate)
        {
            return new AdapterAccountSnapshot
            {
                Account = account,
                IsSimulation = _providerVerified,
                Connected = _connected,
                Position = GetPositionUnlocked(account, instrument),
                WorkingOrders = GetWorkingUnlocked(account, instrument)
            };
        }
    }

    public AdapterPosition GetPositionSnapshot(string account, string instrument)
    {
        lock (_gate) return GetPositionUnlocked(account, instrument);
    }

    public IReadOnlyList<AdapterOrder> GetWorkingOrders(string account, string instrument)
    {
        lock (_gate) return GetWorkingUnlocked(account, instrument);
    }

    public (AdapterOrder? Order, string? RejectReason) SubmitEntry(ExecutionCommand command)
    {
        if (!_connected) return (null, "ADAPTER_DISCONNECTED");
        if (!_providerVerified) return (null, "PROVIDER_NOT_VERIFIED");
        if (!_allowlisted) return (null, "ACCOUNT_NOT_ALLOWLISTED");
        if (_automationLocked) return (null, "AUTOMATION_LOCKED");

        var side = string.Equals(command.Direction, "Long", StringComparison.OrdinalIgnoreCase) ? "Buy" : "Sell";
        var order = new AdapterOrder
        {
            OrderId = "nt-pending-" + command.CommandId,
            CommandId = command.CommandId,
            SignalId = command.SignalId,
            Role = OrderRole.Entry,
            Instrument = command.Instrument,
            Account = command.Account,
            Side = side,
            Quantity = command.Quantity,
            LimitPrice = command.Entry,
            State = OrderLifecycleState.Working,
            UpdatedUtc = DateTimeOffset.UtcNow
        };

        lock (_gate)
        {
            _orders[order.OrderId] = order;
            _commandRoleToOrderId[command.CommandId + "|Entry"] = order.OrderId;
        }

        _ = SendAsync(new ExecutionCommandMessage
        {
            RequestId = Guid.NewGuid().ToString("N"),
            CommandId = command.CommandId,
            SignalId = command.SignalId,
            Command = "submitEntry",
            Account = command.Account,
            Instrument = command.Instrument,
            Direction = command.Direction,
            Quantity = command.Quantity,
            Role = "Entry"
        });

        return (Clone(order), null);
    }

    public (AdapterOrder? Order, string? RejectReason) CancelOrder(string orderId, string reason)
    {
        if (!_connected) return (null, "ADAPTER_DISCONNECTED");
        _ = SendAsync(new ExecutionCommandMessage
        {
            RequestId = Guid.NewGuid().ToString("N"),
            Command = "cancelOrder",
            OrderId = orderId
        });
        lock (_gate)
        {
            if (_orders.TryGetValue(orderId, out var order))
            {
                var updated = MergeOrder(order, state: OrderLifecycleState.Cancelled, rejectReason: reason);
                _orders[orderId] = updated;
                return (Clone(updated), null);
            }
        }
        return (null, "ORDER_NOT_FOUND");
    }

    public (AdapterOrder? Order, string? RejectReason) SubmitProtectiveStop(
        ExecutionCommand command,
        string entryOrderId,
        int quantity,
        decimal stopPrice,
        string? ocoGroupId)
    {
        return SubmitProtective(command, entryOrderId, quantity, stopPrice, null, ocoGroupId, "Stop", "submitProtectiveStop");
    }

    public (AdapterOrder? Order, string? RejectReason) SubmitProtectiveTarget(
        ExecutionCommand command,
        string entryOrderId,
        int quantity,
        decimal targetPrice,
        string? ocoGroupId)
    {
        return SubmitProtective(command, entryOrderId, quantity, null, targetPrice, ocoGroupId, "Target", "submitProtectiveTarget");
    }

    public (bool Ok, string? RejectReason) Flatten(string account, string instrument, string reason)
    {
        if (!_connected) return (false, "ADAPTER_DISCONNECTED");
        var cmd = string.Equals(reason, "operator_emergency", StringComparison.OrdinalIgnoreCase)
                  || reason.Contains("EMERGENCY", StringComparison.OrdinalIgnoreCase)
            ? "emergencyFlatten"
            : "flatten";
        _ = SendAsync(new ExecutionCommandMessage
        {
            RequestId = Guid.NewGuid().ToString("N"),
            Command = cmd,
            Account = account,
            Instrument = instrument
        });
        _ = SendAsync(new ExecutionCommandMessage
        {
            RequestId = Guid.NewGuid().ToString("N"),
            Command = "cancelBotOrders",
            Account = account,
            Instrument = instrument
        });
        return (true, null);
    }

    public void OnBar(string account, string instrument, BarQuote bar)
    {
        /* NT adapter: protective resolution is broker-side. */
    }

    public void Reset()
    {
        lock (_gate)
        {
            _orders.Clear();
            _commandRoleToOrderId.Clear();
            _position = new AdapterPosition
            {
                Account = _account,
                Instrument = _instrument,
                Side = PositionSide.Flat,
                Quantity = 0
            };
            _reconciled = false;
            _providerVerified = false;
            _allowlisted = false;
            _automationLocked = false;
        }
    }

    private (AdapterOrder? Order, string? RejectReason) SubmitProtective(
        ExecutionCommand command,
        string entryOrderId,
        int quantity,
        decimal? stopPrice,
        decimal? targetPrice,
        string? ocoGroupId,
        string role,
        string commandName)
    {
        if (!_connected) return (null, "ADAPTER_DISCONNECTED");
        if (!_providerVerified) return (null, "PROVIDER_NOT_VERIFIED");
        if (_automationLocked) return (null, "AUTOMATION_LOCKED");

        var exitSide = string.Equals(command.Direction, "Long", StringComparison.OrdinalIgnoreCase) ? "Sell" : "Buy";
        var orderRole = string.Equals(role, "Stop", StringComparison.OrdinalIgnoreCase)
            ? OrderRole.Stop
            : OrderRole.Target;
        var order = new AdapterOrder
        {
            OrderId = "nt-pending-" + command.CommandId + "-" + role,
            CommandId = command.CommandId,
            SignalId = command.SignalId,
            Role = orderRole,
            Instrument = command.Instrument,
            Account = command.Account,
            Side = exitSide,
            Quantity = quantity,
            LimitPrice = targetPrice,
            StopPrice = stopPrice,
            State = OrderLifecycleState.Working,
            OcoGroupId = ocoGroupId,
            UpdatedUtc = DateTimeOffset.UtcNow
        };

        lock (_gate)
        {
            _orders[order.OrderId] = order;
            _commandRoleToOrderId[command.CommandId + "|" + role] = order.OrderId;
        }

        _ = SendAsync(new ExecutionCommandMessage
        {
            RequestId = Guid.NewGuid().ToString("N"),
            CommandId = command.CommandId,
            SignalId = command.SignalId,
            Command = commandName,
            Account = command.Account,
            Instrument = command.Instrument,
            Direction = command.Direction,
            Quantity = quantity,
            StopPrice = stopPrice.HasValue ? (double)stopPrice.Value : null,
            LimitPrice = targetPrice.HasValue ? (double)targetPrice.Value : null,
            Oco = ocoGroupId,
            Role = role
        });

        return (Clone(order), null);
    }

    private Task SendQueryStateAsync() =>
        SendAsync(new ExecutionCommandMessage
        {
            RequestId = Guid.NewGuid().ToString("N"),
            Command = "queryState",
            Account = _account,
            Instrument = _instrument
        });

    private Task SendAsync(ExecutionCommandMessage msg)
    {
        msg.SentAtUtc = DateTimeOffset.UtcNow;
        return _sendAsync(msg);
    }

    private void ApplyPositionUnlocked(BridgeExecutionEventMessage evt)
    {
        if (!string.IsNullOrWhiteSpace(evt.Account))
            _account = evt.Account!;
        if (!string.IsNullOrWhiteSpace(evt.Instrument))
            _instrument = evt.Instrument!;

        var qty = evt.Quantity ?? 0;
        var side = PositionSide.Flat;
        if (qty > 0)
        {
            side = string.Equals(evt.Side, "short", StringComparison.OrdinalIgnoreCase)
                ? PositionSide.Short
                : PositionSide.Long;
        }

        _position = new AdapterPosition
        {
            Account = _account,
            Instrument = _instrument,
            Side = side,
            Quantity = qty,
            AveragePrice = evt.AveragePrice.HasValue ? (decimal)evt.AveragePrice.Value : null
        };
    }

    private AdapterOrder? ApplyOrderUnlocked(BridgeExecutionEventMessage evt)
    {
        if (string.IsNullOrWhiteSpace(evt.OrderId))
            return null;

        var role = ParseRole(evt.Role);
        var side = evt.Side ?? "Buy";
        var existing = _orders.TryGetValue(evt.OrderId, out var prior) ? prior : null;
        var order = MergeOrder(
            existing,
            orderId: evt.OrderId!,
            commandId: evt.CommandId ?? existing?.CommandId ?? "",
            signalId: evt.SignalId ?? existing?.SignalId ?? "",
            role: role,
            instrument: evt.Instrument ?? _instrument,
            account: evt.Account ?? _account,
            side: side,
            quantity: evt.Quantity ?? existing?.Quantity ?? 0,
            state: ParseState(evt.State),
            filledQuantity: evt.FilledQuantity ?? existing?.FilledQuantity ?? 0,
            limitPrice: evt.LimitPrice.HasValue ? (decimal)evt.LimitPrice.Value : existing?.LimitPrice,
            stopPrice: evt.StopPrice.HasValue ? (decimal)evt.StopPrice.Value : existing?.StopPrice,
            ocoGroupId: evt.Oco ?? existing?.OcoGroupId,
            updatedUtc: DateTimeOffset.UtcNow);

        _orders[order.OrderId] = order;
        if (!string.IsNullOrWhiteSpace(evt.CommandId) && !string.IsNullOrWhiteSpace(evt.Role))
            _commandRoleToOrderId[evt.CommandId + "|" + evt.Role] = order.OrderId;
        return Clone(order);
    }

    private AdapterExecution? ApplyExecutionUnlocked(BridgeExecutionEventMessage evt)
    {
        if (string.IsNullOrWhiteSpace(evt.ExecutionId) || string.IsNullOrWhiteSpace(evt.OrderId))
            return null;

        var exec = new AdapterExecution
        {
            ExecutionId = evt.ExecutionId!,
            OrderId = evt.OrderId!,
            CommandId = evt.CommandId ?? "",
            SignalId = evt.SignalId ?? "",
            Instrument = evt.Instrument ?? _instrument,
            Account = evt.Account ?? _account,
            Side = evt.Side ?? "Buy",
            Quantity = evt.Quantity ?? 0,
            Price = evt.Price.HasValue ? (decimal)evt.Price.Value : 0m,
            TimeUtc = evt.TimeUtc ?? DateTimeOffset.UtcNow,
            Role = ParseRole(evt.Role)
        };

        if (_orders.TryGetValue(exec.OrderId, out var order))
        {
            var filledQty = Math.Max(order.FilledQuantity, exec.Quantity);
            var state = filledQty >= order.Quantity
                ? OrderLifecycleState.Filled
                : filledQty > 0
                    ? OrderLifecycleState.PartiallyFilled
                    : order.State;
            _orders[order.OrderId] = MergeOrder(order, filledQuantity: filledQty, state: state);
        }

        return exec;
    }

    private void EvaluateReconciledUnlocked()
    {
        // Automation lock is a separate ARM gate — do not conflate it with reconcile.
        if (!_providerVerified || !_allowlisted)
        {
            _reconciled = false;
            return;
        }

        var hasUnknownOrders = _orders.Values.Any(o =>
            o.State is OrderLifecycleState.Working or OrderLifecycleState.PartiallyFilled
            && !IsBotOrder(o));
        var posOpen = _position.Side != PositionSide.Flat && _position.Quantity != 0;
        _reconciled = !hasUnknownOrders && !posOpen;
    }

    private static bool IsBotOrder(AdapterOrder o) =>
        o.CommandId.StartsWith("cmd-", StringComparison.OrdinalIgnoreCase)
        || (o.OrderId?.StartsWith("nt-", StringComparison.OrdinalIgnoreCase) ?? false);

    private AdapterPosition GetPositionUnlocked(string account, string instrument)
    {
        if (string.Equals(_position.Account, account, StringComparison.OrdinalIgnoreCase)
            && InstrumentMatch(_position.Instrument, instrument))
            return _position;

        return new AdapterPosition
        {
            Account = account,
            Instrument = instrument,
            Side = PositionSide.Flat,
            Quantity = 0
        };
    }

    private List<AdapterOrder> GetWorkingUnlocked(string account, string instrument) =>
        _orders.Values
            .Where(o => string.Equals(o.Account, account, StringComparison.OrdinalIgnoreCase)
                        && InstrumentMatch(o.Instrument, instrument)
                        && o.State is OrderLifecycleState.Working or OrderLifecycleState.PartiallyFilled)
            .Select(Clone)
            .ToList();

    private static OrderRole ParseRole(string? role) =>
        role?.ToLowerInvariant() switch
        {
            "entry" => OrderRole.Entry,
            "stop" => OrderRole.Stop,
            "target" => OrderRole.Target,
            "flatten" => OrderRole.Flatten,
            _ => OrderRole.Entry
        };

    private static OrderLifecycleState ParseState(string? state) =>
        state?.ToLowerInvariant() switch
        {
            "filled" => OrderLifecycleState.Filled,
            "partiallyfilled" => OrderLifecycleState.PartiallyFilled,
            "cancelled" => OrderLifecycleState.Cancelled,
            "rejected" => OrderLifecycleState.Rejected,
            _ => OrderLifecycleState.Working
        };

    private static string MapCommandRole(string? command) =>
        command?.ToLowerInvariant() switch
        {
            "submitprotectivestop" => "Stop",
            "submitprotectivetarget" => "Target",
            "submitentry" => "Entry",
            _ => "Entry"
        };

    private static bool InstrumentMatch(string a, string b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase)
        || a.Contains(b, StringComparison.OrdinalIgnoreCase)
        || b.Contains(a, StringComparison.OrdinalIgnoreCase);

    private static AdapterOrder MergeOrder(
        AdapterOrder? existing,
        string? orderId = null,
        string? commandId = null,
        string? signalId = null,
        OrderRole? role = null,
        string? instrument = null,
        string? account = null,
        string? side = null,
        int? quantity = null,
        OrderLifecycleState? state = null,
        int? filledQuantity = null,
        decimal? limitPrice = null,
        decimal? stopPrice = null,
        string? ocoGroupId = null,
        string? rejectReason = null,
        DateTimeOffset? updatedUtc = null) =>
        new()
        {
            OrderId = orderId ?? existing?.OrderId ?? "",
            CommandId = commandId ?? existing?.CommandId ?? "",
            SignalId = signalId ?? existing?.SignalId ?? "",
            Role = role ?? existing?.Role ?? OrderRole.Entry,
            Instrument = instrument ?? existing?.Instrument ?? "",
            Account = account ?? existing?.Account ?? "",
            Side = side ?? existing?.Side ?? "Buy",
            Quantity = quantity ?? existing?.Quantity ?? 0,
            FilledQuantity = filledQuantity ?? existing?.FilledQuantity ?? 0,
            LimitPrice = limitPrice ?? existing?.LimitPrice,
            StopPrice = stopPrice ?? existing?.StopPrice,
            State = state ?? existing?.State ?? OrderLifecycleState.Working,
            OcoGroupId = ocoGroupId ?? existing?.OcoGroupId,
            RejectReason = rejectReason ?? existing?.RejectReason,
            UpdatedUtc = updatedUtc ?? existing?.UpdatedUtc ?? DateTimeOffset.UtcNow
        };

    private static AdapterOrder Clone(AdapterOrder o) => MergeOrder(o);
}

