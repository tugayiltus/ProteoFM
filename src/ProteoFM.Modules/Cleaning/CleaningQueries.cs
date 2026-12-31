using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Cleaning;

internal static class CleaningQueries
{
    /// <summary>
    /// Waits for others who check the round. The round underneath is finished then, and nobody can lock it any more.
    /// </summary>
    public static Task LockCleaningRoundAsync(this ProteoDbContext context, Guid roundId, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.cleaning_rounds WHERE round_id = {roundId} FOR UPDATE", cancellationToken);

    /// <summary>The program of the cleaning round to which an inspection belongs, or null for every other inspection.</summary>
    public static async Task<Guid?> CleaningProgramOfAsync(
        this ProteoDbContext context, Guid? inspectionId, CancellationToken cancellationToken)
    {
        // Most findings have no inspection.
        if (inspectionId is null)
        {
            return null;
        }

        return await (
            from inspection in context.Inspections
            where inspection.Id == inspectionId
            join checkpoint in context.InspectionRoundCheckpoints on inspection.RoundCheckpointId equals checkpoint.Id
            join round in context.InspectionRounds on checkpoint.RoundId equals round.Id
            where context.CleaningRounds.Any(cleaning => cleaning.RoundId == round.Id)
            select (Guid?)round.ProgramId).SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>Whether the work of a follow-up still goes on.</summary>
    public static Task<bool> IsWorkOpenAsync(
        this ProteoDbContext context, Guid workOrderId, CancellationToken cancellationToken) =>
        context.WorkOrders.AnyAsync(
            row => row.Id == workOrderId && row.Status != WorkOrderStatus.Closed && row.Status != WorkOrderStatus.Rejected
                && row.Status != WorkOrderStatus.Cancelled,
            cancellationToken);

    /// <summary>Whether open work follows already from the place of a finding.</summary>
    public static async Task<bool> HasFollowUpAsync(
        this ProteoDbContext context, Finding finding, CancellationToken cancellationToken)
    {
        if (await context.CleaningProgramOfAsync(finding.InspectionId, cancellationToken) is not { } programId)
        {
            return false;
        }

        var workId = await context.CleaningFollowUps
            .Where(row => row.ProgramId == programId && row.LocationId == finding.LocationId && row.ClosedAt == null)
            .Select(row => (Guid?)row.WorkOrderId).SingleOrDefaultAsync(cancellationToken);
        return workId is { } id && await context.IsWorkOpenAsync(id, cancellationToken);
    }

    /// <summary>Holds the program of the cleaning round from which a finding comes. Does nothing for every other finding.</summary>
    public static async Task HoldCleaningProgramAsync(
        this ProteoDbContext context, Guid findingId, CancellationToken cancellationToken)
    {
        var inspectionId = await context.Findings.Where(row => row.Id == findingId).Select(row => row.InspectionId)
            .SingleOrDefaultAsync(cancellationToken);
        if (await context.CleaningProgramOfAsync(inspectionId, cancellationToken) is { } programId)
        {
            await context.LockProgramAsync(programId, cancellationToken);
        }
    }

    /// <summary>
    /// The first work of a matter becomes the origin of the open findings that were reported before there was any. The caller
    /// holds the program. The version stays, so a form that somebody has open can still be saved.
    /// </summary>
    public static async Task ShareFirstWorkAsync(
        this ProteoDbContext context, Finding finding, Guid workOrderId, CancellationToken cancellationToken)
    {
        if (await context.CleaningProgramOfAsync(finding.InspectionId, cancellationToken) is not { } programId)
        {
            return;
        }

        var waiting = context.FindingsOf(programId, finding.LocationId).Where(row => row.Id != finding.Id
            && row.State != FindingState.Closed && row.CorrectiveWorkOrderId == null && row.OriginWorkOrderId == null);
        var ids = await waiting.Select(row => row.Id).ToListAsync(cancellationToken);
        await context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.findings WHERE id = ANY ({ids}) ORDER BY id FOR UPDATE", cancellationToken);

        // Read again, because somebody can have closed one before it was held.
        foreach (var row in await waiting.Where(row => ids.Contains(row.Id)).ToListAsync(cancellationToken))
        {
            row.OriginWorkOrderId = workOrderId;
        }
    }

    /// <summary>
    /// The work whose category counts for what is reported now at a place. That is the open follow-up, or what the latest finding
    /// of the place names that is not closed. The caller holds the program.
    /// </summary>
    /// <returns>Null when a new matter begins, and while no work was ever made for this one.</returns>
    public static async Task<Guid?> FindOriginAsync(
        this ProteoDbContext context, Guid programId, Guid locationId, CancellationToken cancellationToken)
    {
        var workId = await context.CleaningFollowUps
            .Where(row => row.ProgramId == programId && row.LocationId == locationId && row.ClosedAt == null)
            .Select(row => (Guid?)row.WorkOrderId).SingleOrDefaultAsync(cancellationToken);
        if (workId is { } id && await context.IsWorkOpenAsync(id, cancellationToken))
        {
            return id;
        }

        return await context.FindingsOf(programId, locationId)
            .Where(row => row.State != FindingState.Closed
                && (row.CorrectiveWorkOrderId != null || row.OriginWorkOrderId != null))
            .OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
            .Select(row => row.CorrectiveWorkOrderId ?? row.OriginWorkOrderId).FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// The first work of the matter. The finding can have been closed while that was made, and be open again now.
    /// </summary>
    public static async Task<Guid?> FindFirstWorkAsync(
        this ProteoDbContext context, Finding finding, CancellationToken cancellationToken) =>
        finding.OriginWorkOrderId is null && finding.LocationId is { } locationId
            && await context.CleaningProgramOfAsync(finding.InspectionId, cancellationToken) is { } programId
            ? await context.FindOriginAsync(programId, locationId, cancellationToken)
            : finding.OriginWorkOrderId;

    /// <summary>What was reported at a place in the rounds of a program.</summary>
    private static IQueryable<Finding> FindingsOf(this ProteoDbContext context, Guid programId, Guid? locationId) =>
        from finding in context.Findings
        where finding.LocationId == locationId
        join inspection in context.Inspections on finding.InspectionId equals inspection.Id
        join checkpoint in context.InspectionRoundCheckpoints on inspection.RoundCheckpointId equals checkpoint.Id
        join round in context.InspectionRounds on checkpoint.RoundId equals round.Id
        where round.ProgramId == programId
        select finding;
}
