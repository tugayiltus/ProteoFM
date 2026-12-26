using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity;

/// <summary>
/// Stops every one-time link of an organization that was sent by mail or text message, and every code for a phone
/// number, for example after a restore. A copy of the data would otherwise accept one that was already used in the
/// original. Links that join an organization stay: they work many times, and an administrator decides about each request.
/// </summary>
public sealed class LinkInvalidator(ProteoDbContext context, ITenantSession session, EventRecorder events)
{
    /// <returns>The number of members and open invitations whose links no longer work.</returns>
    public async Task<int> InvalidateAllAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var (members, invitations) = await session.ExecuteAsync(new TenantScope(tenantId, null), async token =>
        {
            // The invitation stays open, so an administrator can send it again.
            var stopped = await context.Invitations.Where(row => row.CodeHash != null || row.PhoneCodeHash != null)
                .ExecuteUpdateAsync(
                    row => row.SetProperty(item => item.CodeHash, (byte[]?)null)
                        .SetProperty(item => item.PhoneCodeHash, (byte[]?)null),
                    token);
            await context.JoinProofs.Where(row => row.CodeHash != null)
                .ExecuteUpdateAsync(row => row.SetProperty(item => item.CodeHash, (byte[]?)null), token);
            // The rows stay, because the limits of text messages count them.
            await context.PhoneCodes.Where(row => row.CodeHash != null)
                .ExecuteUpdateAsync(
                    row => row.SetProperty(item => item.CodeHash, (byte[]?)null)
                        .SetProperty(item => item.CodeKey, (byte[]?)null),
                    token);
            events.Audit("links.invalidated", "tenant", tenantId, actorUserId: null);
            await context.SaveChangesAsync(token);
            return (await context.Memberships.Select(row => row.UserId).ToListAsync(token), stopped);
        }, cancellationToken);

        // The links of an account carry its security stamp. Only the person's own scope reaches the account.
        foreach (var userId in members)
        {
            await session.ExecuteAsync(
                new TenantScope(tenantId, userId),
                token => context.Users.Where(user => user.Id == userId).ExecuteUpdateAsync(
                    user => user.SetProperty(item => item.SecurityStamp, $"{Guid.NewGuid():N}")
                        .SetProperty(item => item.ConcurrencyStamp, $"{Guid.NewGuid():N}"),
                    token),
                cancellationToken);
        }

        return members.Count + invitations;
    }

    /// <summary>
    /// Forgets every registration that has not opened an organization yet, with its link and its waiting mail. It belongs
    /// to no organization, and row level security hides it from the owner of the table, so it is not a DELETE.
    /// </summary>
    public Task ForgetRegistrationsAsync(CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync($"TRUNCATE identity.registrations", cancellationToken);
}
