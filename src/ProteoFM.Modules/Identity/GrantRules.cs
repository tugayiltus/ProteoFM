using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

/// <summary>Checks grants that somebody wants to give, for members and for invitations alike.</summary>
internal static class GrantRules
{
    private const string Field = "grants";

    public static HashSet<Grant> Validate(IReadOnlyList<Grant>? grants)
    {
        if (grants is null || grants.Any(grant => grant is null || !Enum.IsDefined(grant.Role)))
        {
            throw FieldChecks.NotSupported(Field);
        }

        var wanted = grants.ToHashSet();
        return wanted.All(grant => grant.Role == Role.OrgAdmin == grant.FacilityId is null)
            ? wanted
            : throw new RejectedException(RejectionKind.Invalid, "member.grant_scope");
    }

    public static async Task RequireActiveFacilitiesAsync(
        this ProteoDbContext context, IEnumerable<Grant> grants, CancellationToken cancellationToken)
    {
        if (!await context.HaveActiveFacilitiesAsync(grants, cancellationToken))
        {
            throw FieldChecks.NotSupported(Field);
        }
    }

    public static async Task<bool> HaveActiveFacilitiesAsync(
        this ProteoDbContext context, IEnumerable<Grant> grants, CancellationToken cancellationToken)
    {
        var ids = grants.Select(grant => grant.FacilityId).OfType<Guid>().Distinct().ToArray();
        return await context.Facilities.CountAsync(row => ids.Contains(row.Id) && row.IsActive, cancellationToken)
            == ids.Length;
    }
}
