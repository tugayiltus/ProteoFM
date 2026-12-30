using Microsoft.EntityFrameworkCore;

namespace ProteoFM.Modules.Data;

/// <summary>The only way to reach tenant data: one transaction, one tenant, one person.</summary>
public interface ITenantSession
{
    Task<T> ExecuteAsync<T>(
        TenantScope scope, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);

    /// <summary>
    /// Like <see cref="ExecuteAsync"/>, and work of the same person in the same organization that starts meanwhile
    /// joins the transaction. All of it is stored, or nothing.
    /// </summary>
    Task<T> ExecuteTogetherAsync<T>(
        TenantScope scope, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);

    /// <summary>Continues the running transaction in another organization of the same person.</summary>
    Task MoveToAsync(Guid tenantId, CancellationToken cancellationToken);

    /// <summary>Works with the one row that a caller can name before the tenant is known.</summary>
    Task<T> LookUpAsync<T>(LookupKey key, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);
}

/// <summary>What a caller knows before sign-in. A database policy opens exactly the matching row.</summary>
public sealed class LookupKey
{
    private LookupKey(string setting, string value) => (Setting, Value) = (setting, value);

    internal string Setting { get; }

    internal string Value { get; }

    public static LookupKey OrganizationSlug(string slug) => new("app.tenant_slug", slug);

    public static LookupKey ProviderId(Guid id) => new("app.provider_id", id.ToString());

    public static LookupKey SessionKeyHash(byte[] hash) => new("app.session_key_hash", Convert.ToHexString(hash));

    public static LookupKey InvitationCodeHash(byte[] hash) =>
        new("app.invitation_code_hash", Convert.ToHexString(hash));

    public static LookupKey InvitationPhoneCodeHash(byte[] hash) =>
        new("app.invitation_phone_code_hash", Convert.ToHexString(hash));

    public static LookupKey JoinCodeHash(byte[] hash) => new("app.join_code_hash", Convert.ToHexString(hash));

    public static LookupKey GuestCodeHash(byte[] hash) => new("app.guest_code_hash", Convert.ToHexString(hash));

    public static LookupKey ResultCodeHash(byte[] hash) => new("app.result_code_hash", Convert.ToHexString(hash));

    public static LookupKey GuestKeyHash(byte[] hash) => new("app.guest_key_hash", Convert.ToHexString(hash));

    public static LookupKey IntegrationKeyHash(byte[] hash) =>
        new("app.integration_key_hash", Convert.ToHexString(hash));

    public static LookupKey RegistrationAddress(string normalizedEmail) =>
        new("app.registration_address", normalizedEmail);

    public static LookupKey RegistrationCodeHash(byte[] hash) =>
        new("app.registration_code_hash", Convert.ToHexString(hash));

    public static LookupKey OnboardingKeyHash(byte[] hash) =>
        new("app.onboarding_key_hash", Convert.ToHexString(hash));

    /// <summary>Opens the invitations to one address. Only for the confirmed address of the calling person.</summary>
    internal static LookupKey InvitedAddress(string normalizedEmail) => new("app.invited_address", normalizedEmail);
}

public sealed class TenantSession(ProteoDbContext context, TenantContext current) : ITenantSession
{
    private bool takesOthersIn;

    public async Task<T> ExecuteAsync<T>(
        TenantScope scope, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(work);
        if (takesOthersIn && current.Current == scope)
        {
            return await work(cancellationToken);
        }

        if (current.Current is not null)
        {
            throw new InvalidOperationException("A tenant session is already open in this scope.");
        }

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await EnterAsync(scope, cancellationToken);
            var result = await work(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        finally
        {
            current.Current = null;
        }
    }

    public Task<T> ExecuteTogetherAsync<T>(
        TenantScope scope, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken) =>
        ExecuteAsync(scope, async token =>
        {
            takesOthersIn = true;
            try
            {
                return await work(token);
            }
            finally
            {
                takesOthersIn = false;
            }
        }, cancellationToken);

    public Task MoveToAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        if (current.Current is not { UserId: { } userId } || context.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException("Only a person with no unsaved changes can move to another organization.");
        }

        return EnterAsync(new TenantScope(tenantId, userId), cancellationToken);
    }

    public async Task<T> LookUpAsync<T>(
        LookupKey key, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(work);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await context.UseLookupAsync(key, cancellationToken);
        var result = await work(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private async Task EnterAsync(TenantScope scope, CancellationToken cancellationToken)
    {
        var tenantId = scope.TenantId.ToString();
        var userId = scope.UserId?.ToString() ?? string.Empty;
        var vendorId = scope.VendorId?.ToString() ?? string.Empty;

        // The third argument keeps the values inside this transaction, so a pooled connection forgets them.
        await context.Database.ExecuteSqlAsync(
            $"SELECT set_config('app.tenant_id', {tenantId}, true), set_config('app.user_id', {userId}, true), set_config('app.vendor_id', {vendorId}, true)",
            cancellationToken);
        current.Current = scope;
    }
}
