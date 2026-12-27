using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Measurements;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Measurements;

/// <summary>The measurements that have to stay inside limits, with their readings and alarms (ADR-0057).</summary>
internal static class MeasurementEndpoints
{
    public static void MapMeasurements(this IEndpointRouteBuilder organization)
    {
        var measurements = organization.MapGroup("/measurements");
        measurements.MapGet("/", ListAsync).WithName("ListMeasurements");
        measurements.MapPost("/", CreateAsync).WithName("CreateMeasurement");
        measurements.MapGet("/kinds", ReadKindsAsync).WithName("ListMeasurementKinds");
        measurements.MapGet("/{id:guid}", ReadAsync).WithName("GetMeasurement");
        measurements.MapPut("/{id:guid}", ChangeAsync).WithName("ChangeMeasurement");
        measurements.MapGet("/{id:guid}/readings", ReadHistoryAsync).WithName("ListMeasurementReadings");
        measurements.MapPost("/{id:guid}/readings", RecordAsync).WithName("RecordMeasurementReading");
        measurements.MapPost("/{id:guid}/readings/{readingId:guid}/review", DecideAsync).WithName("ReviewMeasurementReading");
        measurements.MapGet("/{id:guid}/limits", ReadLimitsAsync).WithName("ListMeasurementLimits");
        measurements.MapPost("/{id:guid}/limits", AddLimitAsync).WithName("AddMeasurementLimit");
        measurements.MapGet("/{id:guid}/alarms", ReadAlarmsAsync).WithName("ListMeasurementAlarms");
        measurements.MapGet("/{id:guid}/series", ReadSeriesAsync).WithName("GetMeasurementSeries");
    }

    private static async Task<Ok<Page<MeasurementItem>>> ListAsync(
        HttpContext http, MeasurementReader reader, CancellationToken cancellationToken, string? search = null,
        Guid? facilityId = null, Guid? teamId = null, string? kind = null, Guid? assetId = null, Guid? locationId = null,
        Guid? workOrderId = null, bool? overdue = null, bool? alarm = null, DateTimeOffset? readFrom = null,
        DateTimeOffset? readTo = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await reader.ListAsync(
            http.GetSession(),
            new(search, facilityId, teamId, kind, assetId, locationId, workOrderId, overdue, alarm, readFrom, readTo),
            new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<IReadOnlyList<string>>> ReadKindsAsync(
        HttpContext http, MeasurementReader reader, CancellationToken cancellationToken) =>
        TypedResults.Ok(await reader.ReadKindsAsync(http.GetSession(), cancellationToken));

    private static async Task<Created<MeasurementDetails>> CreateAsync(
        NewMeasurement measurement, HttpContext http, MeasurementService service, CancellationToken cancellationToken)
    {
        var details = await service.CreateAsync(
            http.GetSession(), measurement, WriteKeys.Read(http.Request, "CreateMeasurement", measurement),
            Collection(http), cancellationToken);
        return TypedResults.Created(Address(http, details.Measurement.Id), details);
    }

    private static async Task<Ok<MeasurementDetails>> ReadAsync(
        Guid id, HttpContext http, MeasurementReader reader, CancellationToken cancellationToken) =>
        TypedResults.Ok(await reader.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<MeasurementDetails>> ChangeAsync(
        Guid id, MeasurementChange change, HttpContext http, MeasurementService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ChangeAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"ChangeMeasurement:{id}", change),
            Address(http, id), cancellationToken));

    private static async Task<Ok<Page<MeasurementReadingItem>>> ReadHistoryAsync(
        Guid id, HttpContext http, MeasurementReader reader, CancellationToken cancellationToken, bool waiting = false,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await reader.ReadHistoryAsync(
            http.GetSession(), id, waiting, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<RecordedMeasurement>> RecordAsync(
        Guid id, NewMeasurementReading reading, HttpContext http, MeasurementReadingService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.RecordAsync(
            http.GetSession(), id, reading, WriteKeys.Read(http.Request, $"RecordMeasurementReading:{id}", reading),
            Address(http, id), cancellationToken));

    private static async Task<Ok<MeasurementDetails>> DecideAsync(
        Guid id, Guid readingId, MeasurementDecision decision, HttpContext http, MeasurementReadingService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.DecideAsync(
            http.GetSession(), id, readingId, decision,
            WriteKeys.Read(http.Request, $"ReviewMeasurementReading:{id}:{readingId}", decision), Address(http, id),
            cancellationToken));

    private static async Task<Ok<Page<MeasurementLimitItem>>> ReadLimitsAsync(
        Guid id, HttpContext http, MeasurementReader reader, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await reader.ReadLimitsAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<MeasurementDetails>> AddLimitAsync(
        Guid id, NewMeasurementLimit limit, HttpContext http, MeasurementService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.AddLimitAsync(
            http.GetSession(), id, limit, WriteKeys.Read(http.Request, $"AddMeasurementLimit:{id}", limit),
            Address(http, id), cancellationToken));

    private static async Task<Ok<Page<MeasurementAlarmItem>>> ReadAlarmsAsync(
        Guid id, HttpContext http, MeasurementReader reader, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await reader.ReadAlarmsAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<MeasurementSeries>> ReadSeriesAsync(
        Guid id, HttpContext http, MeasurementChart chart, CancellationToken cancellationToken, DateTimeOffset? from = null,
        DateTimeOffset? to = null) =>
        TypedResults.Ok(await chart.ReadAsync(http.GetSession(), id, from, to, cancellationToken));

    private static string Address(HttpContext http, Guid id) => $"{Collection(http)}/{id}";

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/measurements";
}
