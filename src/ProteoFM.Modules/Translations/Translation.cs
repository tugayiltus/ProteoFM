using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Translations;

/// <summary>What can be read in another language. Messages and permit texts join here (ADR-0070).</summary>
public enum TranslationKind
{
    /// <summary>Title and description of a request or of work.</summary>
    Work,

    /// <summary>What was done, as the person who did the work wrote it.</summary>
    Report,

    Comment,

    /// <summary>Name, title and description of a template for work.</summary>
    Template,

    /// <summary>The title of the work that a notice is about. A notice keeps no text, so it shares the record of its work.</summary>
    Notice,

    /// <summary>A published procedure, one record for each part. It counts as a safety instruction.</summary>
    Instruction,
}

/// <summary>How a text came to the reader.</summary>
public enum TranslationState
{
    /// <summary>There is only the original.</summary>
    Original,

    /// <summary>Nobody has to do anything, or somebody has to approve it. The code says which.</summary>
    Waiting,

    Machine,

    Reviewed,

    /// <summary>It can be tried again.</summary>
    Failed,
}

public enum TranslationProviderKind
{
    /// <summary>A server that the organization runs itself, with the HTTP contract of LibreTranslate.</summary>
    LibreTranslate,
}

/// <summary>How an organization translates. Without a row nothing is translated.</summary>
public sealed class TranslationSettings : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public bool IsOn { get; set; }

    /// <summary>The language that people of the organization write in.</summary>
    public required string SourceLanguage { get; set; }

    public required List<string> TargetLanguages { get; set; }

    public required TranslationProviderKind Provider { get; set; }

    public string? Address { get; set; }

    /// <summary>Encrypted with <see cref="TranslationSecrets"/>.</summary>
    public byte[]? ProtectedKey { get; set; }

    /// <summary>Whether a person approves every translation. Instructions always need it.</summary>
    public bool NeedsReview { get; set; }

    /// <summary>Whether the provider may see sensitive work.</summary>
    public bool SendsSensitive { get; set; }

    public int Version { get; set; } = 1;
}

/// <summary>A published version of the glossary. Nobody can change it any more.</summary>
public sealed class TranslationGlossary : ITenantOwned
{
    public required Guid TenantId { get; init; }

    public required int Number { get; init; }

    /// <summary>The terms as JSON of <see cref="GlossaryTerm"/>.</summary>
    public required string Terms { get; init; }

    public required Guid PublishedBy { get; init; }

    public required DateTimeOffset PublishedAt { get; init; }
}

/// <summary>The translation of one exact text with one version of the glossary into one language.</summary>
public sealed class Translation : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required TranslationKind Kind { get; init; }

    public required Guid SourceId { get; init; }

    /// <summary>The section or field of a procedure, and the source itself for everything else.</summary>
    public required Guid PartId { get; init; }

    public required byte[] SourceHash { get; init; }

    public required string Language { get; init; }

    public required int GlossaryNumber { get; init; }

    /// <summary>Never <see cref="TranslationState.Original"/>.</summary>
    public required TranslationState State { get; set; }

    /// <summary>The translated fields as a JSON object. Set exactly for a machine or reviewed translation.</summary>
    public string? Texts { get; set; }

    /// <summary>Why it failed.</summary>
    public string? Code { get; set; }

    public Guid? ReviewedBy { get; set; }

    public DateTimeOffset? ReviewedAt { get; set; }

    public required DateTimeOffset CreatedAt { get; init; }

    public int Version { get; set; } = 1;
}
