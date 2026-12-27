namespace ProteoFM.Modules.Identity.PersonalData;

/// <summary>A group of data that an approved deletion is about.</summary>
public enum PersonalDataField
{
    /// <summary>Name, address, language and time zone, as the organization sees them.</summary>
    Profile,

    /// <summary>Copies in invitations and join requests, the link to the identity provider, and the request's text.</summary>
    Copies,

    /// <summary>The account itself. It belongs to the person and not to the organization.</summary>
    Account,

    /// <summary>Work orders, comments, times, photos, reports, findings, controls, certificates, calibrations, the
    /// records of approvals and the movements of stock.</summary>
    WorkHistory,

    AuditTrail,
}

public enum PersonalDataFieldState
{
    Cleared,
    Pending,
    Kept,
}

public enum PersonalDataFieldReason
{
    /// <summary>The person still belongs to the organization, and work there needs a name.</summary>
    StillMember,

    /// <summary>The person has not closed the account, or it is still needed elsewhere.</summary>
    AccountInUse,

    /// <summary>Evidence of the work of everybody who took part. It shows a neutral name.</summary>
    WorkEvidence,

    /// <summary>Shows who decided what. It holds identifiers and no names.</summary>
    Traceability,
}

/// <param name="Field">What it is about.</param>
/// <param name="State">What happened to it.</param>
/// <param name="Reason">Why it is still there. Empty for a cleared field.</param>
public sealed record PersonalDataFieldItem(
    PersonalDataField Field, PersonalDataFieldState State, PersonalDataFieldReason? Reason);

internal static class PersonalDataFields
{
    /// <summary>Lists what an approved deletion cleared, and what is left and why. Other requests clear nothing.</summary>
    public static IReadOnlyList<PersonalDataFieldItem> Describe(PersonalDataRequest request, bool isAccountCleared)
    {
        if (request is not { Kind: PersonalDataRequestKind.Deletion, Status: PersonalDataRequestStatus.Approved })
        {
            return [];
        }

        return
        [
            Changing(PersonalDataField.Profile, request.ClearedAt is not null, PersonalDataFieldReason.StillMember),
            Changing(PersonalDataField.Copies, request.ClearedAt is not null, PersonalDataFieldReason.StillMember),
            Changing(PersonalDataField.Account, isAccountCleared, PersonalDataFieldReason.AccountInUse),
            new(PersonalDataField.WorkHistory, PersonalDataFieldState.Kept, PersonalDataFieldReason.WorkEvidence),
            new(PersonalDataField.AuditTrail, PersonalDataFieldState.Kept, PersonalDataFieldReason.Traceability),
        ];
    }

    private static PersonalDataFieldItem Changing(
        PersonalDataField field, bool isCleared, PersonalDataFieldReason reason) => isCleared
        ? new(field, PersonalDataFieldState.Cleared, null)
        : new(field, PersonalDataFieldState.Pending, reason);
}
