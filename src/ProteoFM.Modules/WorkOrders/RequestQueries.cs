using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

internal static class RequestQueries
{
    /// <summary>What a person asked for. Nobody else finds it here.</summary>
    public static IQueryable<WorkOrder> RequestsOf(this ProteoDbContext context, Guid userId) =>
        context.WorkOrders.Where(row => row.IsRequest && row.CreatedBy == userId);

    public static async Task<WorkOrder> FindRequestOfAsync(
        this ProteoDbContext context, Guid userId, Guid id, CancellationToken cancellationToken) =>
        await context.RequestsOf(userId).SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
        ?? throw new RejectedException(RejectionKind.NotFound, "not_found");

    /// <summary>Finds a request that still takes photos.</summary>
    public static async Task<WorkOrder> FindForPhotoAsync(
        this ProteoDbContext context, Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var request = await context.RequestsOf(userId).AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
        return WorkOrderRules.Allows(request.Status, WorkOrderAction.AddRequestPhoto)
            ? request
            : throw WorkOrderRefusals.WrongStatus();
    }

    /// <summary>The files that this person has sent for an answer, and that belong to no request yet.</summary>
    public static IQueryable<StoredFile> UnusedAnswerFilesOf(this ProteoDbContext context, Guid userId) =>
        context.Files.Where(row => row.Purpose == FilePurpose.Answer && row.CreatedBy == userId);

    /// <summary>Holds a record until the transaction ends, so that its state and its photos stay as they are read.</summary>
    public static Task LockWorkOrderAsync(this ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.work_orders WHERE id = {id} FOR UPDATE", cancellationToken);
}
