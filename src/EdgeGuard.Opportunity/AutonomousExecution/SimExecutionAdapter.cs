namespace EdgeGuard.Opportunity.AutonomousExecution;

/// <summary>
/// In-process paper broker. Deterministic fills at submitted prices; OCO stop/target;
/// bar-driven protective resolution. No NinjaTrader order submission.
/// </summary>
public sealed class SimExecutionAdapter : IExecutionAdapter
{
    private readonly object _gate = new();
    private readonly Dictionary<string, AdapterOrder> _orders = new(StringComparer.Ordinal);
    private readonly List<AdapterExecution> _executions = [];
    private readonly Dictionary<string, OpenPosition> _positions = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _rejectNextRole = new(StringComparer.OrdinalIgnoreCase);
    private bool _connected = true;
    private decimal _tickSize = 0.25m;

    public string AdapterName => "SimExecutionAdapter";
    public bool IsConnected
    {
        get { lock (_gate) return _connected; }
    }

    public event Action<AdapterOrder>? OrderUpdated;
    public event Action<AdapterExecution>? ExecutionUpdated;
    public event Action<bool>? ConnectionChanged;

    public void SetConnected(bool connected)
    {
        lock (_gate)
        {
            if (_connected == connected) return;
            _connected = connected;
        }
        ConnectionChanged?.Invoke(connected);
    }

    public void SetTickSize(decimal tickSize)
    {
        lock (_gate) _tickSize = tickSize > 0 ? tickSize : 0.25m;
    }

    /// <summary>Test hook: next submit of role will reject once.</summary>
    public void RejectNext(OrderRole role)
    {
        lock (_gate) _rejectNextRole.Add(role.ToString());
    }

