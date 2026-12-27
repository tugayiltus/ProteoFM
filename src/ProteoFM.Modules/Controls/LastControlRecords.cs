using System.Text.Json.Serialization;
using ProteoFM.Modules.Findings;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Controls;

/// <summary>The control procedure that the finished work asked for.</summary>
/// <param name="WorkOrderId">The work.</param>
/// <param name="FinishedAt">The moment of its finish. The event counts only for this one.</param>
/// <param name="ProcedureVersionId">What the control asks.</param>
public sealed record LastControlRequested(Guid WorkOrderId, DateTimeOffset FinishedAt, Guid ProcedureVersionId);

/// <summary>What a last control says. It is read from its inspection each time.</summary>
public enum LastControlState
{
    /// <summary>There is no result yet.</summary>
    Open,

    /// <summary>The inspection was handed in without a finding.</summary>
    Passed,

    /// <summary>The inspection left a finding. This stays so, also when the finding is closed later.</summary>
    Failed,

    /// <summary>The work went back or was cancelled before there was a result.</summary>
    Cancelled,
}

/// <param name="Version">The version that the person saw.</param>
/// <param name="AssigneeId">The membership of a technician of the facility who had no part in the work.</param>
public sealed record LastControlAssignment(
    [property: JsonRequired] int Version, [property: JsonRequired] Guid AssigneeId);

/// <summary>What a failed control found, and what was done about it.</summary>
/// <param name="CorrectiveWork">Empty when there is none, or when the reader may not know of it.</param>
/// <param name="Corrections">The newest first, with what keeps it from happening again.</param>
public sealed record LastControlFinding(
    Guid Id, string Title, FindingState State, InspectedWork? CorrectiveWork,
    IReadOnlyList<FindingCorrectionItem> Corrections);

/// <param name="Work">The finished work.</param>
/// <param name="FinishedAt">When it was finished.</param>
/// <param name="PreviousId">The failed control that this one repeats.</param>
/// <param name="Inspection">The filled form. Empty until somebody has the control.</param>
/// <param name="CanAssign">Whether the reader can say who makes it.</param>
public sealed record LastControlItem(
    Guid Id, LastControlState State, InspectedWork Work, Guid FacilityId, BoundProcedure Procedure,
    DateTimeOffset FinishedAt, Guid? PreviousId, InspectionItem? Inspection, IReadOnlyList<LastControlFinding> Findings,
    DateTimeOffset? CancelledAt, string? CancelReason, DateTimeOffset CreatedAt, bool CanAssign, int Version)
{
    /// <summary>The record is no guarantee that a law or a standard is met.</summary>
    public string Notice { get; } = ComplianceNotice.NoGuarantee;
}
