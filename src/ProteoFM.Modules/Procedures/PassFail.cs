namespace ProteoFM.Modules.Procedures;

/// <summary>The ready-made choice between passed and failed. It is an ordinary single choice with known options.</summary>
public static class PassFail
{
    public static readonly Guid PassedId = new("5a1f0c52-6f0e-4b0b-9a55-0d6b0f6f1a01");
    public static readonly Guid FailedId = new("5a1f0c52-6f0e-4b0b-9a55-0d6b0f6f1a02");

    /// <summary>The labels come from the caller, in the language of the procedure.</summary>
    public static SingleChoiceField Create(
        Guid id, ProcedurePhase phase, string label, string passedLabel, string failedLabel) => new()
        {
            Id = id,
            Phase = phase,
            Label = label,
            Options = [new ChoiceOption(PassedId, passedLabel), new ChoiceOption(FailedId, failedLabel)],
        };
}