    public AdapterAccountSnapshot GetAccountSnapshot(string account, string instrument)
    {
        lock (_gate)
        {
            return new AdapterAccountSnapshot
            {
                Account = account,
                IsSimulation = true,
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
        lock (_gate)
        {
            if (!_connected) return (null, "ADAPTER_DISCONNECTED");
            if (ShouldReject(OrderRole.Entry)) return (null, "ENTRY_REJECTED");

            var key = PosKey(command.Account, command.Instrument);
            if (_positions.TryGetValue(key, out var existing) && existing.Quantity != 0)
                return (null, "POSITION_ALREADY_OPEN");
            if (GetWorkingUnlocked(command.Account, command.Instrument).Count > 0)
                return (null, "WORKING_ORDERS_EXIST");

            var entry = Normalize(command.Entry);
            var side = string.Equals(command.Direction, "Long", StringComparison.OrdinalIgnoreCase) ? "Buy" : "Sell";
            var order = NewOrder(command, OrderRole.Entry, side, command.Quantity, entry, null, null);
            order.State = OrderLifecycleState.Filled;
            order.FilledQuantity = command.Quantity;
            _orders[order.OrderId] = order;

            var fill = NewExecution(order, command.Quantity, entry);
            _executions.Add(fill);
            _positions[key] = new OpenPosition
            {
                Account = command.Account,
                Instrument = command.Instrument,
                Side = string.Equals(command.Direction, "Long", StringComparison.OrdinalIgnoreCase)
                    ? PositionSide.Long : PositionSide.Short,
                Quantity = command.Quantity,
                AveragePrice = entry,
                CommandId = command.CommandId,
                SignalId = command.SignalId,
                EntryOrderId = order.OrderId
            };
            RaiseOrder(order);
            RaiseExec(fill);
            return (Clone(order), null);
        }
    }

    public (AdapterOrder? Order, string? RejectReason) CancelOrder(string orderId, string reason)
    {
        lock (_gate)
        {
            if (!_orders.TryGetValue(orderId, out var order))
                return (null, "ORDER_NOT_FOUND");
            if (order.State is OrderLifecycleState.Filled or OrderLifecycleState.Cancelled or OrderLifecycleState.Rejected)
                return (Clone(order), null);
            order.State = OrderLifecycleState.Cancelled;
            order.RejectReason = reason;
            order.UpdatedUtc = DateTimeOffset.UtcNow;
            RaiseOrder(order);
            return (Clone(order), null);
        }
    }

    public (AdapterOrder? Order, string? RejectReason) SubmitProtectiveStop(
        ExecutionCommand command,
        string entryOrderId,
        int quantity,
        decimal stopPrice,
        string? ocoGroupId)
    {
        lock (_gate)
        {
            if (!_connected) return (null, "ADAPTER_DISCONNECTED");
            if (ShouldReject(OrderRole.Stop)) return (null, "STOP_REJECTED");
            var exitSide = string.Equals(command.Direction, "Long", StringComparison.OrdinalIgnoreCase) ? "Sell" : "Buy";
            var order = NewOrder(command, OrderRole.Stop, exitSide, quantity, null, Normalize(stopPrice), ocoGroupId);
            _orders[order.OrderId] = order;
            if (_positions.TryGetValue(PosKey(command.Account, command.Instrument), out var pos))
                pos.StopOrderId = order.OrderId;
            RaiseOrder(order);
            return (Clone(order), null);
        }
    }

    public (AdapterOrder? Order, string? RejectReason) SubmitProtectiveTarget(
        ExecutionCommand command,
        string entryOrderId,
        int quantity,
        decimal targetPrice,
        string? ocoGroupId)
    {
        lock (_gate)
        {
            if (!_connected) return (null, "ADAPTER_DISCONNECTED");
            if (ShouldReject(OrderRole.Target)) return (null, "TARGET_REJECTED");
            var exitSide = string.Equals(command.Direction, "Long", StringComparison.OrdinalIgnoreCase) ? "Sell" : "Buy";
            var order = NewOrder(command, OrderRole.Target, exitSide, quantity, Normalize(targetPrice), null, ocoGroupId);
            _orders[order.OrderId] = order;
            if (_positions.TryGetValue(PosKey(command.Account, command.Instrument), out var pos))
                pos.TargetOrderId = order.OrderId;
            RaiseOrder(order);
            return (Clone(order), null);
        }
    }

    public (bool Ok, string? RejectReason) Flatten(string account, string instrument, string reason)
    {
        lock (_gate)
        {
            if (!_connected) return (false, "ADAPTER_DISCONNECTED");
            var key = PosKey(account, instrument);
            foreach (var o in _orders.Values
                         .Where(o => string.Equals(o.Account, account, StringComparison.OrdinalIgnoreCase)
                                     && InstrumentMatch(o.Instrument, instrument)
                                     && o.State is OrderLifecycleState.Working or OrderLifecycleState.PartiallyFilled)
                         .ToList())
            {
                o.State = OrderLifecycleState.Cancelled;
                o.RejectReason = reason;
                o.UpdatedUtc = DateTimeOffset.UtcNow;
                RaiseOrder(o);
            }

            if (_positions.TryGetValue(key, out var pos) && pos.Quantity != 0)
            {
                var side = pos.Side == PositionSide.Long ? "Sell" : "Buy";
                var flattenCmd = new ExecutionCommand
                {
                    CommandId = pos.CommandId ?? ExecutionKeyFactory.NewCommandId(),
                    ExecutionKey = "flatten",
                    SignalId = pos.SignalId ?? "flatten",
                    Account = account,
                    Instrument = instrument,
                    Direction = pos.Side == PositionSide.Long ? "Long" : "Short",
                    Quantity = pos.Quantity,
                    Entry = pos.AveragePrice ?? 0,
                    Stop = 0,
                    Target = 0,
                    ConfigHash = "",
                    ProfileHash = "",
                    CreatedUtc = DateTimeOffset.UtcNow
                };
                var order = NewOrder(flattenCmd, OrderRole.Flatten, side, pos.Quantity, pos.AveragePrice, null, null);
                order.State = OrderLifecycleState.Filled;
                order.FilledQuantity = pos.Quantity;
                _orders[order.OrderId] = order;
                var fill = NewExecution(order, pos.Quantity, pos.AveragePrice ?? 0m);
                _executions.Add(fill);
                RaiseOrder(order);
                RaiseExec(fill);
                _positions.Remove(key);
            }
            else
            {
                // Also try loose instrument match for position keys.
                foreach (var pk in _positions.Keys.Where(k => k.StartsWith(account.Trim().ToUpperInvariant() + "|", StringComparison.Ordinal)).ToList())
                {
                    if (!InstrumentMatch(pk.Split('|').Last(), instrument)) continue;
                    _positions.Remove(pk);
                }
            }
            return (true, null);
        }
    }

    public void OnBar(string account, string instrument, BarQuote bar)
    {
        AdapterOrder? filled = null;
        AdapterOrder? cancelSibling = null;
        AdapterExecution? exec = null;
        lock (_gate)
        {
            var key = PosKey(account, instrument);
            if (!_positions.TryGetValue(key, out var pos) || pos.Quantity == 0)
                return;

            AdapterOrder? stop = pos.StopOrderId is not null && _orders.TryGetValue(pos.StopOrderId, out var s) ? s : null;
            AdapterOrder? target = pos.TargetOrderId is not null && _orders.TryGetValue(pos.TargetOrderId, out var t) ? t : null;

            var hitStop = stop is { State: OrderLifecycleState.Working, StopPrice: not null }
                && (pos.Side == PositionSide.Long
                    ? bar.Low <= stop.StopPrice.Value
                    : bar.High >= stop.StopPrice.Value);
            var hitTarget = target is { State: OrderLifecycleState.Working, LimitPrice: not null }
                && (pos.Side == PositionSide.Long
                    ? bar.High >= target.LimitPrice.Value
                    : bar.Low <= target.LimitPrice.Value);

            // Stop-first ambiguity (matches research default).
            if (hitStop && stop is not null)
            {
                stop.State = OrderLifecycleState.Filled;
                stop.FilledQuantity = stop.Quantity;
                stop.UpdatedUtc = DateTimeOffset.UtcNow;
                filled = stop;
                exec = NewExecution(stop, stop.Quantity, stop.StopPrice!.Value);
                _executions.Add(exec);
                if (target is { State: OrderLifecycleState.Working })
                {
                    target.State = OrderLifecycleState.Cancelled;
                    target.UpdatedUtc = DateTimeOffset.UtcNow;
                    cancelSibling = target;
                }
                _positions.Remove(key);
            }
            else if (hitTarget && target is not null)
            {
                target.State = OrderLifecycleState.Filled;
                target.FilledQuantity = target.Quantity;
                target.UpdatedUtc = DateTimeOffset.UtcNow;
                filled = target;
                exec = NewExecution(target, target.Quantity, target.LimitPrice!.Value);
                _executions.Add(exec);
                if (stop is { State: OrderLifecycleState.Working })
                {
                    stop.State = OrderLifecycleState.Cancelled;
                    stop.UpdatedUtc = DateTimeOffset.UtcNow;
                    cancelSibling = stop;
                }
                _positions.Remove(key);
            }
        }

        if (filled is not null) RaiseOrder(filled);
        if (cancelSibling is not null) RaiseOrder(cancelSibling);
        if (exec is not null) RaiseExec(exec);
    }

    public void Reset()
    {
        lock (_gate)
        {
            _orders.Clear();
            _executions.Clear();
            _positions.Clear();
            _rejectNextRole.Clear();
            _connected = true;
        }
    }

    /// <summary>Test/support: remove protective orders while keeping position (triggers fail-safe).</summary>
    public void DropProtectiveOrders(string account, string instrument)
    {
        lock (_gate)
        {
            var key = PosKey(account, instrument);
            if (!_positions.TryGetValue(key, out var pos)) return;
            foreach (var id in new[] { pos.StopOrderId, pos.TargetOrderId })
            {
                if (id is null || !_orders.TryGetValue(id, out var o)) continue;
                _orders.Remove(id);
            }
            pos.StopOrderId = null;
            pos.TargetOrderId = null;
        }
    }

    /// <summary>Test/support: force position quantity mismatch.</summary>
    public void ForcePositionQuantity(string account, string instrument, int quantity)
    {
        lock (_gate)
        {
            var key = PosKey(account, instrument);
            if (!_positions.TryGetValue(key, out var pos)) return;
            pos.Quantity = quantity;
        }
    }

    private bool ShouldReject(OrderRole role)
    {
        var key = role.ToString();
        if (!_rejectNextRole.Remove(key)) return false;
        return true;
    }

    private AdapterPosition GetPositionUnlocked(string account, string instrument)
    {
        if (_positions.TryGetValue(PosKey(account, instrument), out var pos))
        {
            return new AdapterPosition
            {
                Account = account,
                Instrument = instrument,
                Side = pos.Side,
                Quantity = pos.Quantity,
                AveragePrice = pos.AveragePrice
            };
        }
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

    private AdapterOrder NewOrder(
        ExecutionCommand command,
        OrderRole role,
        string side,
        int qty,
        decimal? limit,
        decimal? stop,
        string? oco)
    {
        return new AdapterOrder
        {
            OrderId = "sim-" + Guid.NewGuid().ToString("N")[..12],
            CommandId = command.CommandId,
            SignalId = command.SignalId,
            Role = role,
            Instrument = command.Instrument,
            Account = command.Account,
            Side = side,
            Quantity = qty,
            LimitPrice = limit,
            StopPrice = stop,
            State = OrderLifecycleState.Working,
            OcoGroupId = oco,
            UpdatedUtc = DateTimeOffset.UtcNow
        };
    }

    private static AdapterExecution NewExecution(AdapterOrder order, int qty, decimal price) =>
        new()
        {
            ExecutionId = "simx-" + Guid.NewGuid().ToString("N")[..12],
            OrderId = order.OrderId,
            CommandId = order.CommandId,
            SignalId = order.SignalId,
            Instrument = order.Instrument,
            Account = order.Account,
            Side = order.Side,
            Quantity = qty,
            Price = price,
            TimeUtc = DateTimeOffset.UtcNow,
            Role = order.Role
        };

    private decimal Normalize(decimal price)
    {
        var tick = _tickSize <= 0 ? 0.25m : _tickSize;
        return Math.Round(price / tick, MidpointRounding.AwayFromZero) * tick;
    }

    private static string PosKey(string account, string instrument) =>
        account.Trim().ToUpperInvariant() + "|" + instrument.Trim().ToUpperInvariant();

    private static bool InstrumentMatch(string a, string b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase)
        || a.Contains(b, StringComparison.OrdinalIgnoreCase)
        || b.Contains(a, StringComparison.OrdinalIgnoreCase);

    private static AdapterOrder Clone(AdapterOrder o) => new()
    {
        OrderId = o.OrderId,
        CommandId = o.CommandId,
        SignalId = o.SignalId,
        Role = o.Role,
        Instrument = o.Instrument,
        Account = o.Account,
        Side = o.Side,
        Quantity = o.Quantity,
        FilledQuantity = o.FilledQuantity,
        LimitPrice = o.LimitPrice,
        StopPrice = o.StopPrice,
        State = o.State,
        OcoGroupId = o.OcoGroupId,
        RejectReason = o.RejectReason,
        UpdatedUtc = o.UpdatedUtc
    };

    private void RaiseOrder(AdapterOrder o) => OrderUpdated?.Invoke(Clone(o));
    private void RaiseExec(AdapterExecution e) => ExecutionUpdated?.Invoke(e);

    private sealed class OpenPosition
    {
        public required string Account { get; init; }
        public required string Instrument { get; init; }
        public required PositionSide Side { get; set; }
        public required int Quantity { get; set; }
        public decimal? AveragePrice { get; set; }
        public string? CommandId { get; set; }
        public string? SignalId { get; set; }
        public string? EntryOrderId { get; set; }
        public string? StopOrderId { get; set; }
        public string? TargetOrderId { get; set; }
    }
}
