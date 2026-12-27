using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.WorkPermits;

namespace ProteoFM.Modules.Organizations;

/// <summary>What a new organization begins with, whoever creates it.</summary>
/// <param name="FounderUserId">The first administrator. The account exists already in the running transaction.</param>
internal sealed record TenantStart(
    Guid TenantId, Guid FounderUserId, string Slug, string Name, string FacilityCode, string FacilityName, string Locale,
    string TimeZone);

/// <summary>The one place with the starting rules of an organization. The caller saves.</summary>
internal static class TenantStarter
{
    public static Tenant AddTenant(this ProteoDbContext context, TenantStart start, DateTimeOffset now)
    {
        var tenant = new Tenant
        {
            Id = start.TenantId,
            Slug = start.Slug,
            Name = start.Name,
            DefaultLocale = start.Locale,
            TimeZone = start.TimeZone,
            CreatedAt = now,
        };
        context.Add(tenant);
        return tenant;
    }

    /// <summary>Adds the first site, the administrator, the default work types and the audit entry.</summary>
    /// <param name="context">The database.</param>
    /// <param name="start">The values of the organization.</param>
    /// <param name="now">The time of the opening.</param>
    /// <param name="actorUserId">Who opened it, or null for the operator.</param>
    public static void AddFoundation(
        this ProteoDbContext context, TenantStart start, DateTimeOffset now, Guid? actorUserId)
    {
        var membershipId = Guid.CreateVersion7();
        context.Add(new Facility
        {
            Id = Guid.CreateVersion7(),
            TenantId = start.TenantId,
            Code = start.FacilityCode,
            Name = start.FacilityName,
            TimeZone = start.TimeZone,
            CreatedAt = now,
        });
        context.Add(new Membership
        {
            Id = membershipId,
            TenantId = start.TenantId,
            UserId = start.FounderUserId,
            IsEmergencyAdmin = true,
            CreatedAt = now,
        });
        context.Add(new RoleAssignment
        {
            Id = Guid.CreateVersion7(),
            TenantId = start.TenantId,
            MembershipId = membershipId,
            Role = Role.OrgAdmin,
            CreatedAt = now,
        });
        context.AddRange(WorkType.SystemKeys.Select(key => new WorkType
        {
            Id = Guid.CreateVersion7(),
            TenantId = start.TenantId,
            Key = key,
            CreatedAt = now,
        }));
        context.AddRange(WorkPermitType.SystemKeys.Select(key => new WorkPermitType
        {
            Id = Guid.CreateVersion7(),
            TenantId = start.TenantId,
            Key = key,
            CreatedAt = now,
        }));
        context.Add(new AuditEvent
        {
            Id = Guid.CreateVersion7(),
            TenantId = start.TenantId,
            ActorUserId = actorUserId,
            Action = "tenant.created",
            SubjectType = "tenant",
            SubjectId = start.TenantId,
            OccurredAt = now,
        });
    }
}
