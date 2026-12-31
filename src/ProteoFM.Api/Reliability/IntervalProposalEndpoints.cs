using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reliability;

namespace ProteoFM.Api.Reliability;

internal static class IntervalProposalEndpoints
{
    public static void MapIntervalProposals(this IEndpointRouteBuilder organization)
    {
        var proposals = organization.MapGroup("/interval-proposals");
        proposals.MapGet("", ListAsync).WithName("ListIntervalProposals");
        proposals.MapPost("", CreateAsync).WithName("CreateIntervalProposal");
        proposals.MapGet("/{id:guid}", ReadAsync).WithName("GetIntervalProposal");
        proposals.MapPost("/{id:guid}/accept", AcceptAsync).WithName("AcceptIntervalProposal");
        proposals.MapPost("/{id:guid}/reject", RejectAsync).WithName("RejectIntervalProposal");
    }

    private static async Task<Ok<Page<IntervalProposalItem>>> ListAsync(
        HttpContext http, IntervalProposalService proposals, CancellationToken cancellationToken,
        Guid? facilityId = null, Guid? assetId = null, Guid? planId = null, IntervalProposalState? state = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await proposals.ListAsync(
            http.GetSession(), new(facilityId, assetId, planId, state), new(page, pageSize), cancellationToken));

    private static async Task<Created<IntervalProposalItem>> CreateAsync(
        NewIntervalProposal request, HttpContext http, IntervalProposalService proposals,
        CancellationToken cancellationToken)
    {
        var created = await proposals.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateIntervalProposal", request),
            Collection(http), cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<IntervalProposalItem>> ReadAsync(
        Guid id, HttpContext http, IntervalProposalService proposals, CancellationToken cancellationToken) =>
        TypedResults.Ok(await proposals.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<IntervalProposalItem>> AcceptAsync(
        Guid id, IntervalDecision decision, HttpContext http, IntervalProposalService proposals,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await proposals.AcceptAsync(
            http.GetSession(), id, decision, WriteKeys.Read(http.Request, $"AcceptIntervalProposal:{id}", decision),
            Collection(http), cancellationToken));

    private static async Task<Ok<IntervalProposalItem>> RejectAsync(
        Guid id, IntervalDecision decision, HttpContext http, IntervalProposalService proposals,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await proposals.RejectAsync(
            http.GetSession(), id, decision, WriteKeys.Read(http.Request, $"RejectIntervalProposal:{id}", decision),
            Collection(http), cancellationToken));

    private static string Collection(HttpContext http) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/interval-proposals";
}
