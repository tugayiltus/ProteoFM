using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Cleaning;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Security;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Inspections;

/// <summary>Makes the rounds of a program. Whoever calls it holds the program and saves.</summary>
public sealed class InspectionRoundMaker(ProteoDbContext context, ScheduledWork work, EventRecorder events)
{
    /// <summary>
    /// Makes one round for each period that has begun. After a standstill the window of the earlier ones is over, so they show
    /// as missed and nobody finds them as work. A program whose facility is out of use becomes inactive.
    /// </summary>
    internal async Task SettleAsync(InspectionProgram program, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!await work.IsUsableAsync(new WorkPlace(program.FacilityId, null), cancellationToken))
        {
            program.IsActive = false;
            program.NextAt = null;
            program.Version++;
            events.Audit("inspection_program.suspended", InspectionProgram.Subject, program.Id, null);
            return;
        }

        var plan = await ReadPlanAsync(program.Id, cancellationToken);
        foreach (var period in program.ToSchedule().After(program.LastOn).TakeWhile(period => period.At <= now))
        {
            var round = Make(program, plan, period.At, now, period.On, null);
            events.Audit("inspection_round.planned", InspectionRound.Subject, round.Id, null, new { programId = program.Id });
            program.LastOn = period.On;
        }

        program.Await();
    }

    /// <summary>A round that a person starts now. It is not a period of the program.</summary>
    internal async Task<InspectionRound> StartAsync(
        InspectionProgram program, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var round = Make(program, await ReadPlanAsync(program.Id, cancellationToken), now, now, null, userId);
        events.Audit("inspection_round.started", InspectionRound.Subject, round.Id, userId, new { programId = program.Id });
        return round;
    }

    /// <summary>
    /// Makes up once for a round of cleaning that nobody began in time. Whoever calls it holds the row of that round. A round
    /// that repeats another gets none, so that they do not follow each other without an end. The same is true for one that a
    /// standstill made after its window, because nobody could begin it, and while the facility is out of use.
    /// </summary>
    internal async Task MakeUpAsync(CleaningRound missed, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var round = await context.InspectionRounds.AsNoTracking()
            .SingleAsync(row => row.Id == missed.RoundId, cancellationToken);
        if (missed.Repeats is not null || !round.IsMissed(now) || round.CreatedAt >= round.DueAt
            || !await work.IsUsableAsync(new WorkPlace(round.FacilityId, null), cancellationToken))
        {
            return;
        }

        var program = await context.InspectionPrograms.AsNoTracking()
            .SingleAsync(row => row.Id == round.ProgramId, cancellationToken);
        var checkpoints = await context.InspectionRoundCheckpoints.AsNoTracking().Where(row => row.RoundId == round.Id)
            .OrderBy(row => row.Position).ToListAsync(cancellationToken);
        Repeat(program, missed, checkpoints, CleaningRepeat.NotStarted, null, now);
    }

    /// <summary>
    /// A round that cleans some places of an earlier one again, with the same questions and the same people. It begins now and
    /// has the window of the program.
    /// </summary>
    /// <param name="userId">Empty when the system makes it. Then it still waits for somebody to begin.</param>
    internal InspectionRound Repeat(
        InspectionProgram program, CleaningRound earlier, IReadOnlyList<InspectionRoundCheckpoint> checkpoints,
        CleaningRepeat reason, Guid? userId, DateTimeOffset now)
    {
        var round = AddRound(program, now, now, null, userId);
        context.AddRange(checkpoints.Select((checkpoint, index) => new InspectionRoundCheckpoint
        {
            Id = Guid.CreateVersion7(),
            TenantId = round.TenantId,
            RoundId = round.Id,
            Position = index + 1,
            FacilityId = round.FacilityId,
            LocationId = checkpoint.LocationId,
            AssetId = checkpoint.AssetId,
            ProcedureVersionId = checkpoint.ProcedureVersionId,
            AssigneeId = checkpoint.AssigneeId,
            Hint = checkpoint.Hint,
        }));
        context.Add(new CleaningRound
        {
            TenantId = round.TenantId,
            RoundId = round.Id,
            FacilityId = round.FacilityId,
            ZoneId = earlier.ZoneId,
            Shift = earlier.Shift,
            Products = [.. earlier.Products],
            Equipment = [.. earlier.Equipment],
            Repeats = reason,
            RepeatsRoundId = earlier.RoundId,
            NoticeAt = round.DueAt,
        });
        events.Audit(
            "cleaning.round_repeated", InspectionRound.Subject, round.Id, userId,
            new { repeats = reason.ToString(), roundId = earlier.RoundId });
        return round;
    }

    private InspectionRound Make(
        InspectionProgram program, RoundPlan plan, DateTimeOffset startsAt, DateTimeOffset now, DateOnly? periodOn, Guid? userId)
    {
        var round = AddRound(program, startsAt, now, periodOn, userId);
        context.AddRange(plan.Checkpoints.Select(checkpoint => new InspectionRoundCheckpoint
        {
            Id = Guid.CreateVersion7(),
            TenantId = program.TenantId,
            RoundId = round.Id,
            Position = checkpoint.Position,
            FacilityId = program.FacilityId,
            LocationId = checkpoint.LocationId,
            AssetId = checkpoint.AssetId,
            ProcedureVersionId = plan.VersionIds[checkpoint.ProcedureId],
            AssigneeId = checkpoint.AssigneeId,
            Hint = checkpoint.Hint,
        }));
        if (plan.Cleaning is { } cleaning)
        {
            context.Add(new CleaningRound
            {
                TenantId = program.TenantId,
                RoundId = round.Id,
                FacilityId = program.FacilityId,
                ZoneId = cleaning.ZoneId,
                Shift = cleaning.Shift,
                Products = [.. cleaning.Products],
                Equipment = [.. cleaning.Equipment],
                NoticeAt = round.DueAt,
            });
        }

        if (plan.Patrol is { } patrol)
        {
            context.Add(new PatrolRound
            {
                TenantId = program.TenantId,
                RoundId = round.Id,
                FacilityId = program.FacilityId,
                Shift = patrol.Shift,
                NoticeAt = round.DueAt,
            });
        }

        return round;
    }

    private InspectionRound AddRound(
        InspectionProgram program, DateTimeOffset startsAt, DateTimeOffset now, DateOnly? periodOn, Guid? userId)
    {
        var round = new InspectionRound
        {
            Id = Guid.CreateVersion7(),
            TenantId = program.TenantId,
            ProgramId = program.Id,
            FacilityId = program.FacilityId,
            TeamId = program.TeamId,
            PeriodOn = periodOn,
            StartsAt = startsAt,
            DueAt = startsAt.AddMinutes(program.WindowMinutes),
            StartedAt = userId is null ? null : now,
            CreatedBy = userId,
            CreatedAt = now,
        };
        context.Add(round);
        return round;
    }

    private async Task<RoundPlan> ReadPlanAsync(Guid programId, CancellationToken cancellationToken)
    {
        var checkpoints = await context.ReadCheckpointsAsync(programId, cancellationToken);

        // Only these columns: the worker has no right to read what a version says.
        var versionIds = await context.NewestVersions([.. checkpoints.Select(row => row.ProcedureId).Distinct()])
            .Select(version => new { version.ProcedureId, version.Id })
            .ToDictionaryAsync(version => version.ProcedureId, version => version.Id, cancellationToken);
        var cleaning = await context.CleaningPrograms.AsNoTracking()
            .SingleOrDefaultAsync(row => row.ProgramId == programId, cancellationToken);
        var patrol = await context.PatrolPrograms.AsNoTracking()
            .SingleOrDefaultAsync(row => row.ProgramId == programId, cancellationToken);
        return new RoundPlan(checkpoints, versionIds, cleaning, patrol);
    }

    private sealed record RoundPlan(
        IReadOnlyList<InspectionProgramCheckpoint> Checkpoints, IReadOnlyDictionary<Guid, Guid> VersionIds,
        CleaningProgram? Cleaning, PatrolProgram? Patrol);
}
