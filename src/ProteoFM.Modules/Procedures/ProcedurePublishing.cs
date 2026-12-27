using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using ProteoFM.Modules.Files;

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
    /// <param name="known">What is there of the files, persons and assets that the draft refers to.</param>
    /// <param name="version">The version when there is no fault.</param>
    /// <param name="faults">Every fault: first those of the definition, then those that only count for publishing.</param>
    public static bool TryPublish(
        Guid procedureId,
        int number,
        ProcedureDefinition definition,
        IReadOnlyCollection<string> storedContentTypes,
        KnownReferences known,
        [NotNullWhen(true)] out ProcedureVersion? version,
        out ImmutableArray<ProcedureFault> faults)
    {
        CheckedProcedure.TryCreate(definition, out var procedure, out var ownFaults);
        faults = AddFaults(definition, ownFaults, storedContentTypes, known, out _);
        version = procedure is not null && faults.IsEmpty ? new ProcedureVersion(procedureId, number, procedure) : null;
        return version is not null;
    }

    /// <summary>Says what keeps a draft from being published, and gives the text for the storage with it.</summary>
    /// <param name="definition">The draft.</param>
    /// <param name="storedContentTypes">The kinds of files that the storage takes.</param>
    /// <param name="known">What is there of the files, persons and assets that the draft refers to.</param>
    /// <param name="json">The text, or nothing when the draft cannot be stored at all.</param>
    public static ImmutableArray<ProcedureFault> FindFaults(
        ProcedureDefinition definition, IReadOnlyCollection<string> storedContentTypes, KnownReferences known,
        out string? json) =>
        AddFaults(definition, ProcedureCheck.FindFaults(definition), storedContentTypes, known, out json);

    private static ImmutableArray<ProcedureFault> AddFaults(
        ProcedureDefinition definition, ImmutableArray<ProcedureFault> ownFaults,
        IReadOnlyCollection<string> storedContentTypes, KnownReferences known, out string? json)
    {
        ArgumentNullException.ThrowIfNull(storedContentTypes);
        ArgumentNullException.ThrowIfNull(known);
        ProcedureJson.TryWrite(definition, ownFaults, out json, out var storageFaults);
        return
        [
            .. ownFaults.Concat(ContentTypeFaults(definition, storedContentTypes))
                .Concat(ProcedureReferences.FieldsOf(definition).SelectMany(field => ReferenceFaults(field, known)))
                .Concat(LastControlFaults(definition, known)).Concat(storageFaults).Distinct(),
        ];
    }

    private static IEnumerable<ProcedureFault> LastControlFaults(ProcedureDefinition definition, KnownReferences known)
    {
        if (definition.LastControlProcedureId is { } control && !known.ProcedureIds.Contains(control))
        {
            yield return new ProcedureFault(ProcedureFaultKind.UnknownLastControl);
        }
    }

    /// <summary>An empty id is a fault of the definition already.</summary>
    private static IEnumerable<ProcedureFault> ReferenceFaults(ProcedureField field, KnownReferences known)
    {
        foreach (var (id, fits) in ProcedureReferences.FilesOf(field).Where(file => file.Id != Guid.Empty))
        {
            if (!known.Files.TryGetValue(id, out var file))
            {
                yield return new ProcedureFault(ProcedureFaultKind.FileNotStored, field.Id);
                continue;
            }

            if (!fits(file.ContentType))
            {
                yield return new ProcedureFault(ProcedureFaultKind.WrongFileKind, field.Id);
            }

            if (file.ScanState != FileScanState.Clean)
            {
                yield return new ProcedureFault(ProcedureFaultKind.FileNotClean, field.Id);
            }
        }

        if (field.ResponsibleId is { } member && member != Guid.Empty && !known.MemberIds.Contains(member))
        {
            yield return new ProcedureFault(ProcedureFaultKind.UnknownPerson, field.Id);
        }

        if (field.AssetId is { } asset && asset != Guid.Empty && !known.AssetIds.Contains(asset))
        {
            yield return new ProcedureFault(ProcedureFaultKind.UnknownAsset, field.Id);
        }
    }

    private static IEnumerable<ProcedureFault> ContentTypeFaults(
        ProcedureDefinition definition, IReadOnlyCollection<string> storedContentTypes) =>
        ProcedureReferences.FieldsOf(definition)
            .OfType<MediaField>()
            .Where(field => field.ContentTypes.Present().Except(storedContentTypes, StringComparer.OrdinalIgnoreCase).Any())
            .Select(field => new ProcedureFault(ProcedureFaultKind.ContentTypeNotStored, field.Id));
}
