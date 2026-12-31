using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;
using ProteoFM.Modules.WorkPermits;

namespace ProteoFM.Api.WorkPermits;

/// <summary>The permits for dangerous work, their types, and what a work order needs.</summary>
internal static class WorkPermitEndpoints
{
    public static void MapWorkPermits(this IEndpointRouteBuilder organization)
    {
        var types = organization.MapGroup("/work-permit-types");
        types.MapGet("", ListTypesAsync).WithName("ListWorkPermitTypes");
        types.MapPost("", CreateTypeAsync).WithName("CreateWorkPermitType");
        types.MapGet("/{id:guid}", GetTypeAsync).WithName("GetWorkPermitType");
        types.MapPut("/{id:guid}", UpdateTypeAsync).WithName("UpdateWorkPermitType");
        types.MapPut("/{id:guid}/draft", SaveDraftAsync).WithName("SaveWorkPermitTypeDraft");
        types.MapPost("/{id:guid}/publish", PublishAsync).WithName("PublishWorkPermitType");
        types.MapPut("/{id:guid}/requirements", RequireTypeAsync).WithName("SetWorkPermitTypeRequirements");
        types.MapGet("/{id:guid}/versions", ListVersionsAsync).WithName("ListWorkPermitTypeVersions");

        var permits = organization.MapGroup("/work-permits");
        permits.MapGet("", ListAsync).WithName("ListWorkPermits");
        permits.MapPost("", CreateAsync).WithName("CreateWorkPermit");
        permits.MapGet("/{id:guid}", GetAsync).WithName("GetWorkPermit");
        permits.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateWorkPermit");
        permits.MapPost("/{id:guid}/submit", SubmitAsync).WithName("SubmitWorkPermit");
        permits.MapPost("/{id:guid}/review", ReviewAsync).WithName("ReviewWorkPermit");
        permits.MapPost("/{id:guid}/approve", ApproveAsync).WithName("ApproveWorkPermit");
        permits.MapPost("/{id:guid}/refuse", RefuseAsync).WithName("RefuseWorkPermit");
        permits.MapPost("/{id:guid}/withdraw", WithdrawAsync).WithName("WithdrawWorkPermit");
        permits.MapPost("/{id:guid}/start", StartAsync).WithName("StartWorkPermit");
        permits.MapPost("/{id:guid}/suspend", SuspendAsync).WithName("SuspendWorkPermit");
        permits.MapPost("/{id:guid}/renew", RenewAsync).WithName("RenewWorkPermit");
        permits.MapPost("/{id:guid}/hand-back", HandBackAsync).WithName("HandBackWorkPermit");
        permits.MapPost("/{id:guid}/close", CloseAsync).WithName("CloseWorkPermit");

        var work = organization.MapGroup("/work-orders/{workOrderId:guid}");
        work.MapGet("/permits", GetOfWorkAsync).WithName("GetWorkOrderPermits");
        work.MapPut("/permit-requirements", RequireAsync).WithName("SetWorkOrderPermitRequirements");
        work.MapGet("/permit-crew", ListCrewAsync).WithName("ListWorkPermitCrew");
    }

    private static string Collection(HttpContext http, string name) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/{name}";

    private static string PermitAt(HttpContext http, Guid id) => $"{Collection(http, "work-permits")}/{id}";

