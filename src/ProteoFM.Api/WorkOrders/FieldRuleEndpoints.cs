using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.WorkOrders;

internal static class FieldRuleEndpoints
{
    public static void MapFieldRules(this IEndpointRouteBuilder organization)
    {
        var rules = organization.MapGroup("/work-types/{typeId:guid}/field-rules");
        rules.MapGet("", ReadAsync).WithName("ReadFieldRules");
        rules.MapPut("/draft", SaveAsync).WithName("SaveFieldRules");
        rules.MapPost("/publish", PublishAsync).WithName("PublishFieldRules");
        rules.MapGet("/versions", ListVersionsAsync).WithName("ListFieldRuleVersions");
        rules.MapGet("/versions/{number:int}", ReadVersionAsync).WithName("ReadFieldRuleVersion");
        organization.MapGet("/field-rules/creation", ReadCreationAsync).WithName("ReadCreationConditions");

        var conditions = organization.MapGroup("/work-orders/{id:guid}/field-conditions");
        conditions.MapGet("", ListConditionsAsync).WithName("ListFieldConditions");
        conditions.MapPost("/{conditionId:guid}/proof", RecordProofAsync).WithName("RecordFieldProof");
    }

    private static string RulesOf(HttpContext http, Guid typeId) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/work-types/{typeId}/field-rules";

    private static async Task<Ok<FieldRuleItem>> ReadAsync(
        Guid typeId, HttpContext http, FieldRuleService rules, CancellationToken cancellationToken) =>
        TypedResults.Ok(await rules.ReadAsync(http.GetSession(), typeId, cancellationToken));

    private static async Task<Ok<FieldRuleItem>> SaveAsync(
        Guid typeId, FieldRuleDraft draft, HttpContext http, FieldRuleService rules,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await rules.SaveAsync(
            http.GetSession(), typeId, draft, WriteKeys.Read(http.Request, $"SaveFieldRules:{typeId}", draft),
            RulesOf(http, typeId), cancellationToken));

    private static async Task<Ok<FieldRuleItem>> PublishAsync(
        Guid typeId, VersionBody body, HttpContext http, FieldRuleService rules,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await rules.PublishAsync(
            http.GetSession(), typeId, body.Version, WriteKeys.Read(http.Request, $"PublishFieldRules:{typeId}", body),
            RulesOf(http, typeId), cancellationToken));

    private static async Task<Ok<Page<FieldRuleVersionItem>>> ListVersionsAsync(
        Guid typeId, HttpContext http, FieldRuleService rules, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await rules.ListVersionsAsync(
            http.GetSession(), typeId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<FieldRuleVersionDetails>> ReadVersionAsync(
        Guid typeId, int number, HttpContext http, FieldRuleService rules, CancellationToken cancellationToken) =>
        TypedResults.Ok(await rules.ReadVersionAsync(http.GetSession(), typeId, number, cancellationToken));

    private static string ConditionsOf(HttpContext http, Guid id) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/work-orders/{id}/field-conditions";

    private static async Task<Ok<IReadOnlyList<CreationCondition>>> ReadCreationAsync(
        HttpContext http, FieldConditionService conditions, CancellationToken cancellationToken,
        Guid? workTypeId = null) =>
        TypedResults.Ok(await conditions.ReadCreationAsync(http.GetSession(), workTypeId, cancellationToken));

    private static async Task<Ok<IReadOnlyList<FieldConditionItem>>> ListConditionsAsync(
        Guid id, HttpContext http, FieldConditionService conditions, CancellationToken cancellationToken) =>
        TypedResults.Ok(await conditions.ListAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<IReadOnlyList<FieldConditionItem>>> RecordProofAsync(
        Guid id, Guid conditionId, NewFieldProof proof, HttpContext http, FieldConditionService conditions,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await conditions.RecordAsync(
            http.GetSession(), id, conditionId, proof,
            WriteKeys.Read(http.Request, $"RecordFieldProof:{id}:{conditionId}", proof), ConditionsOf(http, id),
            cancellationToken));
}
