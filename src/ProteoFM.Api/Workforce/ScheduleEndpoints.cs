using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Api.Workforce;

/// <summary>The time of people for work: what is free, what is booked, and what the assistant proposes.</summary>
internal static class ScheduleEndpoints
{
    public static void MapSchedule(this IEndpointRouteBuilder organization)
    {
        var schedule = organization.MapGroup("/work-schedule");
        schedule.MapGet("/capacity", ReadCapacityAsync).WithName("GetCapacity");
        schedule.MapGet("/pool", ReadPoolAsync).WithName("ListSchedulePool");

        var bookings = organization.MapGroup("/bookings");
        bookings.MapPost("/", BookAsync).WithName("CreateBooking");
        bookings.MapPost("/preview", PreviewAsync).WithName("PreviewBooking");
        bookings.MapGet("/{id:guid}", ReadAsync).WithName("GetBooking");
        bookings.MapPost("/{id:guid}/move", MoveAsync).WithName("MoveBooking");
        bookings.MapPost("/{id:guid}/handover", HandOverAsync).WithName("HandOverBooking");
        bookings.MapPost("/{id:guid}/release", ReleaseAsync).WithName("ReleaseBooking");
        organization.MapGet("/work-orders/{id:guid}/handovers", ReadHandoversAsync).WithName("ListShiftHandovers");

        organization.MapGet("/assignment-policies/{facilityId:guid}", ReadPolicyAsync).WithName("GetAssignmentPolicy");
        organization.MapPut("/assignment-policies/{facilityId:guid}", ChangePolicyAsync)
            .WithName("ChangeAssignmentPolicy");
        organization.MapPost("/dispatch/preview", PreviewDispatchAsync).WithName("PreviewDispatch");
        organization.MapPost("/dispatch", DispatchAsync).WithName("DispatchWorkOrders");
    }

    private static async Task<Ok<Capacity>> ReadCapacityAsync(
        Guid facilityId, HttpContext http, ScheduleReader reader, CancellationToken cancellationToken,
        Guid? teamId = null, Guid? departmentId = null, string? search = null, DateOnly? from = null, int? days = null,
        Guid? memberId = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await reader.ReadCapacityAsync(
            http.GetSession(), new(facilityId, teamId, departmentId, search, from, days, memberId),
            new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<Page<PoolItem>>> ReadPoolAsync(
        Guid facilityId, HttpContext http, ScheduleReader reader, CancellationToken cancellationToken,
        PoolKind kind = PoolKind.Unassigned, Guid? teamId = null, Guid? departmentId = null, Guid? workTypeId = null,
        string? search = null, int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("kind", kind));
        return TypedResults.Ok(await reader.ReadPoolAsync(
            http.GetSession(), new(facilityId, kind, teamId, departmentId, workTypeId, search),
            new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Created<BookingItem>> BookAsync(
        NewBooking booking, HttpContext http, BookingService service, CancellationToken cancellationToken)
    {
        var item = await service.BookAsync(
            http.GetSession(), booking, WriteKeys.Read(http.Request, "CreateBooking", booking), Bookings(http),
            cancellationToken);
        return TypedResults.Created($"{Bookings(http)}/{item.Id}", item);
    }

    private static async Task<Ok<BookingPreview>> PreviewAsync(
        BookingQuestion question, HttpContext http, BookingService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.PreviewAsync(http.GetSession(), question, cancellationToken));

    private static async Task<Ok<BookingItem>> ReadAsync(
        Guid id, HttpContext http, BookingService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<BookingItem>> MoveAsync(
        Guid id, BookingMove change, HttpContext http, BookingService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.MoveAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"MoveBooking:{id}", change), Bookings(http),
            cancellationToken));

    private static async Task<Ok<BookingItem>> HandOverAsync(
        Guid id, BookingHandover change, HttpContext http, BookingService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.HandOverAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"HandOverBooking:{id}", change),
            Bookings(http), cancellationToken));

    private static async Task<Ok<BookingItem>> ReleaseAsync(
        Guid id, BookingRelease change, HttpContext http, BookingService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReleaseAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"ReleaseBooking:{id}", change),
            Bookings(http), cancellationToken));

    private static async Task<Ok<IReadOnlyList<ShiftHandoverItem>>> ReadHandoversAsync(
        Guid id, HttpContext http, BookingService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReadHandoversAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<AssignmentPolicyItem>> ReadPolicyAsync(
        Guid facilityId, HttpContext http, AssignmentPolicyService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReadAsync(http.GetSession(), facilityId, cancellationToken));

    private static async Task<Ok<AssignmentPolicyItem>> ChangePolicyAsync(
        Guid facilityId, AssignmentPolicyChange change, HttpContext http, AssignmentPolicyService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ChangeAsync(
            http.GetSession(), facilityId, change,
            WriteKeys.Read(http.Request, $"ChangeAssignmentPolicy:{facilityId}", change),
            $"/api/v1/orgs/{http.GetSession().TenantId}/assignment-policies/{facilityId}", cancellationToken));

    private static async Task<Ok<DispatchPlan>> PreviewDispatchAsync(
        DispatchQuestion question, HttpContext http, DispatchService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.PreviewAsync(http.GetSession(), question, cancellationToken));

    private static async Task<Ok<IReadOnlyList<BulkResult>>> DispatchAsync(
        Dispatch dispatch, HttpContext http, DispatchService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.DispatchAsync(
            http.GetSession(), dispatch, WriteKeys.Read(http.Request, "DispatchWorkOrders", dispatch), Bookings(http),
            cancellationToken));

    private static string Bookings(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/bookings";
}