    private static async Task<Ok<Page<WorkPermitTypeItem>>> ListTypesAsync(
        HttpContext http, PermitTypeService types, CancellationToken cancellationToken, bool? isActive = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await types.ListAsync(
            http.GetSession(), isActive, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<WorkPermitTypeDetails>> CreateTypeAsync(
        NewWorkPermitType request, HttpContext http, PermitTypeService types, CancellationToken cancellationToken)
    {
        var collection = Collection(http, "work-permit-types");
        var created = await types.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateWorkPermitType", request), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{created.Item.Id}", created);
    }

    private static async Task<Ok<WorkPermitTypeDetails>> GetTypeAsync(
        Guid id, HttpContext http, PermitTypeService types, CancellationToken cancellationToken) =>
        TypedResults.Ok(await types.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<WorkPermitTypeDetails>> UpdateTypeAsync(
        Guid id, WorkPermitTypeChange change, HttpContext http, PermitTypeService types,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await types.UpdateAsync(http.GetSession(), id, change, cancellationToken));

    private static async Task<Ok<WorkPermitTypeDetails>> SaveDraftAsync(
        Guid id, PermitTermsDraft draft, HttpContext http, PermitTypeService types,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await types.SaveDraftAsync(http.GetSession(), id, draft, cancellationToken));

    private static async Task<Ok<WorkPermitTypeDetails>> PublishAsync(
        Guid id, PermitTermsPublication publication, HttpContext http, PermitTypeService types,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await types.PublishAsync(
            http.GetSession(), id, publication, WriteKeys.Read(http.Request, $"PublishWorkPermitType:{id}", publication),
            $"{Collection(http, "work-permit-types")}/{id}", cancellationToken));

    private static async Task<Ok<WorkPermitTypeDetails>> RequireTypeAsync(
        Guid id, PermitRequirementChange change, HttpContext http, PermitTypeService types,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await types.RequireAsync(http.GetSession(), id, change, cancellationToken));

    private static async Task<Ok<Page<WorkPermitTypeVersionItem>>> ListVersionsAsync(
        Guid id, HttpContext http, PermitTypeService types, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await types.ListVersionsAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<Page<WorkPermitItem>>> ListAsync(
        HttpContext http, PermitReader permits, CancellationToken cancellationToken, string? search = null,
        WorkPermitState? state = null, Guid? permitTypeId = null, Guid? facilityId = null, int? page = null,
        int? pageSize = null)
    {
        QueryValues.Check(("state", state));
        return TypedResults.Ok(await permits.ListAsync(
            http.GetSession(), new WorkPermitFilter(search, state, permitTypeId, facilityId),
            new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Created<WorkPermitDetails>> CreateAsync(
        NewWorkPermit request, HttpContext http, PermitService permits, CancellationToken cancellationToken)
    {
        var collection = Collection(http, "work-permits");
        var created = await permits.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateWorkPermit", request), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{created.Item.Id}", created);
    }

    private static async Task<Ok<WorkPermitDetails>> GetAsync(
        Guid id, HttpContext http, PermitReader permits, CancellationToken cancellationToken) =>
        TypedResults.Ok(await permits.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<WorkPermitDetails>> UpdateAsync(
        Guid id, WorkPermitChange change, HttpContext http, PermitService permits, CancellationToken cancellationToken) =>
        TypedResults.Ok(await permits.UpdateAsync(http.GetSession(), id, change, cancellationToken));

    private static async Task<Ok<WorkPermitDetails>> SubmitAsync(
        Guid id, PermitStep step, HttpContext http, PermitService permits, CancellationToken cancellationToken) =>
        TypedResults.Ok(await permits.SubmitAsync(
            http.GetSession(), id, step, WriteKeys.Read(http.Request, $"SubmitWorkPermit:{id}", step), PermitAt(http, id),
            cancellationToken));

    private static async Task<Ok<WorkPermitDetails>> ReviewAsync(
        Guid id, PermitStep step, HttpContext http, PermitService permits, CancellationToken cancellationToken) =>
        TypedResults.Ok(await permits.ReviewAsync(
            http.GetSession(), id, step, WriteKeys.Read(http.Request, $"ReviewWorkPermit:{id}", step), PermitAt(http, id),
            cancellationToken));

    private static async Task<Ok<WorkPermitDetails>> ApproveAsync(
        Guid id, PermitSignature step, HttpContext http, PermitService permits, CancellationToken cancellationToken) =>
        TypedResults.Ok(await permits.ApproveAsync(
            http.GetSession(), id, step, WriteKeys.Read(http.Request, $"ApproveWorkPermit:{id}", step), PermitAt(http, id),
            cancellationToken));

    private static async Task<Ok<WorkPermitDetails>> RefuseAsync(
        Guid id, PermitStepWithReason step, HttpContext http, PermitService permits,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await permits.RefuseAsync(
            http.GetSession(), id, step, WriteKeys.Read(http.Request, $"RefuseWorkPermit:{id}", step), PermitAt(http, id),
            cancellationToken));

    private static async Task<Ok<WorkPermitDetails>> WithdrawAsync(
        Guid id, PermitStep step, HttpContext http, PermitService permits, CancellationToken cancellationToken) =>
        TypedResults.Ok(await permits.WithdrawAsync(
            http.GetSession(), id, step, WriteKeys.Read(http.Request, $"WithdrawWorkPermit:{id}", step),
            PermitAt(http, id), cancellationToken));

    private static async Task<Ok<WorkPermitDetails>> StartAsync(
        Guid id, PermitStart step, HttpContext http, PermitService permits, CancellationToken cancellationToken) =>
        TypedResults.Ok(await permits.StartAsync(
            http.GetSession(), id, step, WriteKeys.Read(http.Request, $"StartWorkPermit:{id}", step), PermitAt(http, id),
            cancellationToken));

    private static async Task<Ok<WorkPermitDetails>> SuspendAsync(
        Guid id, PermitStepWithReason step, HttpContext http, PermitService permits,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await permits.SuspendAsync(
            http.GetSession(), id, step, WriteKeys.Read(http.Request, $"SuspendWorkPermit:{id}", step), PermitAt(http, id),
            cancellationToken));

    private static async Task<Created<WorkPermitDetails>> RenewAsync(
        Guid id, PermitRenewal request, HttpContext http, PermitService permits, CancellationToken cancellationToken)
    {
        var collection = Collection(http, "work-permits");
        var created = await permits.RenewAsync(
            http.GetSession(), id, request, WriteKeys.Read(http.Request, $"RenewWorkPermit:{id}", request), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{created.Item.Id}", created);
    }

    private static async Task<Ok<WorkPermitDetails>> HandBackAsync(
        Guid id, PermitSignature step, HttpContext http, PermitService permits, CancellationToken cancellationToken) =>
        TypedResults.Ok(await permits.HandBackAsync(
            http.GetSession(), id, step, WriteKeys.Read(http.Request, $"HandBackWorkPermit:{id}", step),
            PermitAt(http, id), cancellationToken));

    private static async Task<Ok<WorkPermitDetails>> CloseAsync(
        Guid id, PermitStep step, HttpContext http, PermitService permits, CancellationToken cancellationToken) =>
        TypedResults.Ok(await permits.CloseAsync(
            http.GetSession(), id, step, WriteKeys.Read(http.Request, $"CloseWorkPermit:{id}", step), PermitAt(http, id),
            cancellationToken));

    private static async Task<Ok<WorkOrderPermits>> GetOfWorkAsync(
        Guid workOrderId, HttpContext http, PermitReader permits, CancellationToken cancellationToken) =>
        TypedResults.Ok(await permits.ReadOfWorkAsync(http.GetSession(), workOrderId, cancellationToken));

    private static async Task<Ok<WorkOrderPermits>> RequireAsync(
        Guid workOrderId, WorkOrderPermitTypes request, HttpContext http, PermitService permits,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await permits.RequireAsync(http.GetSession(), workOrderId, request, cancellationToken));

    private static async Task<Ok<IReadOnlyList<PermitCrewPerson>>> ListCrewAsync(
        Guid workOrderId, Guid permitTypeId, HttpContext http, PermitReader permits,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await permits.ReadCrewAsync(http.GetSession(), workOrderId, permitTypeId, cancellationToken));
}
