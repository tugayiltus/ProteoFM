using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;

namespace ProteoFM.Api.Sla;

internal static class PolicyEndpoints
{
    public static void MapPolicies(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/sla/policies");
        group.MapGet("", ListAsync).WithName("ListPolicies");
        group.MapPost("", CreateAsync).WithName("CreatePolicyDraft");
        group.MapPut("/{id:guid}", UpdateAsync).WithName("UpdatePolicyDraft");
        group.MapDelete("/{id:guid}", DeleteAsync).WithName("DeletePolicyDraft");
        group.MapPost("/{id:guid}/publish", PublishAsync).WithName("PublishPolicy");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/sla/policies";

    private static async Task<Ok<Page<PolicyItem>>> ListAsync(
        HttpContext http, PolicyService policies, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await policies.ListAsync(http.GetSession(), new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<PolicyItem>> CreateAsync(
        NewPolicyDraft request, HttpContext http, PolicyService policies, CancellationToken cancellationToken)
    {
        var created = await policies.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreatePolicyDraft", request), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<PolicyItem>> UpdateAsync(
        Guid id, PolicyDraftChange change, HttpContext http, PolicyService policies,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await policies.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdatePolicyDraft:{id}", change),
            Collection(http), cancellationToken));

    private static async Task<NoContent> DeleteAsync(
        Guid id, int version, HttpContext http, PolicyService policies, CancellationToken cancellationToken)
    {
        await policies.DeleteAsync(http.GetSession(), id, version, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<PolicyItem>> PublishAsync(
        Guid id, VersionBody body, HttpContext http, PolicyService policies, CancellationToken cancellationToken) =>
        TypedResults.Ok(await policies.PublishAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"PublishPolicy:{id}", body),
            Collection(http), cancellationToken));
}
