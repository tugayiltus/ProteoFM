using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.FieldService;

/// <param name="Work">The filters of the work. The search also finds the caller and the number of the document.</param>
/// <param name="CallerDepartmentId">The department that asked, not the one that does the work.</param>
public sealed record CallFilter(WorkOrderFilter Work, CallSource? Source = null, Guid? CallerDepartmentId = null);

/// <param name="Source">A telephone call and a request of another department are never the same.</param>
/// <param name="OpenedByName">Who took the call or sent the request. Null for a guest and when the person is not a member any more.</param>
/// <param name="CallerName">Empty for a request from the portal.</param>
/// <param name="HasPhone">The number itself stands only in the opened call.</param>
/// <param name="LateMinutes">How long after its target the work ended or still waits. Null when it is not late.</param>
public sealed record ServiceCallItem(
    WorkOrderItem Work, WorkTypeReference WorkType, CallSource Source, string? OpenedByName, string? CallerName,
    string? CallerDepartment, string? DocumentNumber, bool HasPhone, int? LateMinutes);

/// <summary>
/// The list of the call centre: every call and every request of the sites that the person plans. The export reads the
/// same query (ADR-0056).
/// </summary>
public sealed class CallList(
    ProteoDbContext context, OrganizationAccess access, WorkOrderReader reader, TimeProvider clock)
{
    public Task<Page<ServiceCallItem>> ListAsync(
        ActiveSession active, CallFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var rows = await QueryAsync(grants, active.UserId, filter, token);
            return new Page<ServiceCallItem>(
                await ReadAsync(rows, page.Offset, page.Size, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    internal async Task<IQueryable<WorkOrder>> QueryAsync(
        IReadOnlyCollection<AccessGrant> grants, Guid userId, CallFilter filter, CancellationToken cancellationToken)
    {
        var scope = AccessRules.ScopeOf(grants, Permission.ManageWorkOrders)
            ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        var rows = await reader.QueryAsync(grants, userId, filter.Work with { Search = null }, cancellationToken);
        if (scope.FacilityIds is { } sites)
        {
            rows = rows.Where(row => sites.Contains(row.FacilityId));
        }

        rows = rows.Where(row => row.IsRequest || context.ServiceCalls.Any(call => call.WorkOrderId == row.Id));
        rows = OfSource(rows, filter.Source);
        if (filter.CallerDepartmentId is { } departmentId)
        {
            rows = rows.Where(row => context.ServiceCalls.Any(
                call => call.WorkOrderId == row.Id && call.DepartmentId == departmentId));
        }

        if (string.IsNullOrWhiteSpace(filter.Work.Search))
        {
            return rows;
        }

        var pattern = SearchPattern.Containing(filter.Work.Search);
        var byWork = WorkOrderReader.Search(rows, filter.Work.Search).Select(row => row.Id);
        return rows.Where(row => byWork.Contains(row.Id) || context.ServiceCalls.Any(call => call.WorkOrderId == row.Id
            && (EF.Functions.ILike(
                    call.CallerName.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape)
                || EF.Functions.ILike(
                    call.DocumentNumber!.Replace(SearchPattern.DotlessI, "i"), pattern, SearchPattern.Escape))));
    }

    /// <summary>One part of the rows, the newest first.</summary>
    internal async Task<IReadOnlyList<ServiceCallItem>> ReadAsync(
        IQueryable<WorkOrder> rows, int offset, int count, CancellationToken cancellationToken)
    {
        var found = await rows.OrderByDescending(row => row.Year).ThenByDescending(row => row.Sequence)
            .Skip(offset).Take(count).ToListAsync(cancellationToken);
        var ids = found.ConvertAll(row => row.Id);
        var items = (await reader.ToItemsAsync(found, cancellationToken)).ToDictionary(row => row.Id);
        // The number is not read here at all, so that it cannot get into a list or a file by mistake.
        var calls = await context.ServiceCalls.Where(row => ids.Contains(row.WorkOrderId))
            .Select(row => new
            {
                row.WorkOrderId,
                row.Channel,
                row.CallerName,
                row.DocumentNumber,
                HasPhone = row.CallerPhone != null,
                Department = context.Departments.Where(department => department.Id == row.DepartmentId)
                    .Select(department => department.Name).FirstOrDefault(),
            })
            .ToDictionaryAsync(row => row.WorkOrderId, cancellationToken);
        var typeIds = found.Select(row => row.WorkTypeId).Distinct().ToList();
        var types = await context.WorkTypes.Where(row => typeIds.Contains(row.Id))
            .Select(row => new WorkTypeReference(row.Id, row.Key, row.Name))
            .ToDictionaryAsync(row => row.Id, cancellationToken);
        var userIds = found.Select(row => row.CreatedBy).Distinct().ToList();
        var names = await context.MemberProfiles.Where(row => userIds.Contains(row.UserId))
            .ToDictionaryAsync(row => row.UserId, row => row.DisplayName, cancellationToken);
        var periods = (await context.SlaPeriods.AsNoTracking().Where(row => ids.Contains(row.WorkOrderId))
            .Select(row => new { row.WorkOrderId, row.StartedAt, row.Id, row.PausedAt, row.EndedAt })
            .ToListAsync(cancellationToken)).ToLookup(row => row.WorkOrderId);
        var now = clock.GetUtcNow();
        return [.. found.Select(row =>
        {
            var call = calls.GetValueOrDefault(row.Id);
            var period = periods[row.Id].OrderByDescending(item => item.StartedAt).ThenByDescending(item => item.Id)
                .FirstOrDefault();
            // A date of the planner goes on while the clock of the policy stands still.
            var until = row.ClosedAt ?? period?.EndedAt ?? (row.DueAt is null ? period?.PausedAt : null)
                ?? (HasEnded(row.Status) ? null : now);
            return new ServiceCallItem(
                items[row.Id], types[row.WorkTypeId], ServiceCallService.SourceOf(call?.Channel),
                names.GetValueOrDefault(row.CreatedBy), call?.CallerName, call?.Department, call?.DocumentNumber,
                call?.HasPhone ?? false, LateBetween(items[row.Id].DueAt, until));
        })];
    }

    private static bool HasEnded(WorkOrderStatus status) =>
        status is WorkOrderStatus.Closed or WorkOrderStatus.Cancelled or WorkOrderStatus.Rejected;

    private static int? LateBetween(DateTimeOffset? dueAt, DateTimeOffset? until) =>
        dueAt is { } due && until > due ? WorkTimer.MinutesBetween(due, until.Value) : null;

    private IQueryable<WorkOrder> OfSource(IQueryable<WorkOrder> rows, CallSource? source)
    {
        CallChannel? channel = source switch
        {
            null or CallSource.Portal => null,
            CallSource.Phone => CallChannel.Phone,
            CallSource.Email => CallChannel.Email,
            CallSource.InPerson => CallChannel.InPerson,
            CallSource.Department => CallChannel.Department,
            _ => throw new ArgumentOutOfRangeException(nameof(source), source, null),
        };
        if (channel is { } known)
        {
            return rows.Where(row => context.ServiceCalls.Any(
                call => call.WorkOrderId == row.Id && call.Channel == known));
        }

        return source is null
            ? rows
            : rows.Where(row => !context.ServiceCalls.Any(call => call.WorkOrderId == row.Id));
    }
}
