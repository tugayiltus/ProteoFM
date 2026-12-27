using System.Text.Json;
using System.Text.Json.Serialization;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Automation;

/// <summary>
/// A rule of an organization and its only draft. What happens to work is in the <see cref="AutomationVersion"/> with the
/// published number (ADR-0065).
/// </summary>
public sealed class AutomationRule : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required string Name { get; set; }

    /// <summary>The draft as JSON of <see cref="RuleJson"/>.</summary>
    public required string Definition { get; set; }

    /// <summary>The newest version, or 0 before the first.</summary>
    public int PublishedNumber { get; set; }

    /// <summary>Whether the newest version runs.</summary>
    public bool IsActive { get; set; }

    public int Version { get; set; } = 1;

    public required DateTimeOffset CreatedAt { get; init; }
}

/// <summary>A rule as it was published. Nobody can change it any more.</summary>
public sealed class AutomationVersion : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid RuleId { get; init; }

    public required int Number { get; init; }

    public required string Name { get; init; }

    public required RuleTrigger Trigger { get; init; }

    /// <summary>The rule as JSON of <see cref="RuleJson"/>.</summary>
    public required string Definition { get; init; }

    /// <summary>The user in whose name it acts, with the rights that this person has at that moment.</summary>
    public required Guid PublishedBy { get; init; }

    public required DateTimeOffset PublishedAt { get; init; }
}

/// <summary>What one version did about one event. The database takes only one for both.</summary>
public sealed class RuleRun : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid VersionId { get; init; }

    /// <summary>The event of the outbox. It is gone before this record is.</summary>
    public required Guid EventId { get; init; }

    public required Guid WorkOrderId { get; init; }

    public required RuleOutcome Outcome { get; init; }

    /// <summary>Why nothing happened. Set exactly when the action was refused.</summary>
    public string? Code { get; init; }

    /// <summary>The follow-up work.</summary>
    public Guid? MadeWorkOrderId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
}

public enum RuleOutcome
{
    Done,
    Refused,
}

public enum RuleTrigger
{
    /// <summary>New work or a new request, whoever made it, but not a rule.</summary>
    WorkCreated,

    /// <summary>A person brought work into another state.</summary>
    StatusChanged,
}

public enum RuleActionKind
{
    Assign,
    Notify,
    FollowUp,
}

/// <summary>When a rule runs, for which work, and what it does.</summary>
public sealed record RuleDefinition(
    [property: JsonRequired] RuleTrigger Trigger, [property: JsonRequired] RuleCondition Condition,
    [property: JsonRequired] RuleAction Action);

/// <summary>What the work has to be like. An empty value does not matter.</summary>
/// <param name="FacilityId">The site.</param>
/// <param name="WorkTypeId">The kind of work.</param>
/// <param name="CategoryId">Exactly this category, not the ones below it.</param>
/// <param name="Priority">The priority.</param>
/// <param name="Status">The state that the work came into. Only for a change of the state.</param>
/// <param name="IsRequest">True for what somebody asked for in the portal.</param>
public sealed record RuleCondition(
    Guid? FacilityId = null, Guid? WorkTypeId = null, Guid? CategoryId = null, WorkPriority? Priority = null,
    WorkOrderStatus? Status = null, bool? IsRequest = null);

/// <summary>The one thing that the rule does. Exactly the part of its kind is set.</summary>
/// <param name="Kind">Which of them.</param>
/// <param name="Target">Who gets the work.</param>
/// <param name="Recipients">Who is told about the work.</param>
/// <param name="FollowUp">The new work.</param>
public sealed record RuleAction(
    [property: JsonRequired] RuleActionKind Kind, EscalationTarget? Target = null,
    IReadOnlyList<EscalationRecipient>? Recipients = null, RuleFollowUp? FollowUp = null);

/// <summary>New work in the same place, with the same asset and category.</summary>
/// <param name="Title">The title.</param>
/// <param name="Description">What has to be done. The number and the title of the first work come before it.</param>
/// <param name="WorkTypeId">The kind of work.</param>
/// <param name="Priority">The priority.</param>
/// <param name="DueInDays">The days until it is due.</param>
/// <param name="Target">Who gets it.</param>
public sealed record RuleFollowUp(
    [property: JsonRequired] string Title, [property: JsonRequired] string Description,
    [property: JsonRequired] Guid WorkTypeId, [property: JsonRequired] WorkPriority Priority, int? DueInDays = null,
    EscalationTarget? Target = null);

/// <summary>Writes and reads the rules in the database.</summary>
internal static class RuleJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Write(RuleDefinition rule) => JsonSerializer.Serialize(rule, Options);

    public static RuleDefinition Read(string rule) => JsonSerializer.Deserialize<RuleDefinition>(rule, Options)
        ?? throw new InvalidOperationException("The stored rule is empty.");
}
