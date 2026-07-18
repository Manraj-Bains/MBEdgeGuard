using EdgeGuard.Opportunity.AutonomousExecution;

namespace EdgeGuard.Host.Bridge;

/// <summary>
/// Delegates to InternalPaperSim or NinjaTraderSim based on runtime options.
/// </summary>
public sealed class DualExecutionAdapter : IExecutionAdapter
{
    private readonly SimExecutionAdapter _paper;
    private readonly Func<ExecutionAdapterKind> _kind;
    private NinjaTraderSimExecutionAdapter? _nt;

    public DualExecutionAdapter(SimExecutionAdapter paper, Func<ExecutionAdapterKind> kind)
    {
        _paper = paper;
        _kind = kind;
    }

    public SimExecutionAdapter Paper => _paper;
    public NinjaTraderSimExecutionAdapter? NinjaTrader => _nt;

    public void BindNinjaTrader(NinjaTraderSimExecutionAdapter adapter)
    {
        if (_nt is not null)
        {
            _nt.OrderUpdated -= ForwardOrder;
            _nt.ExecutionUpdated -= ForwardExecution;
            _nt.ConnectionChanged -= ForwardConnection;
        }

        _nt = adapter;
        _nt.OrderUpdated += ForwardOrder;
        _nt.ExecutionUpdated += ForwardExecution;
        _nt.ConnectionChanged += ForwardConnection;
    }

    private IExecutionAdapter Active =>
        _kind() == ExecutionAdapterKind.NinjaTraderSim && _nt is not null ? _nt : _paper;

    public string AdapterName => Active.AdapterName;
    public bool IsConnected => Active.IsConnected;

    public event Action<AdapterOrder>? OrderUpdated;
    public event Action<AdapterExecution>? ExecutionUpdated;
    public event Action<bool>? ConnectionChanged;

    public void SetTickSize(decimal tickSize)
    {
        _paper.SetTickSize(tickSize);
        _nt?.SetTickSize(tickSize);
    }

    public AdapterAccountSnapshot GetAccountSnapshot(string account, string instrument) =>
        Active.GetAccountSnapshot(account, instrument);

    public AdapterPosition GetPositionSnapshot(string account, string instrument) =>
        Active.GetPositionSnapshot(account, instrument);

    public IReadOnlyList<AdapterOrder> GetWorkingOrders(string account, string instrument) =>
        Active.GetWorkingOrders(account, instrument);

    public (AdapterOrder? Order, string? RejectReason) SubmitEntry(ExecutionCommand command) =>
        Active.SubmitEntry(command);

    public (AdapterOrder? Order, string? RejectReason) CancelOrder(string orderId, string reason) =>
        Active.CancelOrder(orderId, reason);

    public (AdapterOrder? Order, string? RejectReason) SubmitProtectiveStop(
        ExecutionCommand command,
        string entryOrderId,
        int quantity,
        decimal stopPrice,
        string? ocoGroupId) =>
        Active.SubmitProtectiveStop(command, entryOrderId, quantity, stopPrice, ocoGroupId);

    public (AdapterOrder? Order, string? RejectReason) SubmitProtectiveTarget(
        ExecutionCommand command,
        string entryOrderId,
        int quantity,
        decimal targetPrice,
        string? ocoGroupId) =>
        Active.SubmitProtectiveTarget(command, entryOrderId, quantity, targetPrice, ocoGroupId);

    public (bool Ok, string? RejectReason) Flatten(string account, string instrument, string reason) =>
        Active.Flatten(account, instrument, reason);

    public void OnBar(string account, string instrument, BarQuote bar) =>
        Active.OnBar(account, instrument, bar);

    public void Reset()
    {
        _paper.Reset();
        _nt?.Reset();
    }

    private void ForwardOrder(AdapterOrder o) => OrderUpdated?.Invoke(o);
    private void ForwardExecution(AdapterExecution e) => ExecutionUpdated?.Invoke(e);
    private void ForwardConnection(bool c) => ConnectionChanged?.Invoke(c);
}
