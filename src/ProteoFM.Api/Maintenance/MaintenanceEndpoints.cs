using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.Maintenance;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Maintenance;

/// <summary>Maintenance plans, their periods, and what an asset shows of them.</summary>
internal static class MaintenanceEndpoints
{
    public static void MapMaintenance(this IEndpointRouteBuilder organization)
    {
        var plans = organization.MapGroup("/maintenance-plans");
        plans.MapGet("/", ListAsync).WithName("ListMaintenancePlans");
        plans.MapPost("/", CreateAsync).WithName("CreateMaintenancePlan");
        plans.MapPost("/preview", PreviewAsync).WithName("PreviewMaintenancePlan");
        plans.MapGet("/{id:guid}", ReadAsync).WithName("GetMaintenancePlan");
        plans.MapPut("/{id:guid}", ChangeAsync).WithName("ChangeMaintenancePlan");
        plans.MapGet("/{id:guid}/conflicts", ReadConflictsAsync).WithName("ListMaintenanceConflicts");
        plans.MapPost("/{id:guid}/publish", PublishAsync).WithName("PublishMaintenancePlan");
        plans.MapPost("/{id:guid}/suspend", SuspendAsync).WithName("SuspendMaintenancePlan").AllowAfterTrial();
        plans.MapPost("/{id:guid}/resume", ResumeAsync).WithName("ResumeMaintenancePlan");
        plans.MapGet("/{id:guid}/occurrences/{periodOn}", ReadOccurrenceAsync).WithName("GetMaintenanceOccurrence");
        plans.MapPost("/{id:guid}/occurrences/{periodOn}/reschedule", RescheduleAsync)
            .WithName("RescheduleMaintenanceOccurrence");

        var occurrences = organization.MapGroup("/maintenance-occurrences");
        occurrences.MapGet("/", ListOccurrencesAsync).WithName("ListMaintenanceOccurrences");
        occurrences.MapGet("/summary", CountOccurrencesAsync).WithName("CountMaintenanceOccurrences");
        organization.MapGet("/assets/{id:guid}/maintenance", ReadAssetAsync).WithName("GetAssetMaintenance");
    }

    private static async Task<Ok<Page<MaintenancePlanItem>>> ListAsync(
        HttpContext http, MaintenanceReader reader, CancellationToken cancellationToken, string? search = null,
        Guid? facilityId = null, Guid? assetId = null, MaintenancePlanState? state = null, int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("state", state));
        return TypedResults.Ok(await reader.ListAsync(
            http.GetSession(), new(search, facilityId, assetId, state), new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Created<MaintenancePlanDetails>> CreateAsync(
        NewMaintenancePlan plan, HttpContext http, MaintenancePlanService service, CancellationToken cancellationToken)
    {
        var details = await service.CreateAsync(
            http.GetSession(), plan, WriteKeys.Read(http.Request, "CreateMaintenancePlan", plan), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{details.Id}", details);
    }

    private static async Task<Ok<MaintenancePreview>> PreviewAsync(
        NewMaintenancePlan plan, HttpContext http, MaintenancePlanService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.PreviewAsync(http.GetSession(), plan, cancellationToken));

    private static async Task<Ok<MaintenancePlanDetails>> ReadAsync(
        Guid id, HttpContext http, MaintenanceReader reader, CancellationToken cancellationToken) =>
        TypedResults.Ok(await reader.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<MaintenancePlanDetails>> ChangeAsync(
        Guid id, MaintenancePlanChange change, HttpContext http, MaintenancePlanService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ChangeAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"ChangeMaintenancePlan:{id}", change),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<IReadOnlyList<MaintenanceConflict>>> ReadConflictsAsync(
        Guid id, HttpContext http, MaintenancePlanService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReadConflictsAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<MaintenancePlanDetails>> PublishAsync(
        Guid id, MaintenancePlanStep step, HttpContext http, MaintenancePlanService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.PublishAsync(
            http.GetSession(), id, step, WriteKeys.Read(http.Request, $"PublishMaintenancePlan:{id}", step),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<MaintenancePlanDetails>> SuspendAsync(
        Guid id, MaintenancePlanSuspension suspension, HttpContext http, MaintenancePlanService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.SuspendAsync(
            http.GetSession(), id, suspension, WriteKeys.Read(http.Request, $"SuspendMaintenancePlan:{id}", suspension),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<MaintenancePlanDetails>> ResumeAsync(
        Guid id, MaintenancePlanStep step, HttpContext http, MaintenancePlanService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ResumeAsync(
            http.GetSession(), id, step, WriteKeys.Read(http.Request, $"ResumeMaintenancePlan:{id}", step),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<MaintenanceOccurrenceDetails>> ReadOccurrenceAsync(
        Guid id, DateOnly periodOn, HttpContext http, MaintenanceCalendar calendar,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await calendar.ReadAsync(http.GetSession(), id, periodOn, cancellationToken));

    private static async Task<Ok<MaintenancePlanDetails>> RescheduleAsync(
        Guid id, DateOnly periodOn, MaintenanceReschedule change, HttpContext http, MaintenanceRescheduling service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.MoveAsync(
            http.GetSession(), id, periodOn, change,
            WriteKeys.Read(http.Request, $"RescheduleMaintenanceOccurrence:{id}:{periodOn:yyyy-MM-dd}", change),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<Page<MaintenanceOccurrenceItem>>> ListOccurrencesAsync(
        DateOnly from, DateOnly to, HttpContext http, MaintenanceCalendar calendar, CancellationToken cancellationToken,
        Guid? facilityId = null, Guid? assetId = null, Guid? planId = null, Guid? categoryId = null,
        MaintenanceStatus? status = null, int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("status", status));
        return TypedResults.Ok(await calendar.ListAsync(
            http.GetSession(), new(from, to, facilityId, assetId, planId, categoryId, status),
            new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Ok<IReadOnlyList<MaintenanceCount>>> CountOccurrencesAsync(
        DateOnly from, DateOnly to, HttpContext http, MaintenanceCalendar calendar, CancellationToken cancellationToken,
        Guid? facilityId = null, Guid? assetId = null, Guid? planId = null, Guid? categoryId = null,
        MaintenanceStatus? status = null)
    {
        QueryValues.Check(("status", status));
        return TypedResults.Ok(await calendar.CountAsync(
            http.GetSession(), new(from, to, facilityId, assetId, planId, categoryId, status), cancellationToken));
    }

    private static async Task<Ok<AssetMaintenance>> ReadAssetAsync(
        Guid id, HttpContext http, MaintenanceCalendar calendar, CancellationToken cancellationToken) =>
        TypedResults.Ok(await calendar.ReadAssetAsync(http.GetSession(), id, cancellationToken));

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/maintenance-plans";
}
