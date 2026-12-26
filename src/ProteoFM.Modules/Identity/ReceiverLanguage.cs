using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

/// <summary>
/// The language of the person who receives something. It is read for each delivery inside the tenant session, and never
/// taken from the person who caused the delivery.
/// </summary>
internal static class ReceiverLanguage
{
    /// <summary>The saved choice of a member, or else the language of the organization.</summary>
    public static async Task<string> ReadLanguageAsync(
        this ProteoDbContext context, Guid userId, CancellationToken cancellationToken)
    {
        var saved = await context.MemberProfiles.Where(profile => profile.UserId == userId)
            .Select(profile => profile.Locale).SingleOrDefaultAsync(cancellationToken);
        var organization = await context.Tenants.Select(tenant => tenant.DefaultLocale).SingleAsync(cancellationToken);
        return Languages.Choose(saved, organization);
    }
}
