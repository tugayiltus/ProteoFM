using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Identity;

public enum AuthProviderKind
{
    Ldap,
    Oidc,
}

/// <summary>One directory or OpenID Connect connection of a tenant.</summary>
public sealed class AuthProvider : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required AuthProviderKind Kind { get; init; }

    public required string Name { get; set; }

    /// <summary>The verified issuer, or the stable identifier of the directory.</summary>
    public required string AuthorityKey { get; set; }

    /// <summary>Typed settings as JSON, without secrets.</summary>
    public required string Settings { get; set; }

    public byte[]? ProtectedSecret { get; set; }

    public bool IsEnabled { get; set; }

    /// <summary>Increases with every configuration change.</summary>
    public int Revision { get; set; } = 1;

    /// <summary>The revision that passed its connection test. Another revision cannot be enabled.</summary>
    public int? TestedRevision { get; set; }

    public DateTimeOffset? LastSuccessAt { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }
}

/// <summary>Routes a verified e-mail domain to a provider inside one tenant.</summary>
public sealed class AuthProviderDomain : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required string Domain { get; init; }

    public required Guid ProviderId { get; init; }

    public bool IsDefault { get; set; }

    public DateTimeOffset? VerifiedAt { get; set; }
}

/// <summary>A person as known by one external authority.</summary>
public sealed class ExternalIdentity : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid UserId { get; init; }

    public required Guid ProviderId { get; init; }

    public required string AuthorityKey { get; init; }

    public required string SubjectId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}

/// <summary>Somebody who proved an identity that belongs to no member yet. An administrator decides who it is.</summary>
public sealed class IdentityLinkRequest : ITenantOwned
{
    public const int MaxTextLength = 320;

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid ProviderId { get; init; }

    public required string AuthorityKey { get; init; }

    public required string SubjectId { get; init; }

    /// <summary>What the provider says. It helps the administrator and never links anything by itself.</summary>
    public string? Email { get; init; }

    public string? DisplayName { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }
}
