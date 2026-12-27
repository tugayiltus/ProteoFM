using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Controls;

/// <summary>The controls of the assets, each in a period of its own.</summary>
internal static class ControlPlanEndpoints
{
    public static void MapControls(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/controls");
        group.MapGet("", ListAsync).WithName("ListControls");
        group.MapPost("", CreateAsync).WithName("CreateControl");
        group.MapGet("/{id:guid}", ReadAsync).WithName("GetControl");
        group.MapPut("/{id:guid}", ChangeAsync).WithName("ChangeControl");
        group.MapGet("/{id:guid}/records", ReadRecordsAsync).WithName("ListControlRecords");
        group.MapPost("/{id:guid}/records", RecordAsync).WithName("RecordControl");
    }

    private static async Task<Ok<Page<ControlPlanItem>>> ListAsync(
        HttpContext http, ControlPlanReader controls, CancellationToken cancellationToken, bool mine = false,
        Guid? facilityId = null, Guid? assetId = null, ControlType? type = null, ControlPlanState? state = null,
        int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("type", type), ("state", state));
        return TypedResults.Ok(await controls.ListAsync(
            http.GetSession(), new ControlPlanFilter(mine, facilityId, assetId, type, state),
            new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Created<ControlPlanItem>> CreateAsync(
        NewControlPlan request, HttpContext http, ControlPlanService controls, CancellationToken cancellationToken)
    {
        var created = await controls.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateControl", request), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<ControlPlanItem>> ReadAsync(
        Guid id, HttpContext http, ControlPlanReader controls, CancellationToken cancellationToken) =>
        TypedResults.Ok(await controls.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<ControlPlanItem>> ChangeAsync(
        Guid id, ControlPlanChange request, HttpContext http, ControlPlanService controls,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await controls.ChangeAsync(
            http.GetSession(), id, request, WriteKeys.Read(http.Request, $"ChangeControl:{id}", request),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<Page<ControlRecordItem>>> ReadRecordsAsync(
        Guid id, HttpContext http, ControlPlanReader controls, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await controls.ReadRecordsAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<ControlPlanItem>> RecordAsync(
        Guid id, NewControlRecord request, HttpContext http, ControlPlanService controls,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await controls.RecordAsync(
            http.GetSession(), id, request, WriteKeys.Read(http.Request, $"RecordControl:{id}", request),
            $"{Collection(http)}/{id}", cancellationToken));

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/controls";
}
