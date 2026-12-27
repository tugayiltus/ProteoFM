using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Workforce;

/// <param name="WorkTypeIds">The kinds of work that need the skill.</param>
/// <param name="NeedsQualification">Whether a valid qualification has to prove the skill.</param>
public sealed record NewSkill(string Name, IReadOnlyList<Guid> WorkTypeIds, bool NeedsQualification = false);

/// <param name="NeedsQualification">Left out: as before.</param>
public sealed record SkillChange(
    [property: JsonRequired] int Version, string Name, IReadOnlyList<Guid> WorkTypeIds,
    [property: JsonRequired] bool IsActive, bool? NeedsQualification = null);

public sealed record SkillItem(
    Guid Id, string Name, IReadOnlyList<Guid> WorkTypeIds, bool IsActive, int Version, bool NeedsQualification);

/// <summary>Keeps the skills of the organization and the kinds of work that need them.</summary>
public sealed class SkillService(
    ProteoDbContext context, OrganizationAccess access, IdempotencyGuard idempotency, EventRecorder events,
    TimeProvider clock)
{
    private const string Subject = "skill";

    public Task<Page<SkillItem>> ListAsync(
        ActiveSession active, bool? isActive, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageWorkOrders, async (_, token) =>
        {
            var rows = context.Skills.AsNoTracking().Where(row => isActive == null || row.IsActive == isActive);
            var found = await rows.OrderByText(row => row.Name, active.Language).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<SkillItem>([.. found.Select(Describe)], await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<SkillItem> CreateAsync(
        ActiveSession active, NewSkill request, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(request);
        return WriteAsync(active, request.Name, request.WorkTypeIds, key, collection, _ =>
        {
            var skill = new Skill
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                Name = request.Name.Trim(),
                WorkTypeIds = [.. request.WorkTypeIds.Distinct()],
                NeedsQualification = request.NeedsQualification,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(skill);
            events.Audit("skill.created", Subject, skill.Id, active.UserId);
            return Task.FromResult(skill);
        }, cancellationToken);
    }

    public Task<SkillItem> ChangeAsync(
        ActiveSession active, Guid id, SkillChange change, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(change);
        return WriteAsync(active, change.Name, change.WorkTypeIds, key, collection, async token =>
        {
            var skill = await context.Skills.SingleOrDefaultAsync(row => row.Id == id, token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            if (skill.Version != change.Version)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            skill.Name = change.Name.Trim();
            skill.WorkTypeIds = [.. change.WorkTypeIds.Distinct()];
            skill.IsActive = change.IsActive;
            skill.NeedsQualification = change.NeedsQualification ?? skill.NeedsQualification;
            skill.Version++;
            events.Audit("skill.updated", Subject, id, active.UserId);
            return skill;
        }, cancellationToken);
    }

    internal static async Task RequireWorkTypesAsync(
        ProteoDbContext context, IReadOnlyCollection<Guid>? ids, CancellationToken cancellationToken)
    {
        if (ids is null || ids.Distinct().Count()
            != await context.WorkTypes.CountAsync(row => ids.Contains(row.Id), cancellationToken))
        {
            throw FieldChecks.NotSupported("workTypeIds");
        }
    }

    private static SkillItem Describe(Skill row) =>
        new(row.Id, row.Name, row.WorkTypeIds, row.IsActive, row.Version, row.NeedsQualification);

    private Task<SkillItem> WriteAsync(
        ActiveSession active, string? name, IReadOnlyList<Guid>? workTypeIds, WriteKey? key, string collection,
        Func<CancellationToken, Task<Skill>> change, CancellationToken cancellationToken)
    {
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("name", name, Lengths.Name);
        RejectedException.ThrowIfAny(errors);
        return access.ExecuteAsync(active, Permission.ManageCategories, async token =>
        {
            await idempotency.EnterAsync(key, token);
            await RequireWorkTypesAsync(context, workTypeIds, token);
            var skill = await change(token);
            idempotency.Complete(key, $"{collection}/{skill.Id}");
            await context.SaveOrRejectAsync("schedule.skill_name_taken", token);
            return Describe(skill);
        }, cancellationToken);
    }
}
