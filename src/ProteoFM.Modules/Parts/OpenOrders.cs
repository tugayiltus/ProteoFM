namespace ProteoFM.Modules.Parts;

/// <summary>
/// What was ordered and has not arrived yet. This is where purchase orders join the stock: as long as an open order covers the
/// target, no second one is proposed.
/// </summary>
public interface IOpenOrders
{
    /// <summary>The quantity of a part that is still to come to a store.</summary>
    Task<decimal> QuantityAsync(Guid partId, Guid warehouseId, CancellationToken cancellationToken);
}

/// <summary>There are no purchase orders yet, so nothing is on its way.</summary>
public sealed class NoOpenOrders : IOpenOrders
{
    public Task<decimal> QuantityAsync(Guid partId, Guid warehouseId, CancellationToken cancellationToken) =>
        Task.FromResult(0m);
}
