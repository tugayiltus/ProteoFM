using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Costs;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Integrations;

/// <param name="Id">The line. The ledger knows it by the same key.</param>
/// <param name="CostId">The line of cost behind it.</param>
/// <param name="SourceSystem">The outside system that keeps the ledger.</param>
/// <param name="BookedOn">The day of the cost at its site.</param>
/// <param name="Quantity">Below zero for a return and for a correction.</param>
/// <param name="PartName">The part, for material only.</param>
/// <param name="CostCentre">The code of the department that pays.</param>
/// <param name="AcceptanceNumber">The number that the ledger gave the line.</param>
/// <param name="CorrectsId">The line that this one takes back.</param>
/// <param name="CorrectsNumber">The number of that line in the ledger.</param>
/// <param name="NextTryAt">When the worker tries again. Empty for a failed line that waits for a person.</param>
/// <param name="AnsweredAt">When the ledger answered last.</param>
/// <param name="Version">Has to come back with a repetition.</param>
public sealed record LedgerItem(
    Guid Id, Guid CostId, Guid WorkOrderId, string WorkOrderNumber, Guid FacilityId, string SourceSystem,
    LedgerLineKind Kind, DateOnly BookedOn, decimal Quantity, LedgerUnit Unit, decimal Amount, string Currency,
    string? PartName, string? CostCentre, LedgerState State, LedgerProblem? Problem, string? AcceptanceNumber,
    Guid? CorrectsId, string? CorrectsNumber, int Attempts, DateTimeOffset? NextTryAt, DateTimeOffset CreatedAt,
    DateTimeOffset? AnsweredAt, int Version);

/// <param name="ConnectorId">An open connection with the scope <c>BookCosts</c> at the site of the work.</param>
/// <param name="WorkOrderNumber">For example <c>2026-00012</c>.</param>
public sealed record LedgerRequest(
    [property: JsonRequired] Guid ConnectorId, [property: JsonRequired] string WorkOrderNumber);

/// <param name="Items">All lines of the work that are on their way or in the ledger and that the person may see.</param>
/// <param name="Added">How many of them are new. Lines that were sent before are not sent again.</param>
/// <param name="OtherCosts">Lines of the kind <c>Other</c>. The ledger gets material, labour and outside services only.</param>
/// <param name="IsWithoutLabour">Labour was not sent, because the person may not read its rate.</param>
public sealed record LedgerSending(IReadOnlyList<LedgerItem> Items, int Added, int OtherCosts, bool IsWithoutLabour);

/// <param name="Version">The version that the person saw.</param>
public sealed record LedgerRepetition([property: JsonRequired] int Version);

/// <param name="FacilityIds">The sites where the connection takes costs and where the person manages them.</param>
public sealed record LedgerConnection(Guid Id, string Name, string SourceSystem, IReadOnlyList<Guid> FacilityIds);

/// <param name="IsReady">False when the operator has set no ledger, so nothing can be sent.</param>
public sealed record LedgerConnections(bool IsReady, IReadOnlyList<LedgerConnection> Items);

public sealed record LedgerFilter(Guid? WorkOrderId = null, LedgerState? State = null, Guid? FacilityId = null);

