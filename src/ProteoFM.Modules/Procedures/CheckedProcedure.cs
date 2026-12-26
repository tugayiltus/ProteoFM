using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;

namespace ProteoFM.Modules.Procedures;

/// <summary>A definition without faults. There is no other way to get one, so whoever holds it need not check again.</summary>
public sealed class CheckedProcedure
{
    private CheckedProcedure(ProcedureDefinition definition) => Definition = definition;

    public ProcedureDefinition Definition { get; }

    /// <param name="definition">A draft, or a published version that was read from the storage.</param>
    /// <param name="procedure">The checked procedure when there is no fault.</param>
    /// <param name="faults">Every fault.</param>
    public static bool TryCreate(
        ProcedureDefinition definition,
        [NotNullWhen(true)] out CheckedProcedure? procedure,
        out ImmutableArray<ProcedureFault> faults)
    {
        faults = ProcedureCheck.FindFaults(definition);
        procedure = faults.IsEmpty ? new CheckedProcedure(definition) : null;
        return procedure is not null;
    }
}

/// <summary>A published version. Nothing in it can change; another content is another version.</summary>
public sealed class ProcedureVersion
{
    public ProcedureVersion(Guid procedureId, int number, CheckedProcedure procedure)
    {
        ArgumentNullException.ThrowIfNull(procedure);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);
        ProcedureId = procedureId;
        Number = number;
        Procedure = procedure;
    }

    public Guid ProcedureId { get; }

    /// <summary>1, 2, 3 and so on for one procedure.</summary>
    public int Number { get; }

    public CheckedProcedure Procedure { get; }
}
