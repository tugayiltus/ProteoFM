using ProteoFM.Modules.Procedures;

namespace ProteoFM.Modules.Cleaning;

/// <summary>
/// The evidence of cleaning is a photo before the work and one after it. The procedure asks for both, so the ordinary rules of
/// the hand-in see to it that they are there.
/// </summary>
internal static class CleaningPhotos
{
    /// <summary>Whether each inspection with this version needs a photo at the start and one at the hand-over.</summary>
    public static bool AreAskedBy(CheckedProcedure procedure)
    {
        var phases = procedure.Definition.Sections.SelectMany(section => section.Fields).OfType<PhotoField>()
            .Where(field => field is { IsRequired: true, VisibleWhen: null }).Select(field => field.Phase).ToHashSet();
        return phases.Contains(ProcedurePhase.Start) && phases.Contains(ProcedurePhase.HandOver);
    }
}
