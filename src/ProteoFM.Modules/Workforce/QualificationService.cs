using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Workforce;

/// <param name="ValidUntil">The last day. Left out: it does not end.</param>
public sealed record NewQualification(Guid SkillId, DateOnly ValidFrom, DateOnly? ValidUntil = null);

/// <param name="FileId">The document. It opens at the address of the files.</param>
public sealed record QualificationItem(
    Guid Id, Guid SkillId, string SkillName, DateOnly ValidFrom, DateOnly? ValidUntil, Guid? FileId, string? FileName);

/// <summary>
/// Keeps what proves the skills of a technician, and the documents. A planner of any site of the person is enough, as for
/// the profile. Taking a qualification away changes no booking: the list of affected work shows what does not fit any
/// more (ADR-0061).
/// </summary>
public sealed class QualificationService(
    ProteoDbContext context, OrganizationAccess access, WorkforceService workforce, FileService files,
    IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    private const string Subject = "member";
    private const int LongestYears = 50;

    public Task<IReadOnlyList<QualificationItem>> ListAsync(
        ActiveSession active, Guid membershipId, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            await workforce.RequireTechnicianAsync(scope, membershipId, token);
            return await DescribeAsync(membershipId, token);
        }, cancellationToken);

    /// <summary>What proves the skills of the signed-in person. The person reads it without the right to plan.</summary>
    public Task<IReadOnlyList<QualificationItem>> ListOwnAsync(
        ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteForMemberAsync(active, async (_, token) =>
        {
            var membershipId = await context.Memberships.Where(member => member.UserId == active.UserId)
                .Select(member => member.Id).SingleAsync(token);
            return await DescribeAsync(membershipId, token);
        }, cancellationToken);
    }

    public Task<IReadOnlyList<QualificationItem>> AddAsync(
        ActiveSession active, Guid membershipId, NewQualification request, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (request.ValidFrom < today.AddYears(-LongestYears) || request.ValidFrom > today.AddYears(LongestYears))
        {
            throw FieldChecks.NotSupported("validFrom");
        }

        if (request.ValidUntil < request.ValidFrom || request.ValidUntil > today.AddYears(LongestYears))
        {
            throw FieldChecks.NotSupported("validUntil");
        }

        return WriteAsync(active, membershipId, key, location, async token =>
        {
            if (!await context.Skills.AnyAsync(row => row.Id == request.SkillId, token))
            {
                throw FieldChecks.NotSupported("skillId");
            }

            context.Add(new Qualification
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                MembershipId = membershipId,
                SkillId = request.SkillId,
                ValidFrom = request.ValidFrom,
                ValidUntil = request.ValidUntil,
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            });
            events.Audit(
                "workforce.qualification_added", Subject, membershipId, active.UserId, new { request.SkillId });
        }, cancellationToken);
    }

    public Task<IReadOnlyList<QualificationItem>> RemoveAsync(
        ActiveSession active, Guid membershipId, Guid id, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return WriteAsync(active, membershipId, key, location, async token =>
        {
            var row = await FindAsync(membershipId, id, token);
            context.Remove(row);
            await RemoveFileAsync(row, token);
            events.Audit(
                "workforce.qualification_removed", Subject, membershipId, active.UserId, new { row.SkillId });
        }, cancellationToken);
    }

    /// <summary>Adds the document as an image or a PDF. The one before is deleted.</summary>
    public async Task<IReadOnlyList<QualificationItem>> SetDocumentAsync(
        ActiveSession active, Guid membershipId, Guid id, Upload upload, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(upload);

        // Nobody makes the server read and decode a file without the right to add it.
        await access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            await idempotency.EnterAsync(key, token);
            await workforce.RequireTechnicianAsync(scope, membershipId, token);
            if (!await OneOf(membershipId, id).AnyAsync(token))
            {
                throw new RejectedException(RejectionKind.NotFound, "not_found");
            }

            FileService.CheckType(upload, FilePurpose.Qualification);
            return true;
        }, cancellationToken);
        return await files.StoreAsync(
            active.TenantId, active.UserId, new FileService.FileOwner(FilePurpose.Qualification), upload,
            (file, outer) => WriteAsync(active, membershipId, key, location, async token =>
            {
                // Two documents at once would both see the same one before them.
                await context.Database.ExecuteSqlAsync(
                    $"SELECT pg_advisory_xact_lock(hashtextextended({$"qualification:{id}"}, 0))", token);
                var row = await FindAsync(membershipId, id, token);
                context.Add(file);
                await RemoveFileAsync(row, token);
                row.FileId = file.Id;
                events.Audit(
                    "workforce.qualification_document_added", Subject, membershipId, active.UserId,
                    new { fileId = file.Id });
            }, outer), cancellationToken);
    }

    private async Task<Qualification> FindAsync(Guid membershipId, Guid id, CancellationToken cancellationToken) =>
        await OneOf(membershipId, id).SingleOrDefaultAsync(cancellationToken)
        ?? throw new RejectedException(RejectionKind.NotFound, "not_found");

    private IQueryable<Qualification> OneOf(Guid membershipId, Guid id) =>
        context.Qualifications.Where(row => row.Id == id && row.MembershipId == membershipId);

    private async Task RemoveFileAsync(Qualification row, CancellationToken cancellationToken)
    {
        if (row.FileId is { } fileId)
        {
            var file = await context.Files.SingleAsync(one => one.Id == fileId, cancellationToken);
            context.Remove(file);
            events.PublishRemoval(file);
        }
    }

    private Task<IReadOnlyList<QualificationItem>> WriteAsync(
        ActiveSession active, Guid membershipId, WriteKey? key, string location, Func<CancellationToken, Task> change,
        CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageWorkOrders, async (scope, token) =>
        {
            await idempotency.EnterAsync(key, token);
            await workforce.RequireTechnicianAsync(scope, membershipId, token);
            await change(token);
            idempotency.Complete(key, location);
            await context.SaveOrRejectAsync("version.conflict", token);
            return await DescribeAsync(membershipId, token);
        }, cancellationToken);

    private async Task<IReadOnlyList<QualificationItem>> DescribeAsync(
        Guid membershipId, CancellationToken cancellationToken) =>
        await context.Qualifications.AsNoTracking().Where(row => row.MembershipId == membershipId)
            .OrderByDescending(row => row.ValidFrom).ThenBy(row => row.Id)
            .Select(row => new QualificationItem(
                row.Id, row.SkillId, context.Skills.Where(skill => skill.Id == row.SkillId).Select(skill => skill.Name).First(),
                row.ValidFrom, row.ValidUntil, row.FileId,
                context.Files.Where(file => file.Id == row.FileId).Select(file => file.Name).FirstOrDefault()))
            .ToListAsync(cancellationToken);
}
