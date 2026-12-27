using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Notifications;

/// <summary>What the signed-in person is told, and what they want to be told. Nobody reaches those of another.</summary>
internal static class NotificationEndpoints
{
    public static void MapNotifications(this IEndpointRouteBuilder organization)
    {
        organization.MapGet("/notifications", ListAsync).WithName("ListNotifications");
        organization.MapGet("/notifications/unread-count", CountAsync).WithName("GetUnreadNotificationCount");
        organization.MapPost("/notifications/{id:guid}/read", MarkReadAsync).WithName("MarkNotificationRead").AllowAfterTrial();
        organization.MapPost("/notifications/read-all", MarkAllReadAsync).WithName("MarkAllNotificationsRead").AllowAfterTrial();
        organization.MapGet("/notification-preferences", ReadPreferencesAsync).WithName("GetNotificationPreferences");
        organization.MapPut("/notification-preferences", UpdatePreferencesAsync)
            .WithName("UpdateNotificationPreferences").AllowAfterTrial();
        organization.MapGet("/notification-preferences/mail", ReadMailPreferencesAsync).WithName("GetMailPreferences");
        organization.MapPut("/notification-preferences/mail", UpdateMailPreferencesAsync)
            .WithName("UpdateMailPreferences").AllowAfterTrial();
    }

    private static async Task<Ok<Page<NotificationItem>>> ListAsync(
        HttpContext http, NotificationService service, CancellationToken cancellationToken, bool unreadOnly = false,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(
            http.GetSession(), unreadOnly, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<UnreadCount>> CountAsync(
        HttpContext http, NotificationService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.CountUnreadAsync(http.GetSession(), cancellationToken));

    private static async Task<NoContent> MarkReadAsync(
        Guid id, HttpContext http, NotificationService service, CancellationToken cancellationToken)
    {
        await service.MarkReadAsync(http.GetSession(), id, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> MarkAllReadAsync(
        HttpContext http, NotificationService service, CancellationToken cancellationToken)
    {
        await service.MarkAllReadAsync(http.GetSession(), cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<NotificationPreferences>> ReadPreferencesAsync(
        HttpContext http, NotificationService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReadPreferencesAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<NotificationPreferences>> UpdatePreferencesAsync(
        NotificationPreferences preferences, HttpContext http, NotificationService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.UpdatePreferencesAsync(http.GetSession(), preferences, cancellationToken));

    private static async Task<Ok<MailPreferences>> ReadMailPreferencesAsync(
        HttpContext http, NotificationService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReadMailPreferencesAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<MailPreferences>> UpdateMailPreferencesAsync(
        MailPreferences preferences, HttpContext http, NotificationService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.UpdateMailPreferencesAsync(http.GetSession(), preferences, cancellationToken));
}
