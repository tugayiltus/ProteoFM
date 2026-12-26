using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.Inspections;

internal static class InspectionQueries
{
    /// <summary>
    /// Holds an open inspection until the transaction ends, so that its answers, its evidence and its state stay as they are.
    /// Whoever needs its work too takes the work first.
    /// </summary>
    public static Task LockInspectionAsync(this ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.inspections WHERE id = {id} FOR UPDATE", cancellationToken);

    /// <summary>Holds a program, so that its periods and its checkpoints stay as they are.</summary>
    public static Task LockProgramAsync(this ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.inspection_programs WHERE id = {id} FOR UPDATE", cancellationToken);

    /// <summary>
    /// Holds a round that is not finished, so that nobody else opens or settles one of its checkpoints. Comes before the lock
    /// of an inspection.
    /// </summary>
    public static Task LockRoundAsync(this ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM org.inspection_rounds WHERE id = {id} FOR UPDATE", cancellationToken);

    /// <summary>The memberships of a person in the current organization.</summary>
    public static IQueryable<Guid> MembershipsOf(this ProteoDbContext context, Guid userId) =>
        context.Memberships.Where(member => member.UserId == userId).Select(member => member.Id);

    /// <summary>The published version of each procedure that has the highest number.</summary>
    public static IQueryable<PublishedProcedure> NewestVersions(
        this ProteoDbContext context, IReadOnlyCollection<Guid> procedureIds) =>
        context.PublishedProcedures.Where(version => procedureIds.Contains(version.ProcedureId)
            && !context.PublishedProcedures.Any(
                later => later.ProcedureId == version.ProcedureId && later.Number > version.Number));

    public static Task<List<InspectionProgramCheckpoint>> ReadCheckpointsAsync(
        this ProteoDbContext context, Guid programId, CancellationToken cancellationToken) =>
        context.InspectionProgramCheckpoints.AsNoTracking().Where(row => row.ProgramId == programId)
            .OrderBy(row => row.Position).ToListAsync(cancellationToken);

    /// <summary>The inspections of all rounds of a program.</summary>
    public static IQueryable<Inspection> InspectionsOfProgram(this ProteoDbContext context, Guid programId) =>
        context.Inspections.Where(row => context.InspectionRoundCheckpoints.Any(checkpoint =>
            checkpoint.Id == row.RoundCheckpointId && context.InspectionRounds.Any(
                round => round.Id == checkpoint.RoundId && round.ProgramId == programId)));
}
