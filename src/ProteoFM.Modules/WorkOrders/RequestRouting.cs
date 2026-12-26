using System.Text.Json;
using System.Text.Json.Serialization;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.WorkOrders;

/// <summary>
/// The rules that send requests to a target. An organization has one row with the only draft. What requests use is in
/// <see cref="RequestRoutingRuleVersion"/>.
/// </summary>
public sealed class RequestRouting : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    /// <summary>The rules as JSON of <see cref="RoutingJson"/>.</summary>
    public required string Draft { get; set; }

    public required DateTimeOffset UpdatedAt { get; set; }

    public int Version { get; set; } = 1;
}

/// <summary>The rules as they were published. Nobody can change them any more.</summary>
public sealed class RequestRoutingRuleVersion : ITenantOwned
{
    public required Guid Id { get; init; }

    public required Guid TenantId { get; init; }

    public required int Number { get; init; }

    /// <summary>The rules as JSON of <see cref="RoutingJson"/>.</summary>
    public required string Rules { get; init; }

    public required DateTimeOffset PublishedAt { get; init; }
}

/// <summary>One rule. All of its conditions have to hold.</summary>
/// <param name="Id">Stays the same from version to version.</param>
/// <param name="Name">What people call it.</param>
/// <param name="Order">Decides between rules with the same number of conditions. The lowest comes first.</param>
/// <param name="Conditions">When it holds. Without any it holds for every request.</param>
/// <param name="Result">What the request gets.</param>
public sealed record RoutingRule(
    [property: JsonRequired] Guid Id, [property: JsonRequired] string Name, [property: JsonRequired] int Order,
    [property: JsonRequired] RoutingConditions Conditions, [property: JsonRequired] RoutingResult Result);

/// <summary>What a request has to be like. An empty value does not matter.</summary>
/// <param name="FacilityId">The facility.</param>
/// <param name="CategoryId">Exactly this category, not the ones below it.</param>
/// <param name="DefinitionId">The service of the catalog, in any of its versions.</param>
/// <param name="AssetId">The asset.</param>
/// <param name="DepartmentId">A department of the person who asks.</param>
/// <param name="Answers">Answers in the form of the service.</param>
public sealed record RoutingConditions(
    Guid? FacilityId = null, Guid? CategoryId = null, Guid? DefinitionId = null, Guid? AssetId = null,
    Guid? DepartmentId = null, IReadOnlyList<RoutingAnswer>? Answers = null);

/// <summary>An answer that has to be given: one option of a choice, or a yes or a no.</summary>
/// <param name="FieldId">The field.</param>
/// <param name="OptionId">The option that has to be chosen, for a choice.</param>
/// <param name="Yes">The answer, for a question with yes and no or a check box.</param>
public sealed record RoutingAnswer([property: JsonRequired] Guid FieldId, Guid? OptionId = null, bool? Yes = null);

/// <summary>What a rule gives to a request.</summary>
/// <param name="Target">Who does the work.</param>
/// <param name="EstimateMinutes">The expected time.</param>
/// <param name="Approvers">Who has to agree before the planners decide, one after the other.</param>
public sealed record RoutingResult(
    [property: JsonRequired] Assignment Target, int? EstimateMinutes = null,
    IReadOnlyList<RoutingApprover>? Approvers = null);

/// <summary>One person who has to agree.</summary>
/// <param name="ApproverId">The membership of the person.</param>
/// <param name="AllowedMinutes">The time until others are told. Empty: nobody is told.</param>
public sealed record RoutingApprover([property: JsonRequired] Guid ApproverId, int? AllowedMinutes = null);

/// <summary>Writes and reads the rules in the database.</summary>
internal static class RoutingJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Write(IReadOnlyList<RoutingRule> rules) => JsonSerializer.Serialize(rules, Options);

    public static IReadOnlyList<RoutingRule> Read(string rules) =>
        JsonSerializer.Deserialize<IReadOnlyList<RoutingRule>>(rules, Options)
        ?? throw new InvalidOperationException("The stored rules are empty.");
}
