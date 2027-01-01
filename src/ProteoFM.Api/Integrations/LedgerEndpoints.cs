using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Integrations;

/// <summary>The cost of work on its way into the ledger of an outside system.</summary>
internal static class LedgerEndpoints
{
    public static void MapLedgers(this IEndpointRouteBuilder organization)
    {
        var lines = organization.MapGroup("/ledger-lines");
        lines.MapGet("", ListAsync).WithName("ListLedgerLines");
        lines.MapGet("/connections", ListConnectionsAsync).WithName("ListLedgerConnections");
        lines.MapPost("", SendAsync).WithName("SendToLedger");
        lines.MapPost("/{id:guid}/repeat", RepeatAsync).WithName("RepeatLedgerLine");
    }

    private static string Lines(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/ledger-lines";

    private static async Task<Ok<Page<LedgerItem>>> ListAsync(
        HttpContext http, LedgerService ledger, CancellationToken cancellationToken, Guid? workOrderId = null,
        LedgerState? state = null, Guid? facilityId = null, int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("state", state));
        return TypedResults.Ok(await ledger.ListAsync(
            http.GetSession(), new LedgerFilter(workOrderId, state, facilityId), new PageRequest(page, pageSize),
            cancellationToken));
    }

    private static async Task<Ok<LedgerConnections>> ListConnectionsAsync(
        HttpContext http, LedgerService ledger, CancellationToken cancellationToken) =>
        TypedResults.Ok(await ledger.ListConnectionsAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<LedgerSending>> SendAsync(
        LedgerRequest input, HttpContext http, LedgerService ledger, CancellationToken cancellationToken) =>
        TypedResults.Ok(await ledger.SendAsync(
            http.GetSession(), input, WriteKeys.Read(http.Request, "SendToLedger", input), Lines(http), cancellationToken));

    private static async Task<Ok<LedgerItem>> RepeatAsync(
        Guid id, LedgerRepetition seen, HttpContext http, LedgerService ledger, CancellationToken cancellationToken) =>
        TypedResults.Ok(await ledger.RepeatAsync(
            http.GetSession(), id, seen.Version, WriteKeys.Read(http.Request, $"RepeatLedgerLine:{id}", seen), Lines(http),
            cancellationToken));
}
