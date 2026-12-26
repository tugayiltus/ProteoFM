using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

namespace ProteoFM.Modules.Procedures;

/// <summary>
/// The rules that count only at the moment of publishing. A published version is not held against them again, so a stricter
/// rule belongs here and not into <see cref="ProcedureCheck"/>.
/// </summary>
public static class ProcedurePublishing
{
    /// <param name="procedureId">The procedure.</param>
    /// <param name="number">The number of the new version.</param>
    /// <param name="definition">The draft.</param>
    /// <param name="storedContentTypes">The kinds of files that the storage takes. A field for another kind could never be answered.</param>
    /// <param name="version">The version when there is no fault.</param>
    /// <param name="faults">Every fault: first those of the definition, then those that only count for publishing.</param>
    public static bool TryPublish(
        Guid procedureId,
        int number,
        ProcedureDefinition definition,
        IReadOnlyCollection<string> storedContentTypes,
        [NotNullWhen(true)] out ProcedureVersion? version,
        out ImmutableArray<ProcedureFault> faults)
    {
        CheckedProcedure.TryCreate(definition, out var procedure, out var ownFaults);
        faults = AddFaults(definition, ownFaults, storedContentTypes, out _);
        version = procedure is not null && faults.IsEmpty ? new ProcedureVersion(procedureId, number, procedure) : null;
        return version is not null;
    }

    /// <summary>Says what keeps a draft from being published, and gives the text for the storage with it.</summary>
    /// <param name="definition">The draft.</param>
    /// <param name="storedContentTypes">The kinds of files that the storage takes.</param>
    /// <param name="json">The text, or nothing when the draft cannot be stored at all.</param>
    public static ImmutableArray<ProcedureFault> FindFaults(
        ProcedureDefinition definition, IReadOnlyCollection<string> storedContentTypes, out string? json) =>
        AddFaults(definition, ProcedureCheck.FindFaults(definition), storedContentTypes, out json);

    private static ImmutableArray<ProcedureFault> AddFaults(
        ProcedureDefinition definition, ImmutableArray<ProcedureFault> ownFaults,
        IReadOnlyCollection<string> storedContentTypes, out string? json)
    {
        ArgumentNullException.ThrowIfNull(storedContentTypes);
        ProcedureJson.TryWrite(definition, ownFaults, out json, out var storageFaults);
        return
        [
            .. ownFaults.Concat(ContentTypeFaults(definition, storedContentTypes)).Concat(PictureFaults(definition))
                .Concat(storageFaults).Distinct(),
        ];
    }

    private static IEnumerable<ProcedureFault> PictureFaults(ProcedureDefinition definition) =>
        definition.Sections.Present()
            .SelectMany(section => section.Fields.Present())
            .OfType<PictureField>()
            .Select(field => new ProcedureFault(ProcedureFaultKind.PictureNotStored, field.Id));

    private static IEnumerable<ProcedureFault> ContentTypeFaults(
        ProcedureDefinition definition, IReadOnlyCollection<string> storedContentTypes) =>
        definition.Sections.Present()
            .SelectMany(section => section.Fields.Present())
            .OfType<MediaField>()
            .Where(field => field.ContentTypes.Present().Except(storedContentTypes, StringComparer.OrdinalIgnoreCase).Any())
            .Select(field => new ProcedureFault(ProcedureFaultKind.ContentTypeNotStored, field.Id));
}
