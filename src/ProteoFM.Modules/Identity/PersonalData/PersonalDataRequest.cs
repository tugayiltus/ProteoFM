using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Identity.PersonalData;

public enum PersonalDataRequestKind
{
    Correction,
    Deletion,
}

public enum PersonalDataRequestStatus
{
    Open,
    Approved,
    Rejected,
}

/// <summary>How the person proved who they are before the request was stored.</summary>
public enum IdentityConfirmation
{
    /// <summary>The local password, and the second factor if there is one.</summary>
    Password,

    /// <summary>A sign-in at the identity provider of the organization a short time before.</summary>
    ProviderSignIn,
}

/// <summary>
/// A person asks one organization to correct or to delete the own data. Storing it changes no other data. The
/// organization decides, and only an approved deletion clears something.
/// </summary>
public sealed class PersonalDataRequest : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid UserId { get; init; }

    public required PersonalDataRequestKind Kind { get; init; }

    /// <summary>The words of the person. Empty again once the personal data is cleared.</summary>
    public string? Details { get; set; }

    /// <summary>A copy, because the person can read the request after leaving but the organization no longer.</summary>
    public required string OrganizationName { get; init; }

    public required IdentityConfirmation Confirmation { get; init; }

    public PersonalDataRequestStatus Status { get; set; } = PersonalDataRequestStatus.Open;

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? DecidedAt { get; set; }

    /// <summary>The account of the member who decided.</summary>
    public Guid? DecidedBy { get; set; }

    public string? Reason { get; set; }

    /// <summary>When an approved deletion cleared the personal fields of this organization.</summary>
    public DateTimeOffset? ClearedAt { get; set; }

    public int Version { get; set; } = 1;
}
