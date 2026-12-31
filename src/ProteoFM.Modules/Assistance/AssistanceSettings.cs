using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Assistance;

/// <summary>
/// What the organization lets a server outside this installation do (ADR-0080). Without a record nothing leaves it. Writing
/// out speech and drafting work are two decisions, because a recording says more than a text.
/// </summary>
public sealed class AssistanceSettings : ITenantOwned
{
    public required Guid TenantId { get; init; }

    /// <summary>Whether recordings go to the server that writes them out.</summary>
    public bool Transcribes { get; set; }

    public string? TranscriptionAddress { get; set; }

    /// <summary>Encrypted with <see cref="AssistanceSecrets"/>.</summary>
    public byte[]? TranscriptionKey { get; set; }

    /// <summary>Whether texts and pictures go to the server that drafts work.</summary>
    public bool Drafts { get; set; }

    /// <summary>Whether counted facts go to the same server for possible explanations (ADR-0085).</summary>
    public bool Explains { get; set; }

    public string? DraftingAddress { get; set; }

    /// <summary>Encrypted with <see cref="AssistanceSecrets"/>.</summary>
    public byte[]? DraftingKey { get; set; }

    /// <summary>
    /// Whether the manual of a manufacturer goes to the server for drafts, for steps with their page and quote (ADR-0086). It
    /// is a decision of its own, because the manual belongs to somebody else.
    /// </summary>
    public bool SuggestsSteps { get; set; }

    /// <summary>Whether the servers may see what is sensitive, or what nobody has put into a category yet.</summary>
    public bool SendsSensitive { get; set; }

    public int Version { get; set; } = 1;
}
