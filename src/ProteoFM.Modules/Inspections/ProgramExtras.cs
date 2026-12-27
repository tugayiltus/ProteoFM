using ProteoFM.Modules.Cleaning;
using ProteoFM.Modules.Security;

namespace ProteoFM.Modules.Inspections;

/// <summary>What a program of another kind says besides. A program of inspections has nothing of it.</summary>
internal sealed record ProgramExtras(CleaningTerms? Cleaning = null, PatrolTerms? Patrol = null)
{
    public static ProgramExtras None { get; } = new();

    public void Validate(InspectionProgramTerms terms)
    {
        Cleaning?.Validate(terms);
        Patrol?.Validate(terms);
    }
}
