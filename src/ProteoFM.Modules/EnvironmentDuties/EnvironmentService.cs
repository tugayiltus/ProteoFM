using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.EnvironmentDuties;

/// <summary>Sets up obligations, their limits and their documents. What was measured never changes here.</summary>
public sealed class EnvironmentService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EnvironmentReader reader,
    PlaceRules places, AssignmentRules assignments, EventRecorder events, TimeProvider clock)
{
    /// <summary>The longest time after a period in which its record can still be in time.</summary>
    private const int MostGraceDays = Recurrence.LongestDistance;

    /// <summary>The longest period has 365 months.</summary>
    private const int LongestPeriodYears = 31;

    /// <summary>How far ahead a document can end. The sweep calculates with the days around its end.</summary>
    private const int LongestDocumentYears = 100;

    public Task<EnvironmentObligationDetails> CreateAsync(
        ActiveSession active, NewEnvironmentObligation request, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var errors = Check(request.Name, request.Source, request.ResponsibleId, request.TeamId);
        CheckKind(errors, "medium", request.Medium);
        CheckKind(errors, "periodUnit", request.PeriodUnit);
        CheckRange(errors, "periodEvery", request.PeriodEvery, least: 1, Recurrence.LongestDistance);
        CheckRange(errors, "graceDays", request.GraceDays, least: 0, MostGraceDays);
        RejectedException.ThrowIfAny(errors);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var grants = await context.HoldGrantsAsync(active, token);
            Require(grants, Permission.ManageWorkOrders, request.FacilityId);
            await places.FindAsync(request.FacilityId, null, null, token);
            await RequireOwnerAsync(request.ResponsibleId, request.TeamId, request.FacilityId, token);
            var unit = await FindUnitAsync(request.ProcedureId, request.FieldId, token);
            var now = clock.GetUtcNow();
            var zone = await context.FindZoneAsync(request.FacilityId, token);
            RequireDays(request, zone.DayOf(now));
            var obligation = new EnvironmentObligation
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = request.FacilityId,
                Medium = request.Medium,
                Name = request.Name.Trim(),
                Source = request.Source.Trim(),
                ResponsibleId = request.ResponsibleId,
                TeamId = request.TeamId,
                ProcedureId = request.ProcedureId,
                FieldId = request.FieldId,
                Unit = unit,
                PeriodUnit = request.PeriodUnit,
                PeriodEvery = request.PeriodEvery,
                StartsOn = request.StartsOn,
                GraceDays = request.GraceDays,
                EndsOn = request.EndsOn,
                CreatedBy = active.UserId,
                CreatedAt = now,
                NextLookAt = now,
            };
            context.Add(obligation);
            events.Audit(
                "environment_obligation.created", EnvironmentObligation.Subject, obligation.Id, active.UserId);
            idempotency.Complete(key, $"{collection}/{obligation.Id}");
            await context.SaveChangesAsync(token);
            return await reader.DescribeAsync(obligation, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>The rule itself stays, because the past was measured by it. Another rule is another obligation.</summary>
    public Task<EnvironmentObligationDetails> UpdateAsync(
        ActiveSession active, Guid id, EnvironmentObligationChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        RejectedException.ThrowIfAny(Check(change.Name, change.Source, change.ResponsibleId, change.TeamId));
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            var (row, grants) = await HoldAsync(active, id, token);
            if (row.Version != change.Version)
            {
                throw EnvironmentRefusals.Outdated();
            }

            var now = clock.GetUtcNow();
            var today = (await context.FindZoneAsync(row.FacilityId, token)).DayOf(now);
            if (row.EndsOn < today)
            {
                throw EnvironmentRefusals.Ended();
            }

            // A period that has begun is owed, so an end in the past would only look as if it was not.
            if (change.EndsOn < today || change.EndsOn < row.StartsOn)
            {
                throw FieldChecks.NotSupported("endsOn");
            }

            if (change.ResponsibleId != row.ResponsibleId || change.TeamId != row.TeamId)
            {
                await RequireOwnerAsync(change.ResponsibleId, change.TeamId, row.FacilityId, token);
            }

            row.Name = change.Name.Trim();
            row.Source = change.Source.Trim();
            row.ResponsibleId = change.ResponsibleId;
            row.TeamId = change.TeamId;
            row.EndsOn = change.EndsOn;
            row.NextLookAt = now;
            row.Version++;
            events.Audit("environment_obligation.changed", EnvironmentObligation.Subject, id, active.UserId);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await reader.DescribeAsync(row, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>Writes new limits. They judge nothing until another person approves them.</summary>
    public Task<EnvironmentObligationDetails> AddThresholdAsync(
        ActiveSession active, Guid id, NewEnvironmentThreshold request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("basis", request.Basis, Lengths.Reason);
        if (request is { Least: null, Most: null })
        {
            errors["least"] = ["required"];
        }
        else if (request.Least > request.Most)
        {
            errors["most"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var (row, grants) = await HoldAsync(active, id, token);
            var newest = await context.EnvironmentThresholds.AsNoTracking().Where(limit => limit.ObligationId == id)
                .OrderByDescending(limit => limit.Number).FirstOrDefaultAsync(token);
            if (newest is { State: EnvironmentThresholdState.Draft })
            {
                throw EnvironmentRefusals.DraftWaits();
            }

            var threshold = new EnvironmentThreshold
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = row.FacilityId,
                ObligationId = id,
                Number = (newest?.Number ?? 0) + 1,
                Least = request.Least,
                Most = request.Most,
                Basis = request.Basis.Trim(),
                WrittenBy = active.UserId,
                WrittenAt = clock.GetUtcNow(),
            };
            context.Add(threshold);
            events.Audit(
                "environment_threshold.written", EnvironmentThreshold.Subject, threshold.Id, active.UserId,
                new { obligationId = id, number = threshold.Number });
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("environment.draft_waits", token);
            return await reader.DescribeAsync(row, grants, active.UserId, token);
        }, cancellationToken);
    }

    /// <summary>From now on these limits judge what is handed in. Earlier results stay as they are.</summary>
    public Task<EnvironmentObligationDetails> ApproveAsync(
        ActiveSession active, Guid id, Guid thresholdId, WriteKey? key, string location,
        CancellationToken cancellationToken) =>
        DecideAsync(active, id, thresholdId, reason: null, key, location, cancellationToken);

    public Task<EnvironmentObligationDetails> RefuseAsync(
        ActiveSession active, Guid id, Guid thresholdId, EnvironmentThresholdRefusal refusal, WriteKey? key,
        string location, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(refusal);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", refusal.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return DecideAsync(active, id, thresholdId, refusal.Reason.Trim(), key, location, cancellationToken);
    }

    /// <summary>Adds a document, or the renewal of one. Nothing changes or deletes a document.</summary>
    public Task<EnvironmentObligationDetails> AddDocumentAsync(
        ActiveSession active, Guid id, NewEnvironmentDocument request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", request.Name, Lengths.Name);
        errors.CheckOptionalText("documentNumber", request.DocumentNumber, Lengths.Name);
        RejectedException.ThrowIfAny(errors);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var (row, grants) = await HoldAsync(active, id, token);
            var now = clock.GetUtcNow();
            var today = (await context.FindZoneAsync(row.FacilityId, token)).DayOf(now);
            if (request.ValidUntil < today || request.ValidUntil > today.AddYears(LongestDocumentYears))
            {
                throw FieldChecks.NotSupported("validUntil");
            }

            if (request.RenewsId is { } renewsId)
            {
                await RequireRenewalAsync(id, renewsId, request.ValidUntil, token);
            }

            var document = new EnvironmentDocument
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                FacilityId = row.FacilityId,
                ObligationId = id,
                Name = request.Name.Trim(),
                DocumentNumber = string.IsNullOrWhiteSpace(request.DocumentNumber) ? null : request.DocumentNumber.Trim(),
                ValidUntil = request.ValidUntil,
                RenewsId = request.RenewsId,
                CreatedBy = active.UserId,
                CreatedAt = now,
            };
            context.Add(document);
            row.NextLookAt = now;
            events.Audit(
                "environment_obligation.document_added", EnvironmentObligation.Subject, id, active.UserId,
                new { documentId = document.Id });
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("environment.already_renewed", token);
            return await reader.DescribeAsync(row, grants, active.UserId, token);
        }, cancellationToken);
    }

    private Task<EnvironmentObligationDetails> DecideAsync(
        ActiveSession active, Guid id, Guid thresholdId, string? reason, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            await idempotency.EnterAsync(key, token);
            var (row, grants) = await HoldAsync(active, id, token, Permission.ApproveEnvironmentLimits);
            var threshold = await context.EnvironmentThresholds.SingleOrDefaultAsync(
                limit => limit.Id == thresholdId && limit.ObligationId == id, token)
                ?? throw EnvironmentRefusals.NotFound();
            if (threshold.State is not EnvironmentThresholdState.Draft)
            {
                throw EnvironmentRefusals.AlreadyDecided();
            }

            if (threshold.WrittenBy == active.UserId)
            {
                throw EnvironmentRefusals.OwnLimits();
            }

            threshold.State = reason is null ? EnvironmentThresholdState.Approved : EnvironmentThresholdState.Refused;
            threshold.RefusalReason = reason;
            threshold.DecidedBy = active.UserId;
            threshold.DecidedAt = clock.GetUtcNow();
            events.Audit(
                reason is null ? "environment_threshold.approved" : "environment_threshold.refused",
                EnvironmentThreshold.Subject, thresholdId, active.UserId,
                new { obligationId = id, number = threshold.Number });
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await reader.DescribeAsync(row, grants, active.UserId, token);
        }, cancellationToken);
    }

    private async Task<(EnvironmentObligation Row, List<AccessGrant> Grants)> HoldAsync(
        ActiveSession active, Guid id, CancellationToken cancellationToken,
        Permission permission = Permission.ManageWorkOrders)
    {
        var grants = await context.HoldGrantsAsync(active, cancellationToken);
        await context.LockEnvironmentObligationAsync(id, cancellationToken);
        var row = await reader.FindAsync(grants, active.UserId, id, cancellationToken);
        Require(grants, permission, row.FacilityId);
        return (row, grants);
    }

    private static void Require(IReadOnlyCollection<AccessGrant> grants, Permission permission, Guid facilityId)
    {
        if (!AccessRules.IsAllowed(grants, permission, facilityId))
        {
            throw EnvironmentRefusals.Forbidden();
        }
    }

    private async Task RequireOwnerAsync(
        Guid? responsibleId, Guid? teamId, Guid facilityId, CancellationToken cancellationToken)
    {
        if (!await assignments.AllowsAsync(
            new Assignment(responsibleId, teamId, null), facilityId, default, cancellationToken))
        {
            throw FieldChecks.NotSupported(responsibleId is null ? "teamId" : "responsibleId");
        }
    }

    /// <returns>The unit of the number.</returns>
    private async Task<string> FindUnitAsync(Guid procedureId, Guid fieldId, CancellationToken cancellationToken)
    {
        await context.KeepProcedureAsync(procedureId, cancellationToken);
        var definition = await context.NewestVersions([procedureId])
            .Where(_ => context.Procedures.Any(row => row.Id == procedureId && row.IsActive))
            .Select(version => version.Definition).SingleOrDefaultAsync(cancellationToken)
            ?? throw FieldChecks.NotSupported("procedureId");
        return EnvironmentReader.FindNumber(ProcedureJson.Read(definition), fieldId, unit: null)?.Unit
            ?? throw FieldChecks.NotSupported("fieldId");
    }

    private async Task RequireRenewalAsync(
        Guid obligationId, Guid renewsId, DateOnly? validUntil, CancellationToken cancellationToken)
    {
        var before = await context.EnvironmentDocuments.AsNoTracking().SingleOrDefaultAsync(
            row => row.Id == renewsId && row.ObligationId == obligationId, cancellationToken)
            ?? throw FieldChecks.NotSupported("renewsId");
        if (await context.EnvironmentDocuments.AnyAsync(row => row.RenewsId == renewsId, cancellationToken))
        {
            throw EnvironmentRefusals.AlreadyRenewed();
        }

        if (validUntil <= before.ValidUntil)
        {
            var errors = new Dictionary<string, string[]> { ["validUntil"] = ["environment.ends_no_later"] };
            RejectedException.ThrowIfAny(errors);
        }
    }

    /// <summary>The first period is not over yet, so nothing is late from the first moment on.</summary>
    private static void RequireDays(NewEnvironmentObligation request, DateOnly today)
    {
        if (request.StartsOn > today.AddDays(Recurrence.LongestDistance)
            || request.StartsOn < today.AddYears(-LongestPeriodYears)
            || request.PeriodUnit.After(request.StartsOn, request.PeriodEvery, 1) <= today)
        {
            throw FieldChecks.NotSupported("startsOn");
        }

        if (request.EndsOn < request.StartsOn || request.EndsOn < today)
        {
            throw FieldChecks.NotSupported("endsOn");
        }
    }

    private static Dictionary<string, string[]> Check(string name, string source, Guid? responsibleId, Guid? teamId)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", name, Lengths.Name);
        errors.CheckText("source", source, Lengths.Reason);
        if (responsibleId is null && teamId is null)
        {
            errors["responsibleId"] = ["required"];
        }
        else if (responsibleId is not null && teamId is not null)
        {
            errors["teamId"] = ["not_supported"];
        }

        return errors;
    }

    private static void CheckKind<TKind>(Dictionary<string, string[]> errors, string field, TKind value)
        where TKind : struct, Enum
    {
        if (!Enum.IsDefined(value))
        {
            errors[field] = ["not_supported"];
        }
    }

    private static void CheckRange(Dictionary<string, string[]> errors, string field, int value, int least, int most)
    {
        if (value < least || value > most)
        {
            errors[field] = ["not_supported"];
        }
    }
}
