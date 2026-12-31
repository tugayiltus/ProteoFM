using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Files;

/// <summary>What a file belongs to. It decides who may see it.</summary>
public enum FilePurpose
{
    Asset,
    Logo,
    Request,
    Work,
    Location,

    /// <summary>Explains the work of a procedure. Which procedures have it stands in <see cref="Procedures.ProcedureFile"/>.</summary>
    Procedure,

    /// <summary>Evidence of an inspection. Which answer it belongs to stands in <see cref="Inspections.InspectionEvidence"/>.</summary>
    Inspection,

    /// <summary>
    /// An answer for a request that does not exist yet. Only the person who sent it can use it. With the request it becomes
    /// one of <see cref="Request"/>.
    /// </summary>
    Answer,

    /// <summary>The paper of a certificate. Which version has it stands in <see cref="Controls.CertificateVersion"/>.</summary>
    Certificate,

    /// <summary>A photo that tells a part apart from similar ones.</summary>
    Part,

    /// <summary>The scan of a document of a vendor. The document names it.</summary>
    Vendor,

    /// <summary>Proves the skill of a person. Which one stands in <see cref="Workforce.Qualification"/>.</summary>
    Qualification,

    /// <summary>
    /// For a message that is not written yet. Only the person who sent it can use it. With the message it becomes one of
    /// <see cref="Message"/>.
    /// </summary>
    MessageDraft,

    /// <summary>Belongs to a message. Whoever takes part in the conversation at this moment sees it.</summary>
    Message,

    /// <summary>
    /// Evidence of a security incident. Which one it belongs to stands in <see cref="Security.SecurityIncidentFile"/>.
    /// </summary>
    Incident,

    /// <summary>
    /// A paper of an environmental obligation. Which one it belongs to stands in
    /// <see cref="EnvironmentDuties.EnvironmentDocument"/>.
    /// </summary>
    Environment,

    /// <summary>
    /// The voice of a person for a request. Its words and the request stand in <see cref="Assistance.Transcript"/>.
    /// </summary>
    Recording,

    /// <summary>
    /// A picture that somebody wants a draft of work for. Whoever sees the suggestion sees it. With the approval it becomes
    /// one of <see cref="Request"/>.
    /// </summary>
    Suggestion,

    /// <summary>The PDF of a manual of a manufacturer. Which edition has it stands in <see cref="Manuals.Manual"/>.</summary>
    Manual,
}

/// <summary>What is known about the content of a file. Only a clean one is given to anybody.</summary>
public enum FileScanState
{
    /// <summary>Nobody has looked at it yet.</summary>
    Waiting,

    Clean,

    /// <summary>Something harmful was found. The content stays in quarantine for a while and is then deleted.</summary>
    Refused,

    /// <summary>The last look could not be finished. It is tried again.</summary>
    Failed,

    /// <summary>
    /// The scanner cannot see all of the content, for example behind a password. Nobody can open it, and it is not tried
    /// again. It stays until somebody deletes it, because nothing harmful is known about it.
    /// </summary>
    Uncheckable,
}

/// <summary>Describes a file. Its content is in the object store.</summary>
public sealed class StoredFile : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required FilePurpose Purpose { get; init; }

    /// <summary>Set exactly when the purpose is an asset.</summary>
    public Guid? AssetId { get; init; }

    /// <summary>Set exactly when the purpose is a part.</summary>
    public Guid? PartId { get; init; }

    /// <summary>Set exactly when the purpose is a request or work.</summary>
    public Guid? WorkOrderId { get; init; }

    /// <summary>The building, floor or area. For the purpose location exactly this or the facility is set.</summary>
    public Guid? LocationId { get; init; }

    /// <summary>The facility that has the file itself, when it belongs to no location inside.</summary>
    public Guid? OwnerFacilityId { get; init; }

    /// <summary>Set exactly when the purpose is a message.</summary>
    public Guid? MessageId { get; init; }

    public required string Name { get; init; }

    public required string ContentType { get; init; }

    /// <summary>The bytes that are stored, which are not those that were sent when the file is an image.</summary>
    public required long Size { get; init; }

    /// <summary>The bytes of the preview. Nothing for a document, and for an image from before this was written down.</summary>
    public long? PreviewSize { get; init; }

    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public FileScanState ScanState { get; set; }

    /// <summary>How often a scan was begun. It also tells two scans of one file apart.</summary>
    public int ScanAttempts { get; set; }

    /// <summary>
    /// When the worker has to do something: the next scan, or the end of the quarantine. Null exactly when the file is
    /// clean.
    /// </summary>
    public DateTimeOffset? ActionDueAt { get; set; }

    public DateTimeOffset? ScannedAt { get; set; }
}
