using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Cleaning;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.Security;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Inspections;

/// <summary>Keeps the programs. The worker makes their rounds.</summary>
public sealed class InspectionProgramService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    InspectionProgramReader reader, InspectionRoundMaker maker, PlaceRules places, AssignmentRules assignments,
    CleaningTargets cleaningTargets, PatrolTargets patrolTargets, TimeProvider clock)
{
    public Task<InspectionProgramDetails> CreateAsync(
        ActiveSession active, NewInspectionProgram request, WriteKey? key, string collection,
        CancellationToken cancellationToken) =>
        CreateAsync(
            active, request, ProgramExtras.None, key, collection, static (_, details, _) => Task.FromResult(details),
            cancellationToken);

    /// <param name="extras">What a program of another kind says besides.</param>
    /// <param name="describe">Makes the answer inside the same transaction.</param>
    internal Task<TDetails> CreateAsync<TDetails>(
        ActiveSession active, NewInspectionProgram request, ProgramExtras extras, WriteKey? key, string collection,
        Func<IReadOnlyCollection<AccessGrant>, InspectionProgramDetails, CancellationToken, Task<TDetails>> describe,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        request.Terms.Validate(now);
        extras.Validate(request.Terms);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, request.FacilityId))
            {
                throw InspectionRefusals.Forbidden();
            }

            await RequireTargetsAsync(request.FacilityId, request.Terms, [], token);
            var program = new InspectionProgram
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = request.FacilityId,
                CreatedBy = active.UserId,
                CreatedAt = now,
            };
            Write(program, request.Terms, now);
            context.Add(program);
            await cleaningTargets.WriteAsync(program, request.Terms, extras.Cleaning, token);
            await patrolTargets.WriteAsync(program, extras.Patrol, token);
            events.Audit("inspection_program.created", InspectionProgram.Subject, program.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{program.Id}");
            await context.SaveChangesAsync(token);
            return await describe(grants, await reader.DescribeAsync(program, grants, token), token);
        }, cancellationToken);
    }

    /// <summary>A period that is due already is still made with what the program said until now.</summary>
    public Task<InspectionProgramDetails> ChangeAsync(
        ActiveSession active, Guid id, InspectionProgramChange change, WriteKey? key, string location,
        CancellationToken cancellationToken) =>
        ChangeAsync(
            active, id, change, ProgramExtras.None, key, location, static (_, details, _) => Task.FromResult(details),
            cancellationToken);

    /// <param name="extras">What a program of another kind says besides. A program that is of another kind is not found.</param>
    /// <param name="describe">Makes the answer inside the same transaction.</param>
    internal Task<TDetails> ChangeAsync<TDetails>(
        ActiveSession active, Guid id, InspectionProgramChange change, ProgramExtras extras, WriteKey? key,
        string location, Func<IReadOnlyCollection<AccessGrant>, InspectionProgramDetails, CancellationToken, Task<TDetails>> describe,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        var now = clock.GetUtcNow();
        change.Terms.Validate(now);
        extras.Validate(change.Terms);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            await context.LockProgramAsync(id, token);
            var program = await reader.FindAsync(grants, active.UserId, id, token);
            if (!AccessRules.IsAllowed(grants, Permission.ManageWorkOrders, program.FacilityId))
            {
                throw InspectionRefusals.Forbidden();
            }

            await cleaningTargets.RequireKindAsync(id, extras.Cleaning is not null, token);
            await patrolTargets.RequireKindAsync(id, extras.Patrol is not null, token);
            if (program.Version != change.Version)
            {
                throw InspectionRefusals.Outdated();
            }

            var known = (await context.ReadCheckpointsAsync(id, token)).ConvertAll(row => row.ProcedureId);
            await RequireTargetsAsync(program.FacilityId, change.Terms, known, token);
            if (program.NextAt <= now)
            {
                // The rounds copy the old checkpoints, so they are stored before the new ones take their place.
                await maker.SettleAsync(program, now, token);
                await context.SaveChangesAsync(token);
            }

            await context.InspectionProgramCheckpoints.Where(row => row.ProgramId == id).ExecuteDeleteAsync(token);
            Write(program, change.Terms, now);
            await cleaningTargets.WriteAsync(program, change.Terms, extras.Cleaning, token);
            await patrolTargets.WriteAsync(program, extras.Patrol, token);
            program.Version++;
            events.Audit("inspection_program.changed", InspectionProgram.Subject, id, active.UserId);
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await describe(grants, await reader.DescribeAsync(program, grants, token), token);
        }, cancellationToken);
    }

    private void Write(InspectionProgram program, InspectionProgramTerms terms, DateTimeOffset now)
    {
        terms.WriteTo(program);
        program.PassOver(now);
        program.Await();
        if (program is { IsActive: true, NextAt: null })
        {
            RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["endsOn"] = ["maintenance.no_period"] });
        }

        context.AddRange(terms.Checkpoints.Select((checkpoint, index) => new InspectionProgramCheckpoint
        {
            TenantId = program.TenantId,
            ProgramId = program.Id,
            Position = index + 1,
            FacilityId = program.FacilityId,
            LocationId = checkpoint.LocationId,
            AssetId = checkpoint.AssetId,
            ProcedureId = checkpoint.ProcedureId,
            AssigneeId = checkpoint.AssigneeId,
            Hint = string.IsNullOrWhiteSpace(checkpoint.Hint) ? null : checkpoint.Hint.Trim(),
        }));
    }

    /// <param name="known">The procedures that the program has already. They may be archived.</param>
    private async Task RequireTargetsAsync(
        Guid facilityId, InspectionProgramTerms terms, List<Guid> known, CancellationToken cancellationToken)
    {
        await places.FindAsync(facilityId, null, null, cancellationToken);
        await RefuseSamplesAsync(facilityId, terms, cancellationToken);
        await assignments.RequireAsync(new Assignment(null, terms.TeamId, null), facilityId, kind: default, cancellationToken);

        // Always in the same order, so that two transactions never wait for each other.
        foreach (var procedureId in terms.Checkpoints.Select(checkpoint => checkpoint.ProcedureId).Distinct().Order())
        {
            await context.KeepProcedureAsync(procedureId, cancellationToken);
        }

        foreach (var (checkpoint, index) in terms.Checkpoints.Select((checkpoint, index) => (checkpoint, index)))
        {
            try
            {
                await RequireCheckpointAsync(facilityId, checkpoint, known, cancellationToken);
            }
            catch (RejectedException error) when (error.Errors is not null)
            {
                throw new RejectedException(error.Kind, error.Code)
                {
                    Errors = error.Errors.ToDictionary(
                        field => $"{InspectionProgramTerms.NameOf(index)}.{field.Key}", field => field.Value),
                };
            }
        }
    }

    private async Task RequireCheckpointAsync(
        Guid facilityId, ProgramCheckpoint checkpoint, List<Guid> known, CancellationToken cancellationToken)
    {
        await places.FindAsync(facilityId, checkpoint.LocationId, checkpoint.AssetId, cancellationToken);
        await assignments.RequireAsync(
            new Assignment(checkpoint.AssigneeId, null, null), facilityId, kind: default, cancellationToken);
        var isKnown = known.Contains(checkpoint.ProcedureId);
        if (!await context.Procedures.AnyAsync(
            row => row.Id == checkpoint.ProcedureId && (row.IsActive || isKnown)
                && context.PublishedProcedures.Any(version => version.ProcedureId == row.Id), cancellationToken))
        {
            throw WorkOrderRefusals.WrongTarget("procedureId");
        }
    }

    /// <summary>The rounds would be real and keep the sample (ADR-0039).</summary>
    private async Task RefuseSamplesAsync(
        Guid facilityId, InspectionProgramTerms terms, CancellationToken cancellationToken)
    {
        var locationIds = terms.Checkpoints.Select(checkpoint => checkpoint.LocationId).OfType<Guid>().ToList();
        var assetIds = terms.Checkpoints.Select(checkpoint => checkpoint.AssetId).OfType<Guid>().ToList();
        if (await context.Facilities.AnyAsync(row => row.Id == facilityId && row.SampleSetId != null, cancellationToken)
            || await context.Locations.AnyAsync(
                row => locationIds.Contains(row.Id) && row.SampleSetId != null, cancellationToken)
            || await context.Assets.AnyAsync(row => assetIds.Contains(row.Id) && row.SampleSetId != null, cancellationToken))
        {
            throw WorkOrderRefusals.SampleNotAllowed();
        }
    }
}
