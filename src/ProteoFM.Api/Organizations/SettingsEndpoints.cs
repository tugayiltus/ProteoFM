using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Organizations;

namespace ProteoFM.Api.Organizations;

internal static class SettingsEndpoints
{
    public static void MapSettings(this IEndpointRouteBuilder organization)
    {
        var settings = organization.MapGroup("/settings");
        settings.MapGet("", ReadAsync).WithName("GetOrganizationSettings");
        settings.MapPut("", UpdateAsync).WithName("UpdateOrganizationSettings");
        settings.MapGet("/setup-steps", ReadStepsAsync).WithName("GetSetupSteps");
        settings.MapGet("/setup-tour", ReadTourAsync).WithName("GetSetupTour");
        settings.MapPut("/setup-tour", ChangeTourAsync).WithName("ChangeSetupTour");
    }

    private static async Task<Ok<OrganizationSettings>> ReadAsync(
        HttpContext http, SettingsService settings, CancellationToken cancellationToken) =>
        TypedResults.Ok(await settings.ReadAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<OrganizationSettings>> UpdateAsync(
        OrganizationSettingsChange request, HttpContext http, SettingsService settings,
        CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        return TypedResults.Ok(await settings.UpdateAsync(
            session, request, WriteKeys.Read(http.Request, "UpdateOrganizationSettings", request),
            $"/api/v1/orgs/{session.TenantId}/settings", cancellationToken));
    }

    private static async Task<Ok<IReadOnlyList<SetupStepItem>>> ReadStepsAsync(
        HttpContext http, SettingsService settings, CancellationToken cancellationToken) =>
        TypedResults.Ok(await settings.ReadSetupStepsAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<SetupTour>> ReadTourAsync(
        HttpContext http, SetupTourService tour, CancellationToken cancellationToken) =>
        TypedResults.Ok(await tour.ReadAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<SetupTour>> ChangeTourAsync(
        SetupTourChange input, HttpContext http, SetupTourService tour, CancellationToken cancellationToken) =>
        TypedResults.Ok(await tour.ChangeAsync(http.GetSession(), input, cancellationToken));
}
