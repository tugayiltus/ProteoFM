using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Inspections;

namespace ProteoFM.Modules.Security;

/// <summary>Keeps what a patrol route says besides. Whoever calls it holds the program and saves.</summary>
public sealed class PatrolTargets(ProteoDbContext context)
{
    /// <summary>A program stays what it is. The routes of one kind do not find the programs of another.</summary>
    internal async Task RequireKindAsync(Guid programId, bool isPatrol, CancellationToken cancellationToken)
    {
        if (await context.PatrolPrograms.AnyAsync(row => row.ProgramId == programId, cancellationToken) != isPatrol)
        {
            throw InspectionRefusals.NotFound();
        }
    }

    /// <param name="patrol">Null for every other program, which has nothing to keep here.</param>
    internal async Task WriteAsync(InspectionProgram program, PatrolTerms? patrol, CancellationToken cancellationToken)
    {
        if (patrol is null)
        {
            return;
        }

        if (await context.PatrolPrograms.SingleOrDefaultAsync(entry => entry.ProgramId == program.Id, cancellationToken)
            is { } row)
        {
            row.Shift = patrol.Shift.Trim();
            return;
        }

        context.Add(new PatrolProgram
        {
            TenantId = program.TenantId,
            ProgramId = program.Id,
            FacilityId = program.FacilityId,
            Shift = patrol.Shift.Trim(),
        });
    }
}
