using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Identity.Phones;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.WorkPermits;

namespace ProteoFM.Modules.FieldService;

/// <summary>Where a piece of work came from.</summary>
public enum CallSource
{
    Phone,
    Email,
    InPerson,

    /// <summary>Another department asked for it.</summary>
    Department,

    /// <summary>Somebody sent it through the portal.</summary>
    Portal,
}

/// <param name="Work">The work that the call leads to. Its site decides who sees the call.</param>
/// <param name="CallerPhone">Read only by the planners of the site.</param>
/// <param name="DepartmentId">Which department asks. Required when the call comes from another department.</param>
/// <param name="PlaceNote">Where the fault is, in the words of the caller.</param>
/// <param name="Point">The same as a point, when it is known.</param>
public sealed record NewServiceCall(
    NewWorkOrder Work, [property: JsonRequired] CallChannel Channel, string CallerName, string? CallerPhone,
    Guid? DepartmentId, string? DocumentNumber, string? PlaceNote, MapPoint? Point);

/// <param name="CallerPhone">Null for people who may not read it, and when there is none.</param>
/// <param name="HasPhone">True when there is a number, also when this person may not read it.</param>
public sealed record CallRecord(
    CallChannel Channel, string CallerName, string? CallerPhone, bool HasPhone, NamedReference? Department,
    string? DocumentNumber, string? PlaceNote, MapPoint? Point);

/// <param name="Call">Empty for a request from the portal.</param>
/// <param name="CanHold">True when this person may put it on hold as a dispatcher.</param>
/// <param name="CanContinue">True when this person may let it go on.</param>
public sealed record ServiceCallDetails(
    WorkOrderDetails Work, CallSource Source, CallRecord? Call, bool CanHold, bool CanContinue);

/// <param name="Reason">Why somebody else gets the work. It stands in the comments.</param>
public sealed record CallReassignment(
    [property: JsonRequired] int Version, Guid? AssigneeId, Guid? TeamId, Guid? DepartmentId, string Reason);

