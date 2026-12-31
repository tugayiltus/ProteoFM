using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Machines;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Machines;

/// <summary>
/// The machines, the meaning of their codes and what they sent (ADR-0083). No address here or anywhere else sends something
/// to a machine.
/// </summary>
internal static class MachineEndpoints
{
    public static void MapMachines(this IEndpointRouteBuilder organization)
    {
        var codes = organization.MapGroup("/machine-codes");
        codes.MapGet("/", ListCodesAsync).WithName("ListMachineCodes");
        codes.MapPost("/", CreateCodeAsync).WithName("CreateMachineCode");
        codes.MapPut("/{id:guid}", ChangeCodeAsync).WithName("ChangeMachineCode");
        var devices = organization.MapGroup("/machine-devices");
        devices.MapGet("/", ListDevicesAsync).WithName("ListMachineDevices");
        devices.MapPost("/", CreateDeviceAsync).WithName("CreateMachineDevice");
        devices.MapPut("/{id:guid}", ChangeDeviceAsync).WithName("ChangeMachineDevice");
        organization.MapGet("/machine-events", ListEventsAsync).WithName("ListMachineEvents");
        organization.MapPost("/machine-events/{id:guid}/review", ReviewEventAsync).WithName("ReviewMachineEvent");
        organization.MapPost("/machine-alarms/{id:guid}/end", EndAlarmAsync).WithName("EndMachineAlarm");
        organization.MapGet("/assets/{id:guid}/signals", ReadSignalsAsync).WithName("GetAssetSignals");
    }

    private static async Task<Ok<Page<MachineCodeItem>>> ListCodesAsync(
        HttpContext http, MachineCodeService service, CancellationToken cancellationToken, string? sourceSystem = null,
        bool? isNamed = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(
            http.GetSession(), sourceSystem, isNamed, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<MachineCodeItem>> CreateCodeAsync(
        NewMachineCode code, HttpContext http, MachineCodeService service, CancellationToken cancellationToken)
    {
        var collection = Collection(http, "machine-codes");
        var item = await service.CreateAsync(
            http.GetSession(), code, WriteKeys.Read(http.Request, "CreateMachineCode", code), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{item.Id}", item);
    }

    private static async Task<Ok<MachineCodeItem>> ChangeCodeAsync(
        Guid id, MachineCodeChange change, HttpContext http, MachineCodeService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ChangeAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"ChangeMachineCode:{id}", change),
            Collection(http, "machine-codes"), cancellationToken));

    private static async Task<Ok<Page<MachineDeviceItem>>> ListDevicesAsync(
        HttpContext http, MachineDeviceService service, CancellationToken cancellationToken, Guid? assetId = null,
        Guid? facilityId = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(
            http.GetSession(), assetId, facilityId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<MachineDeviceItem>> CreateDeviceAsync(
        NewMachineDevice device, HttpContext http, MachineDeviceService service, CancellationToken cancellationToken)
    {
        var collection = Collection(http, "machine-devices");
        var item = await service.CreateAsync(
            http.GetSession(), device, WriteKeys.Read(http.Request, "CreateMachineDevice", device), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{item.Id}", item);
    }

    private static async Task<Ok<MachineDeviceItem>> ChangeDeviceAsync(
        Guid id, MachineDeviceChange change, HttpContext http, MachineDeviceService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ChangeAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"ChangeMachineDevice:{id}", change),
            Collection(http, "machine-devices"), cancellationToken));

    private static async Task<Ok<Page<MachineEventItem>>> ListEventsAsync(
        HttpContext http, MachineEventReader reader, CancellationToken cancellationToken, Guid? facilityId = null,
        Guid? assetId = null, bool? needsReview = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await reader.ListAsync(
            http.GetSession(), new MachineEventFilter(facilityId, assetId, needsReview), new PageRequest(page, pageSize),
            cancellationToken));

    private static async Task<Ok<MachineEventItem>> ReviewEventAsync(
        Guid id, MachineEventReview review, HttpContext http, MachineReviewService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReviewAsync(
            http.GetSession(), id, review, WriteKeys.Read(http.Request, $"ReviewMachineEvent:{id}", review),
            Collection(http, "machine-events"), cancellationToken));

    private static async Task<Ok<MachineAlarmItem>> EndAlarmAsync(
        Guid id, MachineAlarmEnd end, HttpContext http, MachineReviewService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.EndAsync(
            http.GetSession(), id, end, WriteKeys.Read(http.Request, $"EndMachineAlarm:{id}", end),
            Collection(http, "machine-events"), cancellationToken));

    private static async Task<Ok<AssetSignals>> ReadSignalsAsync(
        Guid id, HttpContext http, AssetSignalReader reader, CancellationToken cancellationToken) =>
        TypedResults.Ok(await reader.ReadAsync(http.GetSession(), id, cancellationToken));

    private static string Collection(HttpContext http, string name) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/{name}";
}
