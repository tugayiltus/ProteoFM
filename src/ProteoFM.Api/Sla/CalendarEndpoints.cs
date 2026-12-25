using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Locations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Sla;

namespace ProteoFM.Api.Sla;

internal static class CalendarEndpoints
{
    public static void MapCalendars(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/sla/calendars");
        group.MapGet("", ListAsync).WithName("ListCalendars");
        group.MapPost("", CreateAsync).WithName("CreateCalendarDraft");
        group.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateCalendarDraft");
        group.MapDelete("/{id:guid}", DeleteAsync).WithName("DeleteCalendarDraft");
        group.MapPost("/{id:guid}/publish", PublishAsync).WithName("PublishCalendar");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/sla/calendars";

    private static async Task<Ok<Page<CalendarItem>>> ListAsync(
        HttpContext http, CalendarService calendars, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await calendars.ListAsync(http.GetSession(), new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<CalendarItem>> CreateAsync(
        NewCalendarDraft request, HttpContext http, CalendarService calendars, CancellationToken cancellationToken)
    {
        var created = await calendars.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateCalendarDraft", request), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<CalendarItem>> UpdateAsync(
        Guid id, CalendarDraftChange change, HttpContext http, CalendarService calendars,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await calendars.UpdateAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"UpdateCalendarDraft:{id}", change),
            Collection(http), cancellationToken));

    private static async Task<NoContent> DeleteAsync(
        Guid id, int version, HttpContext http, CalendarService calendars, CancellationToken cancellationToken)
    {
        await calendars.DeleteAsync(http.GetSession(), id, version, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<CalendarItem>> PublishAsync(
        Guid id, VersionBody body, HttpContext http, CalendarService calendars, CancellationToken cancellationToken) =>
        TypedResults.Ok(await calendars.PublishAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"PublishCalendar:{id}", body),
            Collection(http), cancellationToken));
}