/// <summary>Takes calls and lets the call centre act on them (ADR-0056).</summary>
public sealed class ServiceCallService(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader reader, WorkOrderService workOrders,
    AssignmentService assignments, WorkTimer timer, PermitGate permits, EventRecorder events,
    TimeProvider clock)
{
    /// <summary>Stores the call and its work order together.</summary>
    public async Task<ServiceCallDetails> TakeAsync(
        ActiveSession active, NewServiceCall request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var phone = Check(request);
        var created = await workOrders.CreateAsync(active, request.Work, key, collection, async (work, token) =>
        {
            if (request.DepartmentId is { } departmentId && !await context.Departments.AnyAsync(
                row => row.Id == departmentId && row.IsActive, token))
            {
                throw WorkOrderRefusals.WrongTarget("departmentId");
            }

            context.Add(new ServiceCall
            {
                Id = Guid.CreateVersion7(),
                TenantId = work.TenantId,
                WorkOrderId = work.Id,
                Channel = request.Channel,
                CallerName = request.CallerName.Trim(),
                CallerPhone = phone,
                DepartmentId = request.DepartmentId,
                DocumentNumber = Trimmed(request.DocumentNumber),
                PlaceNote = Trimmed(request.PlaceNote),
                Latitude = request.Point?.Latitude,
                Longitude = request.Point?.Longitude,
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            });
            events.Audit(
                "work_order.call_taken", WorkOrder.Subject, work.Id, active.UserId, new { request.Channel });
        }, cancellationToken);
        return await ReadAsync(active, created.Id, cancellationToken);
    }

    /// <summary>The call of a work order, or the request from the portal. Whoever sees the work sees it.</summary>
    public Task<ServiceCallDetails> ReadAsync(
        ActiveSession active, Guid workOrderId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var work = await reader.FindAsync(grants, active.UserId, workOrderId, token);
            var call = await context.ServiceCalls.AsNoTracking()
                .SingleOrDefaultAsync(row => row.WorkOrderId == work.Id, token);
            if (call is null && !work.IsRequest)
            {
                throw NotFound();
            }

            var plans = AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, work.FacilityId);
            var department = await context.Departments.Where(row => call != null && row.Id == call.DepartmentId)
                .Select(row => new NamedReference(row.Id, row.Name)).SingleOrDefaultAsync(token);
            return new ServiceCallDetails(
                await reader.DescribeAsync(work, grants, active.UserId, token), SourceOf(call?.Channel),
                call is null
                    ? null
                    : new CallRecord(
                        call.Channel, call.CallerName, plans ? call.CallerPhone : null, call.CallerPhone is not null,
                        department, call.DocumentNumber, call.PlaceNote, MapPoint.From(call.Latitude, call.Longitude)),
                plans && WorkOrderRules.Allows(work.Status, WorkOrderAction.Hold),
                plans && work.Status is WorkOrderStatus.OnHold);
        }, cancellationToken);
    }

    /// <summary>Gives the work to somebody else. The reason is kept as a comment.</summary>
    public async Task<ServiceCallDetails> ReassignAsync(
        ActiveSession active, Guid workOrderId, CallReassignment change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", change.Reason, Lengths.Comment);
        RejectedException.ThrowIfAny(errors);
        await assignments.AssignAsync(
            active, workOrderId, new(change.Version, change.AssigneeId, change.TeamId, change.DepartmentId), key,
            location, async (work, token) =>
            {
                await RequireCallAsync(work, token);
                context.Add(new WorkOrderComment
                {
                    Id = Guid.CreateVersion7(),
                    TenantId = work.TenantId,
                    WorkOrderId = work.Id,
                    AuthorId = active.UserId,
                    Text = change.Reason.Trim(),
                    MentionedIds = [],
                    CreatedAt = clock.GetUtcNow(),
                });
                events.Audit("work_order.commented", WorkOrder.Subject, work.Id, active.UserId);
            }, cancellationToken);
        return await ReadAsync(active, workOrderId, cancellationToken);
    }

    /// <summary>Puts begun work on hold for the technician. The time that was worked stays.</summary>
    public async Task<ServiceCallDetails> HoldAsync(
        ActiveSession active, Guid workOrderId, WorkOrderHold hold, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(hold);
        ExecutionService.Check(hold);
        await workOrders.ChangeAsync(
            active, workOrderId, hold.Version, WorkOrderAction.Hold, key, location, async (work, token) =>
            {
                await RequireCallAsync(work, token);
                work.Status = WorkOrderStatus.OnHold;
                work.HoldReason = hold.Reason;
                work.HoldNote = Trimmed(hold.Note);
                await timer.StopAsync(work.Id, token);
                events.Audit("work_order.held", WorkOrder.Subject, work.Id, active.UserId, new { hold.Reason });
            }, cancellationToken);
        return await ReadAsync(active, workOrderId, cancellationToken);
    }

    /// <summary>Lets work on hold go on. It starts no timer, because only the technician knows when they work.</summary>
    public async Task<ServiceCallDetails> ContinueAsync(
        ActiveSession active, Guid workOrderId, WorkOrderStep step, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(step);
        await workOrders.ChangeAsync(
            active, workOrderId, step.Version, WorkOrderAction.Resume, key, location, async (work, token) =>
            {
                await RequireCallAsync(work, token);
                if (work.Status is not WorkOrderStatus.OnHold)
                {
                    throw WorkOrderRefusals.WrongStatus();
                }

                await permits.RequireAsync(work, userId: null, token);
                work.Status = WorkOrderStatus.InProgress;
                work.HoldReason = null;
                work.HoldNote = null;
                events.Audit("work_order.resumed", WorkOrder.Subject, work.Id, active.UserId);
            }, cancellationToken);
        return await ReadAsync(active, workOrderId, cancellationToken);
    }

    internal static CallSource SourceOf(CallChannel? channel) => channel switch
    {
        null => CallSource.Portal,
        CallChannel.Phone => CallSource.Phone,
        CallChannel.Email => CallSource.Email,
        CallChannel.InPerson => CallSource.InPerson,
        CallChannel.Department => CallSource.Department,
        _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, null),
    };

    /// <returns>The number in international form.</returns>
    private static string? Check(NewServiceCall request)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("callerName", request.CallerName, Lengths.Name);
        errors.CheckOptionalText("documentNumber", request.DocumentNumber, Lengths.Code);
        errors.CheckOptionalText("placeNote", request.PlaceNote, Lengths.Reason);
        var phone = PhoneNumbers.Normalize(request.CallerPhone);
        if (phone is null && !string.IsNullOrWhiteSpace(request.CallerPhone))
        {
            errors["callerPhone"] = [PhoneNumbers.NoNumber];
        }

        if (request.Channel is CallChannel.Department && request.DepartmentId is null)
        {
            errors["departmentId"] = ["required"];
        }

        if (request.Point is { IsOnEarth: false })
        {
            errors["point"] = ["service_call.wrong_point"];
        }

        RejectedException.ThrowIfAny(errors);
        return phone;
    }

    private static string? Trimmed(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static RejectedException NotFound() => new(RejectionKind.NotFound, "not_found");

    /// <summary>Only calls and requests stand in the list of the call centre.</summary>
    private async Task RequireCallAsync(WorkOrder work, CancellationToken cancellationToken)
    {
        if (!work.IsRequest && !await context.ServiceCalls.AnyAsync(
            row => row.WorkOrderId == work.Id, cancellationToken))
        {
            throw NotFound();
        }
    }
}
