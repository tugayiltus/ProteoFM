using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.WorkOrders;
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
        organization.MapGet("/field-rules/conflicts", ListConflictsAsync).WithName("ListFieldRuleConflicts");
        organization.MapGet("/field-rules/creation", ReadCreationAsync).WithName("ReadCreationConditions");

        var conditions = organization.MapGroup("/work-orders/{id:guid}/field-conditions");
        conditions.MapGet("", ListConditionsAsync).WithName("ListFieldConditions");
        conditions.MapPost("/{conditionId:guid}/proof", RecordProofAsync).WithName("RecordFieldProof");
        conditions.MapPost("/{conditionId:guid}/position", CheckPlaceAsync).WithName("CheckFieldPlace");
        conditions.MapPost("/{conditionId:guid}/review", ReviewPlaceAsync).WithName("ReviewFieldPlace");
        conditions.MapPost("/{conditionId:guid}/release", ReleaseAsync).WithName("ReleaseFieldCondition");

        organization.MapGet("/locations/{id:guid}/center", ReadFacilityCenterAsync).WithName("ReadFacilityCenter");
        organization.MapPut("/locations/{id:guid}/center", SetFacilityCenterAsync).WithName("SetFacilityCenter");
        organization.MapGet("/assets/{id:guid}/center", ReadAssetCenterAsync).WithName("ReadAssetCenter");
        organization.MapPut("/assets/{id:guid}/center", SetAssetCenterAsync).WithName("SetAssetCenter");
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

    private static async Task<Ok<IReadOnlyList<FieldRuleConflictItem>>> ListConflictsAsync(
        HttpContext http, FieldRuleService rules, CancellationToken cancellationToken) =>
        TypedResults.Ok(await rules.ListConflictsAsync(http.GetSession(), cancellationToken));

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

    private static async Task<Ok<IReadOnlyList<FieldConditionItem>>> CheckPlaceAsync(
        Guid id, Guid conditionId, Position position, HttpContext http, FieldConditionService conditions,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await conditions.CheckPlaceAsync(
            http.GetSession(), id, conditionId, position,
            // The coordinates stay out of the fingerprint of the request, because nothing about them is stored.
            WriteKeys.Read(http.Request, $"CheckFieldPlace:{id}:{conditionId}", position.MeasuredAt),
            ConditionsOf(http, id), cancellationToken));

    private static async Task<Ok<WorkOrderDetails>> ReviewPlaceAsync(
        Guid id, Guid conditionId, PlaceReview review, HttpContext http, FieldConditionService conditions,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await conditions.ReviewPlaceAsync(
            http.GetSession(), id, conditionId, review,
            WriteKeys.Read(http.Request, $"ReviewFieldPlace:{id}:{conditionId}", review), ConditionsOf(http, id),
            cancellationToken));

    private static async Task<Ok<PlaceCenterDetails>> ReadFacilityCenterAsync(
        Guid id, HttpContext http, PlaceCenterService centers, CancellationToken cancellationToken) =>
        TypedResults.Ok(await centers.ReadAsync(http.GetSession(), PlaceTarget.Facility, id, cancellationToken));

    private static async Task<Ok<PlaceCenterDetails>> SetFacilityCenterAsync(
        Guid id, PlaceCenterInput center, HttpContext http, PlaceCenterService centers,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await centers.SetAsync(
            http.GetSession(), PlaceTarget.Facility, id, center,
            WriteKeys.Read(http.Request, $"SetFacilityCenter:{id}", center),
            $"/api/v1/orgs/{http.GetSession().TenantId}/locations/{id}/center", cancellationToken));

    private static async Task<Ok<PlaceCenterDetails>> ReadAssetCenterAsync(
        Guid id, HttpContext http, PlaceCenterService centers, CancellationToken cancellationToken) =>
        TypedResults.Ok(await centers.ReadAsync(http.GetSession(), PlaceTarget.Asset, id, cancellationToken));

    private static async Task<Ok<PlaceCenterDetails>> SetAssetCenterAsync(
        Guid id, PlaceCenterInput center, HttpContext http, PlaceCenterService centers,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await centers.SetAsync(
            http.GetSession(), PlaceTarget.Asset, id, center,
            WriteKeys.Read(http.Request, $"SetAssetCenter:{id}", center),
            $"/api/v1/orgs/{http.GetSession().TenantId}/assets/{id}/center", cancellationToken));

    private static async Task<Ok<WorkOrderDetails>> ReleaseAsync(
        Guid id, Guid conditionId, ConditionRelease release, HttpContext http, FieldConditionService conditions,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await conditions.ReleaseAsync(
            http.GetSession(), id, conditionId, release,
            WriteKeys.Read(http.Request, $"ReleaseFieldCondition:{id}:{conditionId}", release), ConditionsOf(http, id),
            cancellationToken));
}
