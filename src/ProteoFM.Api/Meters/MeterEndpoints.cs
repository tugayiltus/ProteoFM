using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Meters;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Meters;

/// <summary>The meters of assets with their history and their rules (ADR-0050).</summary>
internal static class MeterEndpoints
{
    public static void MapMeters(this IEndpointRouteBuilder organization)
    {
        var meters = organization.MapGroup("/meters");
        meters.MapGet("/", ListAsync).WithName("ListMeters");
        meters.MapPost("/", CreateAsync).WithName("CreateMeter");
        meters.MapGet("/{id:guid}", ReadAsync).WithName("GetMeter");
        meters.MapPut("/{id:guid}", ChangeAsync).WithName("ChangeMeter");
        meters.MapGet("/{id:guid}/history", ReadHistoryAsync).WithName("ListMeterHistory");
        meters.MapPost("/{id:guid}/readings", RecordAsync).WithName("RecordMeterReading");
        meters.MapPost("/{id:guid}/readings/{readingId:guid}/correct", CorrectAsync).WithName("CorrectMeterReading");
        meters.MapPost("/{id:guid}/reset", ResetAsync).WithName("ResetMeter");
        meters.MapPost("/{id:guid}/rules", AddRuleAsync).WithName("AddMeterRule");
        meters.MapPut("/{id:guid}/rules/{ruleId:guid}", ChangeRuleAsync).WithName("ChangeMeterRule");
    }

    private static async Task<Ok<Page<MeterItem>>> ListAsync(
        HttpContext http, MeterReader reader, CancellationToken cancellationToken, string? search = null,
        Guid? facilityId = null, Guid? assetId = null, bool? overdue = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await reader.ListAsync(
            http.GetSession(), new(search, facilityId, assetId, overdue), new PageRequest(page, pageSize),
            cancellationToken));

    private static async Task<Created<MeterDetails>> CreateAsync(
        NewMeter meter, HttpContext http, MeterService service, CancellationToken cancellationToken)
    {
        var details = await service.CreateAsync(
            http.GetSession(), meter, WriteKeys.Read(http.Request, "CreateMeter", meter), Collection(http),
            cancellationToken);
        return TypedResults.Created(Address(http, details.Meter.Id), details);
    }

    private static async Task<Ok<MeterDetails>> ReadAsync(
        Guid id, HttpContext http, MeterReader reader, CancellationToken cancellationToken) =>
        TypedResults.Ok(await reader.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<MeterDetails>> ChangeAsync(
        Guid id, MeterChange change, HttpContext http, MeterService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ChangeAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"ChangeMeter:{id}", change), Address(http, id),
            cancellationToken));

    private static async Task<Ok<Page<MeterHistoryItem>>> ReadHistoryAsync(
        Guid id, HttpContext http, MeterReader reader, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await reader.ReadHistoryAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<MeterDetails>> RecordAsync(
        Guid id, NewMeterReading reading, HttpContext http, MeterReadingService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.RecordAsync(
            http.GetSession(), id, reading, WriteKeys.Read(http.Request, $"RecordMeterReading:{id}", reading),
            Address(http, id), cancellationToken));

    private static async Task<Ok<MeterDetails>> CorrectAsync(
        Guid id, Guid readingId, MeterCorrection correction, HttpContext http, MeterReadingService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.CorrectAsync(
            http.GetSession(), id, readingId, correction,
            WriteKeys.Read(http.Request, $"CorrectMeterReading:{id}:{readingId}", correction), Address(http, id),
            cancellationToken));

    private static async Task<Ok<MeterDetails>> ResetAsync(
        Guid id, MeterReset reset, HttpContext http, MeterReadingService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ResetAsync(
            http.GetSession(), id, reset, WriteKeys.Read(http.Request, $"ResetMeter:{id}", reset), Address(http, id),
            cancellationToken));

    private static async Task<Ok<MeterDetails>> AddRuleAsync(
        Guid id, NewMeterRule rule, HttpContext http, MeterService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.AddRuleAsync(
            http.GetSession(), id, rule, WriteKeys.Read(http.Request, $"AddMeterRule:{id}", rule), Address(http, id),
            cancellationToken));

    private static async Task<Ok<MeterDetails>> ChangeRuleAsync(
        Guid id, Guid ruleId, MeterRuleChange change, HttpContext http, MeterService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ChangeRuleAsync(
            http.GetSession(), id, ruleId, change,
            WriteKeys.Read(http.Request, $"ChangeMeterRule:{id}:{ruleId}", change), Address(http, id), cancellationToken));

    private static string Address(HttpContext http, Guid id) => $"{Collection(http)}/{id}";

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/meters";
}
