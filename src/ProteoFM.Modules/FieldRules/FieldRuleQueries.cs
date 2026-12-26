using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.FieldRules;

internal static class FieldRuleQueries
{
    /// <summary>The version that new work of the type gets. The worker reads no other column of the versions.</summary>
    public static Task<Guid?> NewestFieldRulesAsync(
        this ProteoDbContext context, Guid workTypeId, CancellationToken cancellationToken) =>
        context.FieldRuleVersions.Where(row => row.WorkTypeId == workTypeId).OrderByDescending(row => row.Number)
            .Select(row => (Guid?)row.Id).FirstOrDefaultAsync(cancellationToken);
}
