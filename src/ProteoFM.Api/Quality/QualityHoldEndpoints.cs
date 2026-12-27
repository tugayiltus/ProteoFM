using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Quality;

namespace ProteoFM.Api.Quality;

internal static class QualityHoldEndpoints
{
    public static void MapQualityHolds(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/quality-holds");
        group.MapGet("", ListAsync).WithName("ListQualityHolds");
        group.MapGet("/{id:guid}", GetAsync).WithName("GetQualityHold");
        group.MapPost("/{id:guid}/confirm-isolation", ConfirmAsync).WithName("ConfirmQualityHoldIsolation");
        group.MapPost("/{id:guid}/decide", DecideAsync).WithName("DecideQualityHold");
        organization.MapGet("/procedures/{id:guid}/hold-rule", ReadRuleAsync).WithName("GetHoldRule");
        organization.MapPut("/procedures/{id:guid}/hold-rule", ChangeRuleAsync).WithName("ChangeHoldRule");
    }

    private static string Location(HttpContext http, Guid id) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/quality-holds/{id}";

    private static async Task<Ok<Page<QualityHoldItem>>> ListAsync(
        HttpContext http, QualityHoldReader holds, CancellationToken cancellationToken, QualityHoldState? state = null,
        Guid? facilityId = null, Guid? inspectionId = null, int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("state", state));
        return TypedResults.Ok(await holds.ListAsync(
            http.GetSession(), new QualityHoldFilter(state, facilityId, inspectionId), new PageRequest(page, pageSize),
            cancellationToken));
    }

    private static async Task<Ok<QualityHoldDetails>> GetAsync(
        Guid id, HttpContext http, QualityHoldReader holds, CancellationToken cancellationToken) =>
        TypedResults.Ok(await holds.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<QualityHoldDetails>> ConfirmAsync(
        Guid id, HoldIsolationInput body, HttpContext http, QualityHoldService holds, CancellationToken cancellationToken) =>
        TypedResults.Ok(await holds.ConfirmIsolationAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"ConfirmQualityHoldIsolation:{id}", body),
            Location(http, id), cancellationToken));

    private static async Task<Ok<QualityHoldDetails>> DecideAsync(
        Guid id, HoldDecisionInput body, HttpContext http, QualityHoldService holds, CancellationToken cancellationToken) =>
        TypedResults.Ok(await holds.DecideAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"DecideQualityHold:{id}", body), Location(http, id),
            cancellationToken));

    private static async Task<Ok<HoldRuleItem>> ReadRuleAsync(
        Guid id, HttpContext http, HoldRuleService rules, CancellationToken cancellationToken) =>
        TypedResults.Ok(await rules.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<HoldRuleItem>> ChangeRuleAsync(
        Guid id, HoldRuleChange body, HttpContext http, HoldRuleService rules, CancellationToken cancellationToken) =>
        TypedResults.Ok(await rules.ChangeAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"ChangeHoldRule:{id}", body),
            $"/api/v1/orgs/{http.GetSession().TenantId}/procedures/{id}/hold-rule", cancellationToken));
}
