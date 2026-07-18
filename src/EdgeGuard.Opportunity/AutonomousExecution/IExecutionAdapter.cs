namespace EdgeGuard.Opportunity.AutonomousExecution;

/// <summary>
/// Pluggable execution adapter. SimExecutionAdapter is the only implementation in this pass.
/// A future NinjaTrader live adapter can implement this without changing strategy/risk/UI.
/// </summary>
public interface IExecutionAdapter
{
    string AdapterName { get; }
    bool IsConnected { get; }

    void SetTickSize(decimal tickSize);

    event Action<AdapterOrder>? OrderUpdated;
    event Action<AdapterExecution>? ExecutionUpdated;
    event Action<bool>? ConnectionChanged;

    AdapterAccountSnapshot GetAccountSnapshot(string account, string instrument);
    AdapterPosition GetPositionSnapshot(string account, string instrument);
    IReadOnlyList<AdapterOrder> GetWorkingOrders(string account, string instrument);

    /// <summary>Submit entry. Returns order or rejection reason.</summary>
    (AdapterOrder? Order, string? RejectReason) SubmitEntry(ExecutionCommand command);

    (AdapterOrder? Order, string? RejectReason) CancelOrder(string orderId, string reason);

    (AdapterOrder? Order, string? RejectReason) SubmitProtectiveStop(
        ExecutionCommand command,
        string entryOrderId,
        int quantity,
        decimal stopPrice,
        string? ocoGroupId);

    (AdapterOrder? Order, string? RejectReason) SubmitProtectiveTarget(
        ExecutionCommand command,
        string entryOrderId,
        int quantity,
        decimal targetPrice,
        string? ocoGroupId);

    (bool Ok, string? RejectReason) Flatten(string account, string instrument, string reason);

    /// <summary>Advance SIM market for protective resolution (no-op for live adapters).</summary>
    void OnBar(string account, string instrument, BarQuote bar);

    void Reset();
}
