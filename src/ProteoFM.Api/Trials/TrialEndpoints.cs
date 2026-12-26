using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Trials;

namespace ProteoFM.Api.Trials;

internal static class TrialEndpoints
{
    public static void MapTrials(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("/entitlement", ReadAsync).WithName("GetEntitlement");
        organization.MapPost("/trials", StartAsync).WithName("StartTrial").AllowAfterTrial();
        organization.MapPost("/samples", AddSamplesAsync).WithName("AddSamples");
        organization.MapDelete("/samples", RemoveSamplesAsync).WithName("RemoveSamples").AllowAfterTrial();
    }

    private static async Task<Ok<Entitlement>> ReadAsync(
        HttpContext http, TrialService trials, CancellationToken cancellationToken) =>
        TypedResults.Ok(await trials.ReadAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<Entitlement>> StartAsync(
        HttpContext http, TrialService trials, CancellationToken cancellationToken) =>
        TypedResults.Ok(await trials.StartAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<SampleSummary>> AddSamplesAsync(
        HttpContext http, SampleSetService samples, CancellationToken cancellationToken) =>
        TypedResults.Ok(await samples.CreateAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<SampleRemoval>> RemoveSamplesAsync(
        HttpContext http, SampleSetService samples, CancellationToken cancellationToken) =>
        TypedResults.Ok(await samples.RemoveAsync(http.GetSession(), cancellationToken));
}
