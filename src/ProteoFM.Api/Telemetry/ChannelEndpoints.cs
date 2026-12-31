using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Telemetry;

namespace ProteoFM.Api.Telemetry;

/// <summary>
/// The channels that bring the values of sensors, and what they brought (ADR-0079). No address here or anywhere else sends
/// something to a machine.
/// </summary>
internal static class ChannelEndpoints
{
    public static void MapChannels(this IEndpointRouteBuilder organization)
    {
        var channels = organization.MapGroup("/channels");
        channels.MapGet("/", ListAsync).WithName("ListChannels");
        channels.MapPost("/", CreateAsync).WithName("CreateChannel");
        channels.MapGet("/units", ListUnits).WithName("ListChannelUnits");
        channels.MapGet("/{id:guid}", ReadAsync).WithName("GetChannel");
        channels.MapPut("/{id:guid}", ChangeAsync).WithName("ChangeChannel");
        channels.MapPost("/{id:guid}/count", CountAsync).WithName("CountChannel");
        channels.MapPost("/{id:guid}/remove", RemoveAsync).WithName("RemoveChannelSensor");
        channels.MapGet("/{id:guid}/connection-events", ListConnectionEventsAsync).WithName("ListChannelConnectionEvents");
        channels.MapGet("/{id:guid}/samples", ListSamplesAsync).WithName("ListChannelSamples");
        channels.MapPost("/{id:guid}/samples/check", CheckSamplesAsync).WithName("CheckChannelSamples");
        channels.MapGet("/{id:guid}/connection", TestConnectionAsync).WithName("GetChannelConnection");
        channels.MapGet("/{id:guid}/series", ReadSeriesAsync).WithName("GetChannelSeries");
        organization.MapGet("/meters/{id:guid}/series", ReadMeterSeriesAsync).WithName("GetMeterSeries");
        organization.MapGet("/energy", ReadEnergyAsync).WithName("GetEnergyUse");
    }

    private static async Task<Ok<Page<ChannelItem>>> ListAsync(
        HttpContext http, ChannelReader reader, CancellationToken cancellationToken, Guid? facilityId = null,
        Guid? assetId = null, Guid? meterId = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await reader.ListAsync(
            http.GetSession(), new(facilityId, assetId, meterId), new PageRequest(page, pageSize), cancellationToken));

    private static Ok<IReadOnlyList<QuantityUnits>> ListUnits() => TypedResults.Ok(ChannelReader.Units);

    private static async Task<Created<ChannelDetails>> CreateAsync(
        NewChannel channel, HttpContext http, ChannelService service, CancellationToken cancellationToken)
    {
        var details = await service.CreateAsync(
            http.GetSession(), channel, WriteKeys.Read(http.Request, "CreateChannel", channel), Collection(http),
            cancellationToken);
        return TypedResults.Created(Address(http, details.Channel.Id), details);
    }

    private static async Task<Ok<ChannelDetails>> ReadAsync(
        Guid id, HttpContext http, ChannelReader reader, CancellationToken cancellationToken) =>
        TypedResults.Ok(await reader.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<ChannelDetails>> ChangeAsync(
        Guid id, ChannelChange change, HttpContext http, ChannelService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ChangeAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"ChangeChannel:{id}", change), Address(http, id),
            cancellationToken));

    private static async Task<Ok<ChannelDetails>> CountAsync(
        Guid id, ChannelCount request, HttpContext http, ChannelService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.CountAsync(
            http.GetSession(), id, request, WriteKeys.Read(http.Request, $"CountChannel:{id}", request), Address(http, id),
            cancellationToken));

    private static async Task<Ok<ChannelDetails>> RemoveAsync(
        Guid id, SensorRemoval request, HttpContext http, ChannelService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.RemoveAsync(
            http.GetSession(), id, request, WriteKeys.Read(http.Request, $"RemoveChannelSensor:{id}", request),
            Address(http, id), cancellationToken));

    private static async Task<Ok<Page<ConnectionEvent>>> ListConnectionEventsAsync(
        Guid id, HttpContext http, ChannelReader reader, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await reader.ListConnectionEventsAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<Page<ChannelSample>>> ListSamplesAsync(
        Guid id, HttpContext http, SampleReader reader, CancellationToken cancellationToken, SampleQuality? quality = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await reader.ListAsync(
            http.GetSession(), id, quality, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<SampleAnswer>> CheckSamplesAsync(
        Guid id, NewSamples input, HttpContext http, ChannelCheckService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.CheckAsync(http.GetSession(), id, input, cancellationToken));

    private static async Task<Ok<ChannelConnection>> TestConnectionAsync(
        Guid id, HttpContext http, ChannelCheckService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.TestAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<Series>> ReadSeriesAsync(
        Guid id, DateOnly from, DateOnly to, HttpContext http, SeriesReader reader, CancellationToken cancellationToken,
        SeriesStep step = SeriesStep.Day) =>
        TypedResults.Ok(await reader.ReadChannelAsync(http.GetSession(), id, from, to, step, cancellationToken));

    private static async Task<Ok<Series>> ReadMeterSeriesAsync(
        Guid id, DateOnly from, DateOnly to, HttpContext http, SeriesReader reader, CancellationToken cancellationToken,
        SeriesStep step = SeriesStep.Day) =>
        TypedResults.Ok(await reader.ReadMeterAsync(http.GetSession(), id, from, to, step, cancellationToken));

    private static async Task<Ok<EnergyReport>> ReadEnergyAsync(
        DateOnly from, DateOnly to, HttpContext http, SeriesReader reader, CancellationToken cancellationToken,
        Guid? facilityId = null) =>
        TypedResults.Ok(await reader.ReadEnergyAsync(http.GetSession(), from, to, facilityId, cancellationToken));

    private static string Address(HttpContext http, Guid id) => $"{Collection(http)}/{id}";

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/channels";
}
