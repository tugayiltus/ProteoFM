using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Cleaning;

/// <summary>Keeps the programs of cleaning, through the service that keeps every program of rounds.</summary>
public sealed class CleaningProgramService(
    ProteoDbContext context, OrganizationAccess access, InspectionProgramService programs, InspectionProgramReader reader)
{
    public Task<Page<CleaningProgramItem>> ListAsync(
        ActiveSession active, Guid? facilityId, PageRequest page, CancellationToken cancellationToken) =>
        reader.ListAsync(
            active, facilityId, rows => rows.Where(row => context.CleaningPrograms.Any(one => one.ProgramId == row.Id)),
            ToItemsAsync, page, cancellationToken);

    public Task<CleaningProgramDetails> ReadAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(
            active,
            async (grants, token) => await DescribeAsync(
                grants,
                await reader.DescribeAsync(await reader.FindAsync(grants, active.UserId, id, token), grants, token), token),
            cancellationToken);
    }

    public Task<CleaningProgramDetails> CreateAsync(
        ActiveSession active, NewCleaningProgram request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return programs.CreateAsync(
            active, new NewInspectionProgram(request.FacilityId, request.Terms), new ProgramExtras(request.Cleaning), key,
            collection, DescribeAsync, cancellationToken);
    }

    public Task<CleaningProgramDetails> ChangeAsync(
        ActiveSession active, Guid id, CleaningProgramChange change, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        return programs.ChangeAsync(
            active, id, new InspectionProgramChange(change.Version, change.Terms), new ProgramExtras(change.Cleaning), key,
            location, DescribeAsync, cancellationToken);
    }

    private async Task<CleaningProgramDetails> DescribeAsync(
        IReadOnlyCollection<AccessGrant> grants, InspectionProgramDetails program, CancellationToken cancellationToken)
    {
        var row = await context.CleaningPrograms.AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.ProgramId == program.Id, cancellationToken)
            ?? throw InspectionRefusals.NotFound();
        var zone = await context.Locations.Where(place => place.Id == row.ZoneId).Select(place => place.Name)
            .SingleAsync(cancellationToken);
        return new CleaningProgramDetails(
            program.Id, program, new CleaningTerms(row.ZoneId, row.Shift, row.Products, row.Equipment), zone);
    }

    private async Task<List<CleaningProgramItem>> ToItemsAsync(
        List<InspectionProgramItem> programs, CancellationToken cancellationToken)
    {
        var ids = programs.ConvertAll(program => program.Id);
        var rows = await context.CleaningPrograms.Where(row => ids.Contains(row.ProgramId))
            .Select(row => new
            {
                row.ProgramId,
                row.ZoneId,
                row.Shift,
                ZoneName = context.Locations.Where(place => place.Id == row.ZoneId).Select(place => place.Name).Single(),
            })
            .ToDictionaryAsync(row => row.ProgramId, cancellationToken);
        return programs.ConvertAll(program => new CleaningProgramItem(
            program.Id, program, rows[program.Id].ZoneId, rows[program.Id].ZoneName, rows[program.Id].Shift));
    }
}
