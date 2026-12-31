using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Security;

/// <summary>Keeps the patrol routes, through the service that keeps every program of rounds.</summary>
public sealed class PatrolProgramService(
    ProteoDbContext context, OrganizationAccess access, InspectionProgramService programs, InspectionProgramReader reader)
{
    public Task<Page<PatrolProgramItem>> ListAsync(
        ActiveSession active, Guid? facilityId, PageRequest page, CancellationToken cancellationToken) =>
        reader.ListAsync(
            active, facilityId, rows => rows.Where(row => context.PatrolPrograms.Any(one => one.ProgramId == row.Id)),
            ToItemsAsync, page, cancellationToken);

    public Task<PatrolProgramDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(
            active,
            async (grants, token) => await DescribeAsync(
                grants,
                await reader.DescribeAsync(await reader.FindAsync(grants, active.UserId, id, token), grants, token), token),
            cancellationToken);
    }

    public Task<PatrolProgramDetails> CreateAsync(
        ActiveSession active, NewPatrolProgram request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return programs.CreateAsync(
            active, new NewInspectionProgram(request.FacilityId, request.Terms), new ProgramExtras(Patrol: request.Patrol), key,
            collection, DescribeAsync, cancellationToken);
    }

    public Task<PatrolProgramDetails> ChangeAsync(
        ActiveSession active, Guid id, PatrolProgramChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        return programs.ChangeAsync(
            active, id, new InspectionProgramChange(change.Version, change.Terms), new ProgramExtras(Patrol: change.Patrol), key,
            location, DescribeAsync, cancellationToken);
    }

    private async Task<PatrolProgramDetails> DescribeAsync(
        IReadOnlyCollection<AccessGrant> grants, InspectionProgramDetails program, CancellationToken cancellationToken)
    {
        var row = await context.PatrolPrograms.AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.ProgramId == program.Id, cancellationToken)
            ?? throw InspectionRefusals.NotFound();
        return new PatrolProgramDetails(program.Id, program, new PatrolTerms(row.Shift));
    }

    private async Task<List<PatrolProgramItem>> ToItemsAsync(
        List<InspectionProgramItem> programs, CancellationToken cancellationToken)
    {
        var ids = programs.ConvertAll(program => program.Id);
        var shifts = await context.PatrolPrograms.Where(row => ids.Contains(row.ProgramId))
            .ToDictionaryAsync(row => row.ProgramId, row => row.Shift, cancellationToken);
        return programs.ConvertAll(program => new PatrolProgramItem(program.Id, program, shifts[program.Id]));
    }
}
