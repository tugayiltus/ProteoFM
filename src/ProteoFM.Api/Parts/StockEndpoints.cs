using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Reports;
using ProteoFM.Modules.Parts;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Reports;

namespace ProteoFM.Api.Parts;

internal static class StockEndpoints
{
    public static void MapStock(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/stock");
        group.MapGet("", ListAsync).WithName("ListStock");
        group.MapGet("/movements", ListMovementsAsync).WithName("ListStockMovements");
        group.MapGet("/export", ExportAsync).WithName("ExportStock")
            .Produces<Stream>(StatusCodes.Status200OK, ReportExportService.CsvType, ReportExportService.XlsxType);
        group.MapGet("/movements/export", ExportMovementsAsync).WithName("ExportStockMovements")
            .Produces<Stream>(StatusCodes.Status200OK, ReportExportService.CsvType, ReportExportService.XlsxType);
        group.MapGet("/slow", ListSlowAsync).WithName("ListSlowParts");
        group.MapGet("/window-needs", ReadWindowAsync).WithName("ListWindowNeeds");
        group.MapPost("/receive", ReceiveAsync).WithName("ReceiveStock");
        group.MapPost("/transfer", TransferAsync).WithName("TransferStock");
        group.MapPost("/count", CountAsync).WithName("CountStock");
        group.MapGet("/reservations", ListReservationsAsync).WithName("ListStockReservations");
        group.MapPost("/reserve", ReserveAsync).WithName("ReserveStock");
        group.MapPost("/reservations/{id:guid}/release", ReleaseAsync).WithName("ReleaseStock");
        group.MapPost("/issue", IssueAsync).WithName("IssueStock");
        group.MapPost("/return", ReturnAsync).WithName("ReturnStock");

        group.MapGet("/serials", ListSerialsAsync).WithName("ListStockSerials");

        var proposals = group.MapGroup("/proposals");
        proposals.MapGet("", ListProposalsAsync).WithName("ListStockProposals");
        proposals.MapGet("/{id:guid}", ReadProposalAsync).WithName("GetStockProposal");
        proposals.MapPost("/{id:guid}/accept", AcceptAsync).WithName("AcceptStockProposal");
        proposals.MapPost("/{id:guid}/dismiss", DismissAsync).WithName("DismissStockProposal");

        var work = organization.MapGroup("/work-orders/{id:guid}/parts");
        work.MapGet("", ReadWorkAsync).WithName("GetWorkOrderParts");
        work.MapPut("/{partId:guid}", SetNeedAsync).WithName("SetWorkOrderPart");
        organization.MapGet("/work-orders/{id:guid}/materials", ReadMaterialsAsync).WithName("GetWorkOrderMaterials");
    }

