using System.Text.Json.Serialization;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Inspections;

namespace ProteoFM.Modules.Quality;

/// <param name="Version">Zero until somebody sets the rule for the first time.</param>
public sealed record HoldRuleItem(
    AutomaticWork Trigger, Guid? BatchFieldId, Guid? ProductFieldId, string? IsolationTitle, int Version);

/// <param name="Version">The version that the person saw.</param>
/// <param name="BatchFieldId">A question for a text or a barcode in the newest version of the procedure.</param>
public sealed record HoldRuleChange(
    [property: JsonRequired] int Version, [property: JsonRequired] AutomaticWork Trigger,
    [property: JsonRequired] Guid BatchFieldId, string? IsolationTitle, Guid? ProductFieldId = null);

public enum QualityHoldState
{
    /// <summary>It waits for the quality decision.</summary>
    Open,
    Released,
    Rejected,
}

/// <summary>A batch in the quality queue.</summary>
/// <param name="IsolationWork">
/// The work that sets the batch apart. Its state says nothing about the hold. Empty when the reader may not see its type.
/// </param>
/// <param name="Isolation">Who confirmed that the batch stands apart. Empty until then.</param>
/// <param name="Decision">Empty as long as the hold is open.</param>
/// <param name="MayConfirmIsolation">Whether the reader can confirm the isolation now.</param>
/// <param name="MayDecide">Whether the reader can decide now. A release also needs the confirmed isolation.</param>
public sealed record QualityHoldItem(
    Guid Id, QualityHoldState State, Guid FacilityId, string FacilityName, string TimeZone, Guid InspectionId, string? Product,
    string? Batch, FindingWork? IsolationWork, DateTimeOffset OpenedAt, HoldIsolationItem? Isolation,
    HoldDecisionItem? Decision, bool MayConfirmIsolation, bool MayDecide);

public sealed record HoldIsolationItem(string Place, string? Note, string? ConfirmedByName, DateTimeOffset ConfirmedAt);

public sealed record HoldDecisionItem(HoldOutcome Outcome, string Reason, string? DecidedByName, DateTimeOffset DecidedAt);

/// <param name="Findings">The findings of the inspection with their corrective work.</param>
public sealed record QualityHoldDetails(QualityHoldItem Hold, IReadOnlyList<FindingItem> Findings)
{
    /// <summary>A released batch is a decision of a person. The application does not say that a product is safe.</summary>
    public string Notice { get; } = ResultNotice.NoSafetyDecision;
}

public sealed record QualityHoldFilter(QualityHoldState? State, Guid? FacilityId, Guid? InspectionId);

/// <param name="Place">Where the batch stands now.</param>
public sealed record HoldIsolationInput(string? Place, string? Note = null);

public sealed record HoldDecisionInput([property: JsonRequired] HoldOutcome Outcome, string? Reason);
