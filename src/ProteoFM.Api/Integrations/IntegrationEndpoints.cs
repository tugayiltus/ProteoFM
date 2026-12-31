using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.Integrations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reports;

namespace ProteoFM.Api.Integrations;

/// <summary>What the administrator does with the connections to outside systems.</summary>
internal static class IntegrationEndpoints
{
    public static void MapIntegrations(this IEndpointRouteBuilder organization)
    {
        var connectors = organization.MapGroup("/integrations/connectors");
        connectors.MapGet("", ListAsync).WithName("ListConnectors");
        connectors.MapPost("", CreateAsync).WithName("CreateConnector");
        connectors.MapGet("/{id:guid}", ReadAsync).WithName("GetConnector");
        connectors.MapPost("/{id:guid}/key", ReplaceKeyAsync).WithName("ReplaceConnectorKey");
        connectors.MapPut("/{id:guid}/webhook", SetWebhookAsync).WithName("SetConnectorWebhook");
        connectors.MapPost("/{id:guid}/revoke", RevokeAsync).WithName("RevokeConnector").AllowAfterTrial();
        connectors.MapPost("/{id:guid}/sync", SyncAsync).WithName("SyncConnector");
        connectors.MapGet("/{id:guid}/differences", CompareAsync).WithName("CompareConnector");

        var reviews = organization.MapGroup("/integrations/sku-reviews");
        reviews.MapGet("", ListReviewsAsync).WithName("ListSkuReviews");
        reviews.MapGet("/{id:guid}", ReadReviewAsync).WithName("GetSkuReview");
        reviews.MapPost("/{id:guid}/map", MapReviewAsync).WithName("MapSkuReview");
        reviews.MapPost("/{id:guid}/dismiss", DismissReviewAsync).WithName("DismissSkuReview");
        organization.MapGet("/quick-parts", ListQuickPartsAsync).WithName("ListQuickParts");

        var people = organization.MapGroup("/integrations/people");
        people.MapGet("", ListPeopleAsync).WithName("ListOutsidePeople");
        people.MapPost("", MatchPersonAsync).WithName("MatchOutsidePerson");
        people.MapDelete("/{id:guid}", RemovePersonAsync).WithName("RemoveOutsidePerson");

        var events = organization.MapGroup("/integrations/events");
        events.MapGet("", ListEventsAsync).WithName("ListInboxEvents");
        events.MapGet("/{id:guid}", ReadEventAsync).WithName("GetInboxEvent");
        events.MapPost("/{id:guid}/replay", ReplayEventAsync).WithName("ReplayInboxEvent");
        events.MapPost("/{id:guid}/dismiss", DismissEventAsync).WithName("DismissInboxEvent");

        organization.MapPost("/integrations/test", TestAsync).WithName("TestConnector");
        var deliveries = organization.MapGroup("/integrations/deliveries");
        deliveries.MapGet("", ListDeliveriesAsync).WithName("ListDeliveries");
        deliveries.MapGet("/{id:guid}", ReadDeliveryAsync).WithName("GetDelivery");
        deliveries.MapPost("/{id:guid}/replay", ReplayDeliveryAsync).WithName("ReplayDelivery");
    }

    private static string Connectors(HttpContext http) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/integrations/connectors";

    private static string Deliveries(HttpContext http) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/integrations/deliveries";

    private static string EventAt(HttpContext http, Guid id) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/integrations/events/{id}";

    private static string People(HttpContext http) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/integrations/people";

