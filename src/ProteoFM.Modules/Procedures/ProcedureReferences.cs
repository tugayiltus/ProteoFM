using System.Collections.Immutable;
using ProteoFM.Modules.Files;

namespace ProteoFM.Modules.Procedures;

/// <summary>What the check at the moment of publishing has to know about a file.</summary>
public sealed record KnownFile(string ContentType, FileScanState ScanState);

/// <summary>What is there of everything that a definition refers to.</summary>
/// <param name="Files">The files that the procedure has. One of another procedure is not among them.</param>
/// <param name="MemberIds">The active members.</param>
/// <param name="AssetIds">The assets in use.</param>
public sealed record KnownReferences(
    IReadOnlyDictionary<Guid, KnownFile> Files, IReadOnlySet<Guid> MemberIds, IReadOnlySet<Guid> AssetIds)
{
    /// <summary>The published procedures in use.</summary>
    public IReadOnlySet<Guid> ProcedureIds { get; init; } = new HashSet<Guid>();

    public static KnownReferences None { get; } =
        new(new Dictionary<Guid, KnownFile>(), new HashSet<Guid>(), new HashSet<Guid>());
}

/// <summary>Collects what a definition refers to outside of itself.</summary>
public static class ProcedureReferences
{
    public static ImmutableArray<Guid> FileIds(ProcedureDefinition definition) =>
        [.. FieldsOf(definition).SelectMany(FilesOf).Select(file => file.Id).Distinct()];

    internal static ImmutableArray<Guid> MemberIds(ProcedureDefinition definition) =>
        [.. FieldsOf(definition).Select(field => field.ResponsibleId).OfType<Guid>().Distinct()];

    internal static ImmutableArray<Guid> AssetIds(ProcedureDefinition definition) =>
        [.. FieldsOf(definition).Select(field => field.AssetId).OfType<Guid>().Distinct()];

    internal static IEnumerable<ProcedureField> FieldsOf(ProcedureDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.Sections.Present().SelectMany(section => section.Fields.Present());
    }

    /// <summary>The files of one field, each with the kind that it needs.</summary>
    internal static IEnumerable<(Guid Id, Func<string, bool> Fits)> FilesOf(ProcedureField field)
    {
        if (field is PictureField picture)
        {
            yield return (picture.FileId, FileKinds.IsImage);
        }

        if (field.DocumentId is { } document)
        {
            yield return (document, contentType => contentType == FileKinds.Pdf);
        }

        if (field.VideoId is { } video)
        {
            yield return (video, contentType => contentType == FileKinds.Video);
        }
    }
}