    private static async Task<Ok<WorkMaterialItem>> ReadMaterialsAsync(
        Guid id, HttpContext http, WorkMaterialService materials, CancellationToken cancellationToken) =>
        TypedResults.Ok(await materials.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<IReadOnlyList<WindowNeed>>> ReadWindowAsync(
        Guid facilityId, DateTimeOffset from, DateTimeOffset until, HttpContext http, WindowNeedService needs,
        CancellationToken cancellationToken, Guid? assetId = null) =>
        TypedResults.Ok(await needs.ReadAsync(
            http.GetSession(), new NeedWindow(facilityId, from, until, assetId), cancellationToken));

    private static string Ledger(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/stock/movements";

    private static string Reservations(HttpContext http) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/stock/reservations";

    private static async Task<Ok<Page<StockItem>>> ListAsync(
        HttpContext http, StockQueries stock, CancellationToken cancellationToken, Guid? partId = null,
        Guid? facilityId = null, Guid? warehouseId = null, Guid? binId = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await stock.ListAsync(
            http.GetSession(), new StockFilter(partId, facilityId, warehouseId, binId), new PageRequest(page, pageSize),
            cancellationToken));

    private static async Task<Ok<Page<StockMovementItem>>> ListMovementsAsync(
        HttpContext http, StockQueries stock, CancellationToken cancellationToken, Guid? partId = null,
        Guid? facilityId = null, Guid? warehouseId = null, Guid? binId = null, Guid? workOrderId = null,
        StockMovementKind? kind = null, DateTimeOffset? from = null, DateTimeOffset? until = null, int? page = null,
        int? pageSize = null)
    {
        QueryValues.Check(("kind", kind));
        return TypedResults.Ok(await stock.ListMovementsAsync(
            http.GetSession(), new MovementFilter(partId, facilityId, warehouseId, binId, workOrderId, kind, from, until),
            new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<FileContentHttpResult> ExportAsync(
        ExportFormat format, HttpContext http, StockExportService service, CancellationToken cancellationToken,
        string? language = null, Guid? partId = null, Guid? facilityId = null, Guid? warehouseId = null,
        Guid? binId = null)
    {
        QueryValues.Check(("format", format));
        return http.Download(await service.ExportStockAsync(
            http.GetSession(), new StockFilter(partId, facilityId, warehouseId, binId), format, language,
            cancellationToken));
    }

    private static async Task<FileContentHttpResult> ExportMovementsAsync(
        ExportFormat format, HttpContext http, StockExportService service, CancellationToken cancellationToken,
        string? language = null, Guid? partId = null, Guid? facilityId = null, Guid? warehouseId = null,
        Guid? binId = null, Guid? workOrderId = null, StockMovementKind? kind = null, DateTimeOffset? from = null,
        DateTimeOffset? until = null)
    {
        QueryValues.Check(("format", format), ("kind", kind));
        return http.Download(await service.ExportMovementsAsync(
            http.GetSession(), new MovementFilter(partId, facilityId, warehouseId, binId, workOrderId, kind, from, until),
            format, language, cancellationToken));
    }

    private static async Task<Ok<Page<SlowPartItem>>> ListSlowAsync(
        HttpContext http, StockQueries stock, CancellationToken cancellationToken, int days = StockRules.SlowDays,
        Guid? facilityId = null, Guid? warehouseId = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await stock.ListSlowAsync(
            http.GetSession(), days, facilityId, warehouseId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<StockChange>> ReceiveAsync(
        StockReceipt body, HttpContext http, StockService stock, CancellationToken cancellationToken) =>
        TypedResults.Ok(await stock.ReceiveAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "ReceiveStock", body), Ledger(http),
            cancellationToken));

    private static async Task<Ok<StockChange>> TransferAsync(
        StockTransfer body, HttpContext http, StockService stock, CancellationToken cancellationToken) =>
        TypedResults.Ok(await stock.TransferAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "TransferStock", body), Ledger(http),
            cancellationToken));

    private static async Task<Ok<StockChange>> CountAsync(
        StockCount body, HttpContext http, StockService stock, CancellationToken cancellationToken) =>
        TypedResults.Ok(await stock.CountAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "CountStock", body), Ledger(http), cancellationToken));

    private static async Task<Ok<Page<ReservationItem>>> ListReservationsAsync(
        HttpContext http, WorkPartService parts, CancellationToken cancellationToken, Guid? workOrderId = null,
        Guid? partId = null, Guid? warehouseId = null, bool? isOpen = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await parts.ListReservationsAsync(
            http.GetSession(), new ReservationFilter(workOrderId, partId, warehouseId, isOpen),
            new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<ReservationItem>> ReserveAsync(
        NewReservation body, HttpContext http, WorkPartService parts, CancellationToken cancellationToken)
    {
        var created = await parts.ReserveAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "ReserveStock", body), Reservations(http),
            cancellationToken);
        return TypedResults.Created($"{Reservations(http)}/{created.Id}", created);
    }

    private static async Task<Ok<ReservationItem>> ReleaseAsync(
        Guid id, HttpContext http, WorkPartService parts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await parts.ReleaseAsync(
            http.GetSession(), id, WriteKeys.Read(http.Request, $"ReleaseStock:{id}", id), Reservations(http),
            cancellationToken));

    private static async Task<Ok<StockChange>> IssueAsync(
        StockIssue body, HttpContext http, WorkPartService parts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await parts.IssueAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "IssueStock", body), Ledger(http), cancellationToken));

    private static async Task<Ok<StockChange>> ReturnAsync(
        StockReturn body, HttpContext http, WorkPartService parts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await parts.ReturnAsync(
            http.GetSession(), body, WriteKeys.Read(http.Request, "ReturnStock", body), Ledger(http), cancellationToken));

    private static async Task<Ok<Page<SerialUseItem>>> ListSerialsAsync(
        HttpContext http, WorkPartService parts, CancellationToken cancellationToken, Guid? partId = null,
        Guid? workOrderId = null, string? serial = null, bool? isOut = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await parts.ListSerialsAsync(
            http.GetSession(), new SerialFilter(partId, workOrderId, serial, isOut), new PageRequest(page, pageSize),
            cancellationToken));

    private static async Task<Ok<WorkParts>> ReadWorkAsync(
        Guid id, HttpContext http, WorkPartService parts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await parts.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<WorkParts>> SetNeedAsync(
        Guid id, Guid partId, PartNeedChange body, HttpContext http, WorkPartService parts,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await parts.SetNeedAsync(
            http.GetSession(), id, partId, body, WriteKeys.Read(http.Request, $"SetWorkOrderPart:{id}:{partId}", body),
            $"/api/v1/orgs/{http.GetSession().TenantId}/work-orders/{id}/parts", cancellationToken));

    private static string Proposal(HttpContext http, Guid id) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/stock/proposals/{id}";

    private static async Task<Ok<Page<ProposalItem>>> ListProposalsAsync(
        HttpContext http, ProposalService proposals, CancellationToken cancellationToken, ProposalState? state = null,
        Guid? partId = null, Guid? facilityId = null, Guid? warehouseId = null, int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("state", state));
        return TypedResults.Ok(await proposals.ListAsync(
            http.GetSession(), new ProposalFilter(state, partId, facilityId, warehouseId), new PageRequest(page, pageSize),
            cancellationToken));
    }

    private static async Task<Ok<ProposalItem>> ReadProposalAsync(
        Guid id, HttpContext http, ProposalService proposals, CancellationToken cancellationToken) =>
        TypedResults.Ok(await proposals.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<ProposalItem>> AcceptAsync(
        Guid id, ProposalAcceptance body, HttpContext http, ProposalService proposals,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await proposals.AcceptAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"AcceptStockProposal:{id}", body),
            Proposal(http, id), cancellationToken));

    private static async Task<Ok<ProposalItem>> DismissAsync(
        Guid id, ProposalDismissal body, HttpContext http, ProposalService proposals,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await proposals.DismissAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"DismissStockProposal:{id}", body),
            Proposal(http, id), cancellationToken));
}