    private static async Task<Ok<Page<OutsidePersonItem>>> ListPeopleAsync(
        HttpContext http, OutsidePersonService service, CancellationToken cancellationToken, string? sourceSystem = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(
            http.GetSession(), sourceSystem, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<OutsidePersonItem>> MatchPersonAsync(
        NewOutsidePerson input, HttpContext http, OutsidePersonService service, CancellationToken cancellationToken)
    {
        var item = await service.MatchAsync(
            http.GetSession(), input, WriteKeys.Read(http.Request, "MatchOutsidePerson", input), People(http),
            cancellationToken);
        return TypedResults.Created($"{People(http)}/{item.Id}", item);
    }

    private static async Task<NoContent> RemovePersonAsync(
        Guid id, HttpContext http, OutsidePersonService service, CancellationToken cancellationToken)
    {
        await service.RemoveAsync(http.GetSession(), id, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<Page<ConnectorItem>>> ListAsync(
        HttpContext http, ConnectorService service, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(http.GetSession(), new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<ConnectorItem>> ReadAsync(
        Guid id, HttpContext http, ConnectorService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Created<IssuedKey>> CreateAsync(
        NewConnector input, HttpContext http, ConnectorService service, CancellationToken cancellationToken)
    {
        var created = await service.CreateAsync(
            http.GetSession(), input, WriteKeys.Read(http.Request, "CreateConnector", input), Connectors(http),
            cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return TypedResults.Created($"{Connectors(http)}/{created.Connector.Id}", created);
    }

    private static async Task<Ok<IssuedKey>> ReplaceKeyAsync(
        Guid id, KeyReplacement input, HttpContext http, ConnectorService service, CancellationToken cancellationToken)
    {
        var issued = await service.ReplaceKeyAsync(
            http.GetSession(), id, input, WriteKeys.Read(http.Request, $"ReplaceConnectorKey:{id}", input),
            Connectors(http), cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(issued);
    }

    private static async Task<Ok<WebhookSettings>> SetWebhookAsync(
        Guid id, WebhookChange input, HttpContext http, ConnectorService service, CancellationToken cancellationToken)
    {
        var settings = await service.SetWebhookAsync(
            http.GetSession(), id, input, WriteKeys.Read(http.Request, $"SetConnectorWebhook:{id}", input),
            Connectors(http), cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return TypedResults.Ok(settings);
    }

    private static async Task<Ok<ConnectorItem>> RevokeAsync(
        Guid id, RecordVersion seen, HttpContext http, ConnectorService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.RevokeAsync(
            http.GetSession(), id, seen.Version, WriteKeys.Read(http.Request, $"RevokeConnector:{id}", seen),
            Connectors(http), cancellationToken));

    private static async Task<Ok<Page<InboxItem>>> ListEventsAsync(
        HttpContext http, InboxAdministration inbox, CancellationToken cancellationToken, InboxState? state = null,
        Guid? connectorId = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await inbox.ListAsync(
            http.GetSession(), state, connectorId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<InboxDetails>> ReadEventAsync(
        Guid id, HttpContext http, InboxAdministration inbox, CancellationToken cancellationToken) =>
        TypedResults.Ok(await inbox.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<InboxItem>> ReplayEventAsync(
        Guid id, RecordVersion seen, HttpContext http, InboxAdministration inbox, CancellationToken cancellationToken) =>
        TypedResults.Ok(await inbox.ReplayAsync(
            http.GetSession(), id, seen.Version, WriteKeys.Read(http.Request, $"ReplayInboxEvent:{id}", seen),
            EventAt(http, id), cancellationToken));

    private static async Task<Ok<InboxItem>> DismissEventAsync(
        Guid id, RecordVersion seen, HttpContext http, InboxAdministration inbox, CancellationToken cancellationToken) =>
        TypedResults.Ok(await inbox.DismissAsync(
            http.GetSession(), id, seen.Version, WriteKeys.Read(http.Request, $"DismissInboxEvent:{id}", seen),
            EventAt(http, id), cancellationToken));

    private static string ReviewAt(HttpContext http, Guid id) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/integrations/sku-reviews/{id}";

    /// <summary>Needs no key against repeats: a record that came before changes nothing.</summary>
    private static async Task<Ok<SyncResult>> SyncAsync(
        Guid id, HttpContext http, ErpSyncService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.RunAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<InboxDifferences>> CompareAsync(
        Guid id, InboxKind kind, HttpContext http, ErpSyncService service, CancellationToken cancellationToken,
        DateTimeOffset? since = null) =>
        TypedResults.Ok(await service.CompareAsync(http.GetSession(), id, kind, since?.ToUniversalTime(), cancellationToken));

    private static async Task<Ok<Page<SkuReviewItem>>> ListReviewsAsync(
        HttpContext http, SkuReviewService service, CancellationToken cancellationToken, SkuReviewState? state = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(
            http.GetSession(), state, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<SkuReviewItem>> ReadReviewAsync(
        Guid id, HttpContext http, SkuReviewService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<SkuReviewItem>> MapReviewAsync(
        Guid id, SkuMapping input, HttpContext http, SkuReviewService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.MapAsync(
            http.GetSession(), id, input, WriteKeys.Read(http.Request, $"MapSkuReview:{id}", input), ReviewAt(http, id),
            cancellationToken));

    private static async Task<Ok<SkuReviewItem>> DismissReviewAsync(
        Guid id, RecordVersion seen, HttpContext http, SkuReviewService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.DismissAsync(
            http.GetSession(), id, seen.Version, WriteKeys.Read(http.Request, $"DismissSkuReview:{id}", seen),
            ReviewAt(http, id), cancellationToken));

    private static async Task<Ok<Page<QuickPartItem>>> ListQuickPartsAsync(
        HttpContext http, QuickPartService service, CancellationToken cancellationToken, Guid? warehouseId = null,
        Guid? assetId = null, string? search = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(
            http.GetSession(), new QuickPartFilter(warehouseId, assetId, search), new PageRequest(page, pageSize),
            cancellationToken));

    private static async Task<Created<DeliveryItem>> TestAsync(
        IntegrationTest input, HttpContext http, DeliveryService service, CancellationToken cancellationToken)
    {
        var created = await service.TestAsync(
            http.GetSession(), input, WriteKeys.Read(http.Request, "TestConnector", input), Deliveries(http),
            cancellationToken);
        return TypedResults.Created($"{Deliveries(http)}/{created.Id}", created);
    }

    private static async Task<Ok<Page<DeliveryItem>>> ListDeliveriesAsync(
        HttpContext http, DeliveryService service, CancellationToken cancellationToken, DeliveryState? state = null,
        Guid? connectorId = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(
            http.GetSession(), state, connectorId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<DeliveryDetails>> ReadDeliveryAsync(
        Guid id, HttpContext http, DeliveryService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<DeliveryItem>> ReplayDeliveryAsync(
        Guid id, RecordVersion seen, HttpContext http, DeliveryService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReplayAsync(
            http.GetSession(), id, seen.Version, WriteKeys.Read(http.Request, $"ReplayDelivery:{id}", seen),
            $"{Deliveries(http)}/{id}", cancellationToken));
}
