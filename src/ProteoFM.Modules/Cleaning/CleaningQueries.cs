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
    public static Task<Guid?> CleaningProgramOfAsync(
        this ProteoDbContext context, Guid? inspectionId, CancellationToken cancellationToken) => (
        from inspection in context.Inspections
        where inspection.Id == inspectionId
        join checkpoint in context.InspectionRoundCheckpoints on inspection.RoundCheckpointId equals checkpoint.Id
        join round in context.InspectionRounds on checkpoint.RoundId equals round.Id
        where context.CleaningRounds.Any(cleaning => cleaning.RoundId == round.Id)
        select (Guid?)round.ProgramId).SingleOrDefaultAsync(cancellationToken);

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

    /// <summary>
    /// The latest follow-up work of the place of a finding, also when it has ended, while the matter goes on. The matter is over
    /// when every finding that was reported there until the last report of that follow-up is closed.
    /// </summary>
    /// <returns>Null for a finding outside cleaning, for a first one, and for one that begins a new matter.</returns>
    public static async Task<Guid?> FindEarlierWorkAsync(
        this ProteoDbContext context, Finding finding, CancellationToken cancellationToken)
    {
        if (await context.CleaningProgramOfAsync(finding.InspectionId, cancellationToken) is not { } programId)
        {
            return null;
        }

        var latest = await context.CleaningFollowUps.AsNoTracking()
            .Where(row => row.ProgramId == programId && row.LocationId == finding.LocationId)
            .OrderByDescending(row => row.OpenedAt).ThenByDescending(row => row.Id).FirstOrDefaultAsync(cancellationToken);
        if (latest is null)
        {
            return null;
        }

        var goesOn = await (
            from earlier in context.Findings
            where earlier.LocationId == finding.LocationId && earlier.State != FindingState.Closed
            join inspection in context.Inspections on earlier.InspectionId equals inspection.Id
            where inspection.HandedInAt <= latest.ReportedAt
            join checkpoint in context.InspectionRoundCheckpoints on inspection.RoundCheckpointId equals checkpoint.Id
            join round in context.InspectionRounds on checkpoint.RoundId equals round.Id
            where round.ProgramId == programId
            select earlier.Id).AnyAsync(cancellationToken);
        return goesOn ? latest.WorkOrderId : null;
    }
}
