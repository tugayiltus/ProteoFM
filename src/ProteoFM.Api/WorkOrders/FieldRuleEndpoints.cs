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
}
