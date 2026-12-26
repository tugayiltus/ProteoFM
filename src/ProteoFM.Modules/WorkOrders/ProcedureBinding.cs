using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.WorkOrders;

/// <param name="ProcedureId">A procedure that is not archived and has a published version.</param>
/// <param name="Number">One of its versions. Without it the newest one is taken.</param>
public sealed record ProcedureChoice([property: JsonRequired] Guid ProcedureId, int? Number = null);

/// <summary>Gives work another procedure. Without one the work asks no questions any more.</summary>
/// <param name="Version">The version the change is based on.</param>
public sealed record ProcedureBindingChange([property: JsonRequired] int Version, ProcedureChoice? Procedure = null);

/// <summary>The version of a procedure that work follows. It stays the same when a newer one is published.</summary>
/// <param name="Title">The title at the moment of publishing.</param>
public sealed record BoundProcedure(Guid ProcedureId, int Number, string Title);

/// <summary>Decides which version of a procedure work gets, and shows it to the people who see the work.</summary>
public sealed class ProcedureBinding(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader reader, WorkOrderService workOrders,
    ProcedureVersions versions, EventRecorder events)
{
    /// <summary>The questions of a piece of work. Whoever sees the work reads them, and nobody needs the library for it.</summary>
    public Task<PublishedProcedureDetail> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var work = await reader.FindAsync(grants, active.UserId, id, token);
            var row = await context.PublishedProcedures.AsNoTracking()
                .SingleOrDefaultAsync(version => version.Id == work.ProcedureVersionId, token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            return new PublishedProcedureDetail(
                row.Number, row.Title, row.Description, row.PublishedAt, ProcedureJson.Read(row.Definition));
        }, cancellationToken);
    }

    /// <summary>Binds a procedure by hand, or takes it away, before somebody has started the work.</summary>
    public Task<WorkOrderDetails> ChangeAsync(
        ActiveSession active, Guid id, ProcedureBindingChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        return workOrders.ChangeAsync(
            active, id, change.Version, WorkOrderAction.BindProcedure, key, location, async (row, token) =>
        {
            row.RequireNotBegun();
            row.ProcedureVersionId = change.Procedure is { } choice ? await versions.ChooseAsync(choice, token) : null;
            events.Audit("work_order.procedure_changed", WorkOrder.Subject, id, active.UserId);
        }, cancellationToken);
    }
}
