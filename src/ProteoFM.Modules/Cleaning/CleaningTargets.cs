using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Cleaning;

/// <summary>Checks and keeps what a program of cleaning says besides. Whoever calls it holds the program and saves.</summary>
public sealed class CleaningTargets(
    ProteoDbContext context, PlaceRules places, LocationReader locations, InspectionForms forms)
{
    /// <summary>A program stays what it is. The routes of one kind do not find the programs of the other.</summary>
    internal async Task RequireKindAsync(Guid programId, bool isCleaning, CancellationToken cancellationToken)
    {
        if (await context.CleaningPrograms.AnyAsync(row => row.ProgramId == programId, cancellationToken) != isCleaning)
        {
            throw InspectionRefusals.NotFound();
        }
    }

    /// <param name="cleaning">Null for a program of inspections, which has nothing to keep here.</param>
    internal async Task WriteAsync(
        InspectionProgram program, InspectionProgramTerms terms, CleaningTerms? cleaning, CancellationToken cancellationToken)
    {
        if (cleaning is null)
        {
            return;
        }

        var row = await context.CleaningPrograms.SingleOrDefaultAsync(
            entry => entry.ProgramId == program.Id, cancellationToken);
        await RequireZoneAsync(program.FacilityId, cleaning.ZoneId, row?.ZoneId, cancellationToken);
        var errors = new Dictionary<string, string[]>();
        await CheckPlacesAsync(errors, terms, cleaning.ZoneId, cancellationToken);
        await CheckProceduresAsync(errors, terms, cancellationToken);
        RejectedException.ThrowIfAny(errors);

        if (row is null)
        {
            context.Add(new CleaningProgram
            {
                TenantId = program.TenantId,
                ProgramId = program.Id,
                FacilityId = program.FacilityId,
                ZoneId = cleaning.ZoneId,
                Shift = cleaning.Shift.Trim(),
                Products = CleaningTerms.Clean(cleaning.Products),
                Equipment = CleaningTerms.Clean(cleaning.Equipment),
            });
            return;
        }

        row.ZoneId = cleaning.ZoneId;
        row.Shift = cleaning.Shift.Trim();
        row.Products = CleaningTerms.Clean(cleaning.Products);
        row.Equipment = CleaningTerms.Clean(cleaning.Equipment);
    }

    /// <summary>The zone that the program has already may be out of use.</summary>
    private async Task RequireZoneAsync(
        Guid facilityId, Guid zoneId, Guid? knownId, CancellationToken cancellationToken)
    {
        if (zoneId != knownId)
        {
            try
            {
                await places.FindAsync(facilityId, zoneId, null, cancellationToken);
            }
            catch (RejectedException error) when (error.Errors?.ContainsKey("locationId") == true)
            {
                throw WorkOrderRefusals.WrongTarget("zoneId");
            }
        }
    }

    private async Task CheckPlacesAsync(
        Dictionary<string, string[]> errors, InspectionProgramTerms terms, Guid zoneId, CancellationToken cancellationToken)
    {
        var paths = await locations.PathAsync(
            [.. terms.Checkpoints.Select(checkpoint => checkpoint.LocationId!.Value)], cancellationToken);
        foreach (var (checkpoint, index) in terms.Checkpoints.Select((checkpoint, index) => (checkpoint, index)))
        {
            if (!paths[checkpoint.LocationId!.Value].Any(step => step.Id == zoneId))
            {
                errors[$"{InspectionProgramTerms.NameOf(index)}.locationId"] = ["cleaning.outside_zone"];
            }
        }
    }

    private async Task CheckProceduresAsync(
        Dictionary<string, string[]> errors, InspectionProgramTerms terms, CancellationToken cancellationToken)
    {
        var procedureIds = terms.Checkpoints.Select(checkpoint => checkpoint.ProcedureId).Distinct().ToList();
        var newest = await context.NewestVersions([.. procedureIds])
            .Select(version => new { version.ProcedureId, version.Id }).ToListAsync(cancellationToken);
        var asking = new HashSet<Guid>();
        foreach (var version in newest)
        {
            if (CleaningPhotos.AreAskedBy(await forms.ReadProcedureAsync(version.Id, cancellationToken)))
            {
                asking.Add(version.ProcedureId);
            }
        }

        foreach (var (checkpoint, index) in terms.Checkpoints.Select((checkpoint, index) => (checkpoint, index)))
        {
            if (!asking.Contains(checkpoint.ProcedureId))
            {
                errors[$"{InspectionProgramTerms.NameOf(index)}.procedureId"] = ["cleaning.no_photos"];
            }
        }
    }
}
