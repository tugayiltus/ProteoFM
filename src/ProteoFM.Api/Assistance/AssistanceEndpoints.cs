using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Assistance;

namespace ProteoFM.Api.Assistance;

/// <summary>Drafts of requests and work. A person decides about each of them (ADR-0080).</summary>
internal static class AssistanceEndpoints
{
    public static void MapAssistance(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("/settings/assistance", ReadSettingsAsync).WithName("GetAssistanceSettings");
        organization.MapPut("/settings/assistance", UpdateSettingsAsync).WithName("UpdateAssistanceSettings");
    }

    private static async Task<Ok<AssistanceSettingsItem>> ReadSettingsAsync(
        HttpContext http, AssistanceSettingsService settings, CancellationToken cancellationToken) =>
        TypedResults.Ok(await settings.ReadAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<AssistanceSettingsItem>> UpdateSettingsAsync(
        AssistanceSettingsChange request, HttpContext http, AssistanceSettingsService settings,
        CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        return TypedResults.Ok(await settings.UpdateAsync(
            session, request, WriteKeys.Read(http.Request, "UpdateAssistanceSettings", request),
            $"/api/v1/orgs/{session.TenantId}/settings/assistance", cancellationToken));
    }
}
