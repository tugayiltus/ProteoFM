using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reports;

namespace ProteoFM.Api.Reports;

/// <summary>Dashboards made of reports. Each card is asked for on its own, with the rights of whoever looks.</summary>
internal static class DashboardEndpoints
{
    public static void MapDashboards(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("/dashboards", ListAsync).WithName("ListDashboards");
        organization.MapPost("/dashboards", CreateAsync).WithName("CreateDashboard");
        organization.MapGet("/dashboards/{id:guid}", ReadAsync).WithName("GetSavedDashboard");
        organization.MapPut("/dashboards/{id:guid}", UpdateAsync).WithName("UpdateDashboard");
        organization.MapDelete("/dashboards/{id:guid}", DeleteAsync).WithName("DeleteDashboard");
        organization.MapGet("/dashboards/{id:guid}/cards/{cardId:guid}", ReadCardAsync).WithName("GetDashboardCard");
    }

    private static async Task<Ok<Page<DashboardSummary>>> ListAsync(
        HttpContext http, ReportBoardService service, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(http.GetSession(), new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<DashboardItem>> ReadAsync(
        Guid id, HttpContext http, ReportBoardService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<DashboardCardResult>> ReadCardAsync(
        Guid id, Guid cardId, HttpContext http, ReportBoardService service, CancellationToken cancellationToken,
        DateOnly? from = null, DateOnly? to = null, Guid? facilityId = null, Guid? teamId = null, Guid? assetId = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ReadCardAsync(
            http.GetSession(), id, cardId, new ReportFilter(from, to, facilityId, teamId, assetId),
            new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<DashboardItem>> CreateAsync(
        NewDashboard dashboard, HttpContext http, ReportBoardService service, CancellationToken cancellationToken)
    {
        var created = await service.CreateAsync(
            http.GetSession(), dashboard, WriteKeys.Read(http.Request, "CreateDashboard", dashboard), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<DashboardItem>> UpdateAsync(
        Guid id, DashboardChange change, HttpContext http, ReportBoardService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateDashboard:{id}", change), Collection(http),
            cancellationToken));

    private static async Task<NoContent> DeleteAsync(
        Guid id, int version, HttpContext http, ReportBoardService service, CancellationToken cancellationToken)
    {
        await service.DeleteAsync(http.GetSession(), id, version, cancellationToken);
        return TypedResults.NoContent();
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/dashboards";
}
