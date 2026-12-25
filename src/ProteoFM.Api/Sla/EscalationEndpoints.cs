using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;

namespace ProteoFM.Api.Sla;

internal static class EscalationEndpoints
{
    public static void MapEscalations(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/escalation-rule-sets");
        group.MapGet("", ListAsync).WithName("ListEscalationRuleSets");
        group.MapPost("", CreateAsync).WithName("CreateEscalationRuleSet");
        group.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateEscalationRuleSet");
        group.MapDelete("/{id:guid}", DeleteAsync).WithName("DeleteEscalationRuleSet");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/escalation-rule-sets";

    private static async Task<Ok<Page<EscalationRuleSetItem>>> ListAsync(
        HttpContext http, EscalationService escalations, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await escalations.ListAsync(http.GetSession(), new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<EscalationRuleSetItem>> CreateAsync(
        NewEscalationRuleSet request, HttpContext http, EscalationService escalations, CancellationToken cancellationToken)
    {
        var created = await escalations.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateEscalationRuleSet", request), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<EscalationRuleSetItem>> UpdateAsync(
        Guid id, EscalationRuleSetChange change, HttpContext http, EscalationService escalations,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await escalations.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateEscalationRuleSet:{id}", change),
            Collection(http), cancellationToken));

    private static async Task<NoContent> DeleteAsync(
        Guid id, int version, HttpContext http, EscalationService escalations, CancellationToken cancellationToken)
    {
        await escalations.DeleteAsync(http.GetSession(), id, version, cancellationToken);
        return TypedResults.NoContent();
    }

}