/// <summary>
/// Sends the cost of a work order to the ledger of an outside system, and shows what became of each line. The ledger itself
/// stays outside. Everything starts at <see cref="CostReader"/>, so nobody sends or reads an amount that they may not see.
/// </summary>
public sealed class LedgerService(
    ProteoDbContext context, OrganizationAccess access, CostReader costs, WorkOrderReader workOrders, ILedgerAdapter adapter,
    IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    private static readonly string Scope = IntegrationScope.BookCosts.ToString();

    public Task<Page<LedgerItem>> ListAsync(
        ActiveSession active, LedgerFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var shown = costs.Find(
                grants, active.UserId, new CostFilter(filter.FacilityId, WorkOrderId: filter.WorkOrderId)).Shown;
            var rows = LinesOf(shown).Where(row => filter.State == null || row.State == filter.State);
            return new Page<LedgerItem>(
                await DescribeAsync(
                    rows.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id).Skip(page.Offset)
                        .Take(page.Size), token),
                await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>The connections that a person who manages costs can choose from.</summary>
    public Task<LedgerConnections> ListConnectionsAsync(ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageCosts, async (scope, token) =>
        {
            var now = clock.GetUtcNow();
            var rows = await context.Connectors.AsNoTracking()
                .Where(row => row.RevokedAt == null && row.ValidUntil > now && row.Scopes.Contains(Scope))
                .OrderBy(row => row.Name).ThenBy(row => row.Id).ToListAsync(token);
            return new LedgerConnections(
                adapter.IsReady,
                [
                    .. rows.Select(row => new LedgerConnection(
                        row.Id, row.Name, row.SourceSystem, [.. row.FacilityIds.Where(scope.Includes)]))
                        .Where(row => row.FacilityIds.Count > 0),
                ]);
        }, cancellationToken);

    /// <summary>Sends every line of the work that was not sent before.</summary>
    public Task<LedgerSending> SendAsync(
        ActiveSession active, LedgerRequest input, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(input);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageCosts, token);
            var grants = await context.ReadGrantsAsync(active.UserId, token);
            var (year, sequence) = WorkOrderReader.ReadNumber(input.WorkOrderNumber ?? string.Empty);
            var work = await workOrders.VisibleOrNone(grants, active.UserId).AsNoTracking().SingleOrDefaultAsync(
                row => row.Year == year && row.Sequence == sequence && row.SampleSetId == null, token)
                ?? throw FieldChecks.NotSupported("workOrderNumber");
            scope.Require(work.FacilityId);
            var connector = await context.Connectors.AsNoTracking().SingleOrDefaultAsync(
                row => row.Id == input.ConnectorId && row.Scopes.Contains(Scope)
                    && row.FacilityIds.Contains(work.FacilityId), token)
                ?? throw FieldChecks.NotSupported("connectorId");
            connector.RequireOpen(clock.GetUtcNow());
            RequireLedger();

            var all = context.CostEntries.Where(row => row.WorkOrderId == work.Id);
            if (await LinesOf(all).AnyAsync(
                row => context.Connectors.Any(
                    other => other.Id == row.ConnectorId && other.SourceSystem != connector.SourceSystem), token))
            {
                // A correction has to reach the ledger that has the first line.
                throw new RejectedException(RejectionKind.Conflict, "ledger.other_ledger");
            }

            var lines = costs.Find(grants, active.UserId, new CostFilter(WorkOrderId: work.Id));
            var entries = await lines.Shown.AsNoTracking().OrderBy(row => row.CreatedAt).ThenBy(row => row.Id)
                .ToListAsync(token);
            var added = await AddAsync(entries, connector.Id, active, token);
            if (added > 0)
            {
                events.Audit(
                    "ledger.sent", WorkOrder.Subject, work.Id, active.UserId, new { ConnectorId = connector.Id, Lines = added });
            }

            idempotency.Complete(key, $"{collection}?workOrderId={work.Id}");
            await context.SaveOrRejectAsync("version.conflict", token);
            return new LedgerSending(
                await DescribeAsync(LinesOf(lines.Shown).OrderBy(row => row.CreatedAt).ThenBy(row => row.Id), token), added,
                entries.Count(row => row.Kind == CostKind.Other), await lines.LeftOut.AnyAsync(token));
        }, cancellationToken);
    }

    /// <summary>Sends one line again that the ledger refused or did not answer. The other lines of the work stay as they are.</summary>
    public Task<LedgerItem> RepeatAsync(
        ActiveSession active, Guid id, int version, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var scope = await access.LockAsync(active, Permission.ManageCosts, token);
            var grants = await context.ReadGrantsAsync(active.UserId, token);
            var line = await LinesOf(costs.Visible(grants, active.UserId).Shown)
                .SingleOrDefaultAsync(row => row.Id == id, token) ?? throw CostRefusals.NotFound();
            scope.Require(line.FacilityId);
            if (line.Version != version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            if (line.State is not (LedgerState.Refused or LedgerState.Failed))
            {
                throw new RejectedException(RejectionKind.Conflict, "ledger.not_failed");
            }

            RequireLedger();
            line.ConnectorId = await FindSuccessorAsync(line, token);
            line.SentBy = active.UserId;
            if (line.State == LedgerState.Refused)
            {
                // The ledger said that it has nothing, so the line may change. Without an answer it goes out as it was.
                line.CostCentre = await context.CostEntries.Where(row => row.Id == line.CostEntryId)
                    .Join(context.Departments, row => row.DepartmentId, row => (Guid?)row.Id, (_, department) => department.Code)
                    .SingleOrDefaultAsync(token);
            }

            LedgerDelivery.Repeat(events, line);
            events.Audit("ledger.repeated", LedgerLine.Subject, id, active.UserId);
            idempotency.Complete(key, $"{collection}?workOrderId="
                + await context.CostEntries.Where(row => row.Id == line.CostEntryId).Select(row => row.WorkOrderId)
                    .SingleAsync(token));
            await context.SaveOrRejectAsync("version.conflict", token);
            return (await DescribeAsync(context.LedgerLines.Where(row => row.Id == id), token))[0];
        }, cancellationToken);
    }

    private void RequireLedger()
    {
        if (!adapter.IsReady)
        {
            throw new RejectedException(RejectionKind.Conflict, "ledger.no_adapter");
        }
    }

    private IQueryable<LedgerLine> LinesOf(IQueryable<CostEntry> entries) =>
        context.LedgerLines.Where(row => entries.Any(cost => cost.Id == row.CostEntryId));

    /// <summary>The open connection of the system that got the line the first time.</summary>
    private async Task<Guid> FindSuccessorAsync(LedgerLine line, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return await context.Connectors
            .Where(row => row.RevokedAt == null && row.ValidUntil > now && row.Scopes.Contains(Scope)
                && row.FacilityIds.Contains(line.FacilityId)
                && context.Connectors.Any(last => last.Id == line.ConnectorId && last.SourceSystem == row.SourceSystem))
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync(cancellationToken)
            ?? throw new RejectedException(RejectionKind.Conflict, "ledger.no_connection");
    }

    /// <returns>The number of new lines.</returns>
    private async Task<int> AddAsync(
        List<CostEntry> entries, Guid connectorId, ActiveSession active, CancellationToken cancellationToken)
    {
        var ids = entries.ConvertAll(row => row.Id);
        var sent = await context.LedgerLines.AsNoTracking().Where(row => ids.Contains(row.CostEntryId))
            .ToDictionaryAsync(row => row.CostEntryId, cancellationToken);
        var takenBack = entries.Select(row => row.ReversesId).OfType<Guid>().ToHashSet();
        var partIds = entries.Select(row => row.PartId).OfType<Guid>().Distinct().ToList();
        var units = await context.Parts.Where(row => partIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Unit, cancellationToken);
        var departmentIds = entries.Select(row => row.DepartmentId).OfType<Guid>().Distinct().ToList();
        var codes = await context.Departments.Where(row => departmentIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Code, cancellationToken);
        var added = 0;
        foreach (var entry in entries.Where(row => row.Kind != CostKind.Other && !sent.ContainsKey(row.Id)))
        {
            var first = entry.ReversesId is { } reversed ? sent.GetValueOrDefault(reversed) : null;
            if (first is null && (entry.ReversesId is not null || takenBack.Contains(entry.Id)))
            {
                // It was taken back before the ledger heard of it, so the ledger needs neither of the two.
                continue;
            }

            var (quantity, unit) = first is null ? MeasureOf(entry, units) : (-first.Quantity, first.Unit);
            var line = new LedgerLine
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = entry.FacilityId,
                CostEntryId = entry.Id,
                ConnectorId = connectorId,
                CorrectsId = first?.Id,
                Quantity = quantity,
                Unit = unit,
                CostCentre = first is null
                    ? entry.DepartmentId is { } departmentId ? codes[departmentId] : null
                    : first.CostCentre,
                SentBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(line);
            LedgerDelivery.Request(events, line);
            added++;
        }

        return added;
    }

    private static (decimal Quantity, LedgerUnit Unit) MeasureOf(CostEntry entry, Dictionary<Guid, PartUnit> units) =>
        entry switch
        {
            { PartId: { } partId, Quantity: { } quantity } => (quantity, UnitOf(units[partId])),
            { Minutes: { } minutes } => (minutes, LedgerUnit.Minute),
            _ => (1, LedgerUnit.Service),
        };

    /// <summary>Both lists use the same names for the units of a part.</summary>
    public static LedgerUnit UnitOf(PartUnit unit) => Enum.Parse<LedgerUnit>(unit.ToString());

    private async Task<List<LedgerItem>> DescribeAsync(IQueryable<LedgerLine> rows, CancellationToken cancellationToken)
    {
        var found = await rows.AsNoTracking().Select(row => new
        {
            Line = row,
            Cost = context.CostEntries.Single(cost => cost.Id == row.CostEntryId),
            SourceSystem = context.Connectors.Where(connector => connector.Id == row.ConnectorId)
                .Select(connector => connector.SourceSystem).Single(),
            FirstNumber = context.LedgerLines.Where(first => first.Id == row.CorrectsId)
                .Select(first => first.AcceptanceNumber).FirstOrDefault(),
        }).ToListAsync(cancellationToken);
        var workIds = found.Select(row => row.Cost.WorkOrderId).OfType<Guid>().Distinct().ToList();
        var numbers = await context.WorkOrders.AsNoTracking().Where(row => workIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Number, cancellationToken);
        var partIds = found.Select(row => row.Cost.PartId).OfType<Guid>().Distinct().ToList();
        var parts = await context.Parts.Where(row => partIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, row => row.Name, cancellationToken);
        return found.ConvertAll(row =>
        {
            var (line, cost) = (row.Line, row.Cost);
            var workId = cost.WorkOrderId!.Value;
            return new LedgerItem(
                line.Id, cost.Id, workId, numbers[workId], line.FacilityId, row.SourceSystem, LedgerDelivery.KindOf(cost),
                cost.CostOn, line.Quantity, line.Unit, cost.Amount, cost.Currency,
                cost.PartId is { } partId ? parts[partId] : null, line.CostCentre, line.State, line.Problem,
                line.AcceptanceNumber, line.CorrectsId, row.FirstNumber, line.Attempts, line.NextTryAt, line.CreatedAt,
                line.AnsweredAt, line.Version);
        });
    }
}
