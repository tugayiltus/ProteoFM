using System.Globalization;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Trials;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>A request of the portal or a piece of work. An approved request stays the same record.</summary>
public sealed class WorkOrder : ITenantOwned, ISampleMarked, IAssignableWork
{
    /// <summary>What the audit log calls it.</summary>
    public const string Subject = "work_order";

    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>The year of the number, in the time zone of the organization.</summary>
    public required int Year { get; init; }

    /// <summary>The count within the year.</summary>
    public required int Sequence { get; init; }

    /// <summary>What people call it.</summary>
    public string Number => NumberOf(Year, Sequence);

    internal static string NumberOf(int year, int sequence) =>
        string.Create(CultureInfo.InvariantCulture, $"{year}-{sequence:D5}");

    /// <summary>True when somebody asked for it in the portal. It stays true after the approval.</summary>
    public required bool IsRequest { get; init; }

    /// <summary>The source, when a rule made this work.</summary>
    public Guid? RecursFromId { get; init; }

    /// <summary>The template that filled the work. Its links say what opens after a failed step.</summary>
    public Guid? TemplateId { get; set; }

    /// <summary>The published version whose questions the work asks. A newer version does not change it.</summary>
    public Guid? ProcedureVersionId { get; set; }

    /// <summary>The published field rules of its type when it was created. Null when the type had none.</summary>
    public Guid? FieldRuleVersionId { get; set; }

    public required WorkOrderStatus Status { get; set; }

    public required Guid FacilityId { get; init; }

    public Guid? LocationId { get; set; }

    public Guid? AssetId { get; set; }

    /// <summary>Set for every request.</summary>
    public Guid? CategoryId { get; set; }

    public required Guid WorkTypeId { get; set; }

    public required WorkPriority Priority { get; set; }

    public required string Title { get; set; }

    public required string Description { get; set; }

    public DateTimeOffset? DueAt { get; set; }

    public int? EstimateMinutes { get; set; }

    /// <summary>When the assigned person, or else the planner, is reminded.</summary>
    public DateTimeOffset? RemindAt { get; set; }

    /// <summary>When the worker handled that reminder. A new time clears it.</summary>
    public DateTimeOffset? RemindedAt { get; set; }

    /// <summary>The member who does the work.</summary>
    public Guid? AssigneeId { get; set; }

    /// <summary>The queue. It is a team or a department, never both.</summary>
    public Guid? TeamId { get; set; }

    public Guid? DepartmentId { get; set; }

    /// <summary>The user who asked for it or planned it.</summary>
    public required Guid CreatedBy { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>When a request was approved or rejected.</summary>
    public DateTimeOffset? DecidedAt { get; set; }

    /// <summary>What the requester reads about the decision.</summary>
    public string? RequesterMessage { get; set; }

    /// <summary>Only for people who see the work. The portal never shows it.</summary>
    public string? InternalNote { get; set; }

    public string? CancelReason { get; set; }

    /// <summary>Why the work rests. Empty again when it goes on.</summary>
    public HoldReason? HoldReason { get; set; }

    public string? HoldNote { get; set; }

    /// <summary>
    /// When the present round of work began: with the first start, a return or a reopening. Older evidence stays and
    /// does not count again.
    /// </summary>
    public DateTimeOffset? RoundStartedAt { get; set; }

    /// <summary>What was done, in the words of the person who delivered the work.</summary>
    public string? Solution { get; set; }

    public Guid? ClosureCodeId { get; set; }

    /// <summary>The user who delivered the work last.</summary>
    public Guid? SubmittedBy { get; set; }

    public DateTimeOffset? SubmittedAt { get; set; }

    /// <summary>Why the work was returned or reopened. Empty again with the next delivery.</summary>
    public string? ReviewNote { get; set; }

    /// <summary>When postponed work comes back. Set exactly while the work is postponed.</summary>
    public DateTimeOffset? PostponedUntil { get; set; }

    /// <summary>Set exactly while the work is closed.</summary>
    public DateTimeOffset? ClosedAt { get; set; }

    /// <inheritdoc />
    public Guid? SampleSetId { get; init; }

    public int Version { get; set; } = 1;
}
