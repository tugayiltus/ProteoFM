using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Organizations;

public sealed record TenantBootstrapRequest(
    string Slug, string Name, string FacilityCode, string FacilityName, string AdminEmail, string AdminName,
    string Locale, string TimeZone);

public enum TenantBootstrapOutcome
{
    Created,
    AlreadyExists,
    AccountExists,
    InvalidAccount,
}

public sealed record TenantBootstrapResult(TenantBootstrapOutcome Outcome, string? Reason = null);

/// <summary>Creates an organization, its first facility and its local emergency administrator together.</summary>
public sealed class TenantBootstrapper(
    ProteoDbContext context, ITenantSession session, UserManager<User> users, TimeProvider clock)
{
    public async Task<TenantBootstrapResult> CreateAsync(
        TenantBootstrapRequest request, string password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = Guid.CreateVersion7();
        var userId = Guid.CreateVersion7();
        return await session.ExecuteAsync(new TenantScope(tenantId, userId), async token =>
        {
            // Runs for the same slug wait here, so the second one sees the first one's tenant.
            await context.Database.ExecuteSqlAsync(
                $"SELECT pg_advisory_xact_lock(hashtextextended({"create-tenant:" + request.Slug}, 0))", token);
            if (await context.Tenants.AnyAsync(tenant => tenant.Slug == request.Slug, token))
            {
                return new TenantBootstrapResult(TenantBootstrapOutcome.AlreadyExists);
            }

            var userName = users.NormalizeName(request.AdminEmail) ?? string.Empty;
            await context.Database.ExecuteSqlAsync($"SELECT set_config('app.user_name', {userName}, true)", token);
            if (await context.Users.AnyAsync(user => user.NormalizedUserName == userName, token))
            {
                return new TenantBootstrapResult(TenantBootstrapOutcome.AccountExists);
            }

            var now = clock.GetUtcNow();
            var admin = new User
            {
                Id = userId,
                UserName = request.AdminEmail,
                Email = request.AdminEmail,
                EmailConfirmed = true,
                DisplayName = request.AdminName,
                CreatedAt = now,
            };
            var created = await users.CreateAsync(admin, password);
            if (!created.Succeeded)
            {
                return new TenantBootstrapResult(
                    TenantBootstrapOutcome.InvalidAccount, string.Join(", ", created.Errors.Select(error => error.Code)));
            }

            AddTenant(request, tenantId, userId, now);
            await context.SaveChangesAsync(token);
            return new TenantBootstrapResult(TenantBootstrapOutcome.Created);
        }, cancellationToken);
    }

    private void AddTenant(TenantBootstrapRequest request, Guid tenantId, Guid userId, DateTimeOffset now)
    {
        var membershipId = Guid.CreateVersion7();
        context.Add(new Tenant
        {
            Id = tenantId,
            Slug = request.Slug,
            Name = request.Name,
            DefaultLocale = request.Locale,
            TimeZone = request.TimeZone,
            CreatedAt = now,
        });
        context.Add(new Facility
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            Code = request.FacilityCode,
            Name = request.FacilityName,
            TimeZone = request.TimeZone,
            CreatedAt = now,
        });
        context.Add(new Membership
        {
            Id = membershipId,
            TenantId = tenantId,
            UserId = userId,
            IsEmergencyAdmin = true,
            CreatedAt = now,
        });
        context.Add(new RoleAssignment
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            MembershipId = membershipId,
            Role = Role.OrgAdmin,
            CreatedAt = now,
        });
        context.AddRange(WorkType.SystemKeys.Select(key => new WorkType
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            Key = key,
            CreatedAt = now,
        }));
        context.Add(new AuditEvent
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            Action = "tenant.created",
            SubjectType = "tenant",
            SubjectId = tenantId,
            OccurredAt = now,
        });
    }
}
