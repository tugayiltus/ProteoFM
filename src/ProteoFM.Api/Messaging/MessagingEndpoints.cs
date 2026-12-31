using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Files;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.Files;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Messaging;
using ProteoFM.Modules.Notifications;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Messaging;

/// <summary>Conversations between members. The comments of work are separate and stay with the work.</summary>
internal static class MessagingEndpoints
{
    public static void MapMessaging(this IEndpointRouteBuilder organization)
    {
        var conversations = organization.MapGroup("/conversations");
        conversations.MapGet("", ListAsync).WithName("ListConversations");
        conversations.MapPost("", OpenAsync).WithName("OpenConversation");
        conversations.MapGet("/people", ListPeopleAsync).WithName("ListMessagingPeople");
        conversations.MapGet("/departments", ListDepartmentsAsync).WithName("ListMessagingDepartments");
        conversations.MapGet("/{id:guid}", FindAsync).WithName("GetConversation");
        conversations.MapGet("/{id:guid}/people", ListMembersAsync).WithName("ListConversationPeople");
        conversations.MapGet("/{id:guid}/messages", ListMessagesAsync).WithName("ListMessages");
        conversations.MapPost("/{id:guid}/messages", SendAsync).WithName("SendMessage");
        conversations.MapPut("/{id:guid}/read", MarkReadAsync).WithName("MarkConversationRead").AllowAfterTrial();
        conversations.MapPut("/{id:guid}/mute", MuteAsync).WithName("MuteConversation").AllowAfterTrial();
        organization.MapGet("/messages/live", FollowAsync).WithName("FollowMessages");
        organization.MapPost("/messages/files", UploadAsync).WithName("UploadMessageFile")
            .Accepts<Stream>(FileEndpoints.EveryType);
        organization.MapGet("/messages/preference", ReadPreferenceAsync).WithName("GetMessagePreference");
        organization.MapPut("/messages/preference", UpdatePreferenceAsync).WithName("UpdateMessagePreference")
            .AllowAfterTrial();
    }

    private static async Task<Ok<Page<ConversationItem>>> ListAsync(
        HttpContext http, ConversationService service, CancellationToken cancellationToken, string? search = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(http.GetSession(), search, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<ConversationItem>> OpenAsync(
        ConversationTarget target, HttpContext http, ConversationService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.OpenAsync(http.GetSession(), target, cancellationToken));

    private static async Task<Ok<Page<PersonItem>>> ListPeopleAsync(
        HttpContext http, ConversationService service, CancellationToken cancellationToken, string? search = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ListPeopleAsync(
            http.GetSession(), search, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<IReadOnlyList<MessagingDepartment>>> ListDepartmentsAsync(
        HttpContext http, ConversationService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ListDepartmentsAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<ConversationItem>> FindAsync(
        Guid id, HttpContext http, ConversationService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.FindAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<Page<ConversationPerson>>> ListMembersAsync(
        Guid id, HttpContext http, PresenceReader reader, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await reader.ListAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<MessagePage>> ListMessagesAsync(
        Guid id, HttpContext http, MessageService service, CancellationToken cancellationToken, long? after = null,
        long? before = null, int? limit = null) =>
        TypedResults.Ok(await service.ListAsync(
            http.GetSession(), id, new MessageRange(after, before, limit), cancellationToken));

    private static async Task<Created<MessageItem>> SendAsync(
        Guid id, NewMessage message, HttpContext http, MessageService service, CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        var collection = $"/api/v1/orgs/{session.TenantId}/conversations/{id}/messages";
        return TypedResults.Created(collection, await service.SendAsync(
            session, id, message, WriteKeys.Read(http.Request, $"SendMessage:{id}", message), collection,
            cancellationToken));
    }

    private static async Task<NoContent> MarkReadAsync(
        Guid id, ReadMark mark, HttpContext http, ConversationService service, CancellationToken cancellationToken)
    {
        await service.MarkReadAsync(http.GetSession(), id, mark, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> MuteAsync(
        Guid id, MuteChoice choice, HttpContext http, ConversationService service, CancellationToken cancellationToken)
    {
        await service.MuteAsync(http.GetSession(), id, choice, cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>Stays open as server-sent events. The end of the server ends it too, so a restart waits for nobody.</summary>
    private static async Task<ServerSentEventsResult<LiveSignal>> FollowAsync(
        HttpContext http, LiveMessages live, LiveConnections connections, IHostApplicationLifetime lifetime,
        CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        await live.RequireAsync(session, cancellationToken);
        http.Response.RegisterForDispose(connections.Enter(session, "message.too_many_connections"));
        var end = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.ApplicationStopping);
        http.Response.RegisterForDispose(end);
        return TypedResults.ServerSentEvents(live.FollowAsync(session, end.Token));
    }

    private static async Task<Created<FileItem>> UploadAsync(
        string name, HttpContext http, FileService files, CancellationToken cancellationToken)
    {
        var session = http.GetSession();
        var collection = $"/api/v1/orgs/{session.TenantId}/files";
        var created = await files.AddForMessageAsync(
            session, FileEndpoints.ReadUpload(http.Request, name),
            FileEndpoints.ReadKey(http.Request, "UploadMessageFile", name), collection, cancellationToken);
        return TypedResults.Created($"{collection}/{created.Id}/content", created);
    }

    private static async Task<Ok<MessagePreference>> ReadPreferenceAsync(
        HttpContext http, NotificationService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReadMessagePreferenceAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<MessagePreference>> UpdatePreferenceAsync(
        MessagePreference preference, HttpContext http, NotificationService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.UpdateMessagePreferenceAsync(http.GetSession(), preference, cancellationToken));
}
