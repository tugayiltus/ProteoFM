using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Controls;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Controls;

/// <summary>The calibrations of devices.</summary>
internal static class CalibrationEndpoints
{
    public static void MapCalibrations(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/calibrations");
        group.MapGet("", ListAsync).WithName("ListCalibrations");
        group.MapPost("", CreateAsync).WithName("CreateCalibration");
        group.MapGet("/{id:guid}", ReadAsync).WithName("GetCalibration");
    }

    private static async Task<Ok<Page<CalibrationItem>>> ListAsync(
        HttpContext http, CalibrationReader calibrations, CancellationToken cancellationToken, Guid? facilityId = null,
        Guid? assetId = null, bool? isWithinTolerance = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await calibrations.ListAsync(
            http.GetSession(), new CalibrationFilter(facilityId, assetId, isWithinTolerance),
            new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<CalibrationItem>> CreateAsync(
        NewCalibration request, HttpContext http, CalibrationService calibrations, CancellationToken cancellationToken)
    {
        var collection = $"/api/v1/orgs/{http.GetSession().TenantId}/calibrations";
        var created = await calibrations.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateCalibration", request), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{created.Id}", created);
    }

    private static async Task<Ok<CalibrationItem>> ReadAsync(
        Guid id, HttpContext http, CalibrationReader calibrations, CancellationToken cancellationToken) =>
        TypedResults.Ok(await calibrations.ReadAsync(http.GetSession(), id, cancellationToken));
}
