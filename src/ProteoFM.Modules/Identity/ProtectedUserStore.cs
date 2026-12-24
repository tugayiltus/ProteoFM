using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Identity;

/// <summary>
/// Encrypts authenticator keys and recovery codes. Identity stores them readable, so a copy of the
/// database would be enough to pass the second factor.
/// </summary>
public sealed class ProtectedUserStore(ProteoDbContext context, IDataProtectionProvider protection)
    : UserOnlyStore<User, ProteoDbContext, Guid>(context)
{
    private const string Purpose = "ProteoFM.UserTokens";

    public override Task SetTokenAsync(
        User user, string loginProvider, string name, string? value, CancellationToken cancellationToken) =>
        base.SetTokenAsync(
            user, loginProvider, name, value is null ? null : ProtectorOf(user).Protect(value), cancellationToken);

    public override async Task<string?> GetTokenAsync(
        User user, string loginProvider, string name, CancellationToken cancellationToken) =>
        await base.GetTokenAsync(user, loginProvider, name, cancellationToken) is { } value
            ? ProtectorOf(user).Unprotect(value)
            : null;

    // The person is part of the purpose, so a value copied to another account cannot be read there.
    private IDataProtector ProtectorOf(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return protection.CreateProtector(Purpose, user.Id.ToString());
    }
}
