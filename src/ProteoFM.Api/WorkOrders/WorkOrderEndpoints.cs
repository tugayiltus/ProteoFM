using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;
using ProteoFM.Modules.Sla;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.WorkOrders;

/// <summary>Work orders: the list, one of them with its history, the changes of a planner and the work in the field.</summary>
internal static class WorkOrderEndpoints
{
    public static void MapWorkOrders(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/work-orders");
        group.MapGet("/", ListAsync).WithName("ListWorkOrders");
        group.MapPost("/", CreateAsync).WithName("CreateWorkOrder");
        group.MapGet("/{id:guid}", ReadAsync).WithName("GetWorkOrder");
        group.MapPut("/{id:guid}", UpdateAsync).WithName("UpdateWorkOrder");
        group.MapGet("/{id:guid}/history", ReadHistoryAsync).WithName("GetWorkOrderHistory");
        group.MapPost("/{id:guid}/cancel", CancelAsync).WithName("CancelWorkOrder");
        group.MapGet("/assignees", ListAssigneesAsync).WithName("ListWorkOrderAssignees");
        group.MapPut("/{id:guid}/assignment", AssignAsync).WithName("AssignWorkOrder");
        group.MapGet("/{id:guid}/procedure", ReadProcedureAsync).WithName("GetWorkOrderProcedure");
        group.MapPut("/{id:guid}/procedure", BindProcedureAsync).WithName("BindWorkOrderProcedure");
        group.MapGet("/{id:guid}/dependents", ReadLinksAsync).WithName("GetWorkOrderDependents");
        group.MapGet("/{id:guid}/dependents/teams", ListDependentTeamsAsync).WithName("ListWorkOrderDependentTeams");
        group.MapPost("/{id:guid}/dependents", OpenDependentAsync).WithName("OpenDependentWorkOrder");
        group.MapPost("/{id:guid}/dependents/link", LinkDependentAsync).WithName("LinkDependentWorkOrder");
        group.MapGet("/{id:guid}/template-difference", CompareTemplateAsync).WithName("CompareWorkOrderTemplate");
        group.MapPost("/{id:guid}/template", ApplyTemplateAsync).WithName("ApplyWorkOrderTemplate");
        group.MapPost("/{id:guid}/claim", ClaimAsync).WithName("ClaimWorkOrder");
        group.MapPost("/{id:guid}/view", ViewAsync).WithName("ViewWorkOrder");
        group.MapPost("/{id:guid}/start", StartAsync).WithName("StartWorkOrder");
        group.MapPost("/{id:guid}/hold", HoldAsync).WithName("HoldWorkOrder");
        group.MapPost("/{id:guid}/resume", ResumeAsync).WithName("ResumeWorkOrder");
        group.MapPost("/{id:guid}/submit", SubmitAsync).WithName("SubmitWorkOrder");
        group.MapPost("/{id:guid}/postpone", PostponeAsync).WithName("PostponeWorkOrder");
        group.MapPost("/{id:guid}/escalate", EscalateAsync).WithName("EscalateWorkOrder");
        group.MapPost("/{id:guid}/close", CloseAsync).WithName("CloseWorkOrder");
        group.MapPost("/{id:guid}/return", ReturnAsync).WithName("ReturnWorkOrder");
        group.MapPost("/{id:guid}/reopen", ReopenAsync).WithName("ReopenWorkOrder");
        group.MapGet("/{id:guid}/time-entries", ListTimeAsync).WithName("ListWorkOrderTimeEntries");
        group.MapPost("/{id:guid}/time-entries", AddTimeAsync).WithName("AddWorkOrderTimeEntry");
        group.MapGet("/{id:guid}/comments", ListCommentsAsync).WithName("ListWorkOrderComments");
        group.MapPost("/{id:guid}/comments", AddCommentAsync).WithName("AddWorkOrderComment");
        group.MapGet("/{id:guid}/mention-candidates", ListCandidatesAsync).WithName("ListWorkOrderMentionCandidates");
        group.MapGet("/{id:guid}/pdf", DownloadPdfAsync).WithName("DownloadWorkOrderPdf")
            .Produces<byte[]>(contentType: WorkOrderPdf.ContentType);
        group.MapGet("/{id:guid}/pdf/recipients", ListRecipientsAsync).WithName("ListWorkOrderPdfRecipients");
        group.MapPost("/{id:guid}/pdf/email", EmailPdfAsync).WithName("EmailWorkOrderPdf");
        group.MapPost("/bulk/assign", BulkAssignAsync).WithName("BulkAssignWorkOrders");
        group.MapPost("/bulk/cancel", BulkCancelAsync).WithName("BulkCancelWorkOrders");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/work-orders";

    private static async Task<Ok<PublishedProcedureDetail>> ReadProcedureAsync(
        Guid id, HttpContext http, ProcedureBinding binding, CancellationToken cancellationToken) =>
        TypedResults.Ok(await binding.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<WorkOrderDetails>> BindProcedureAsync(
        Guid id, ProcedureBindingChange change, HttpContext http, ProcedureBinding binding,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await binding.ChangeAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"BindWorkOrderProcedure:{id}", change),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<WorkLinks>> ReadLinksAsync(
        Guid id, HttpContext http, DependentWork dependents, CancellationToken cancellationToken) =>
        TypedResults.Ok(await dependents.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<Page<NamedReference>>> ListDependentTeamsAsync(
        Guid id, HttpContext http, DependentWork dependents, CancellationToken cancellationToken, string? search = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await dependents.ListTeamsAsync(
            http.GetSession(), id, search, new PageRequest(page, pageSize), cancellationToken));

    /// <summary>The address in the answer is the one of the new work. The body has the links of the main work.</summary>
    private static async Task<Created<WorkLinks>> OpenDependentAsync(
        Guid id, NewDependentWork request, HttpContext http, DependentWork dependents, CancellationToken cancellationToken)
    {
        var (made, links) = await dependents.OpenAsync(
            http.GetSession(), id, request, WriteKeys.Read(http.Request, $"OpenDependentWorkOrder:{id}", request),
            Collection(http), cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{made}", links);
    }

    private static async Task<Ok<WorkLinks>> LinkDependentAsync(
        Guid id, DependentWorkLink request, HttpContext http, DependentWork dependents,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await dependents.LinkAsync(
            http.GetSession(), id, request, WriteKeys.Read(http.Request, $"LinkDependentWorkOrder:{id}", request),
            Collection(http), cancellationToken));

    private static async Task<Ok<TemplateDifference>> CompareTemplateAsync(
        Guid id, Guid templateId, HttpContext http, TemplateFilling filling, CancellationToken cancellationToken) =>
        TypedResults.Ok(await filling.CompareAsync(http.GetSession(), id, templateId, cancellationToken));

    private static async Task<Ok<WorkOrderDetails>> ApplyTemplateAsync(
        Guid id, TemplateApplication application, HttpContext http, TemplateFilling filling,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await filling.ApplyAsync(
            http.GetSession(), id, application, WriteKeys.Read(http.Request, $"ApplyWorkOrderTemplate:{id}", application),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<Page<WorkOrderItem>>> ListAsync(
        HttpContext http, WorkOrderReader reader, CancellationToken cancellationToken, string? search = null,
        WorkOrderStatus? status = null, WorkPriority? priority = null, Guid? facilityId = null, Guid? assetId = null,
        Guid? teamId = null, Guid? departmentId = null, Guid? assigneeId = null, Guid? workTypeId = null,
        Guid? categoryId = null, DateTimeOffset? dueFrom = null, DateTimeOffset? dueTo = null, bool? unassigned = null,
        bool? isRequest = null, WorkOrderGroup? group = null, WorkMeasure? measure = null, bool? today = null,
        DateOnly? from = null, DateOnly? to = null, WorkSource? source = null, WorkStage? stage = null,
        WorkColumn? column = null, int? page = null, int? pageSize = null)
    {
        QueryValues.Check(
            ("status", status), ("priority", priority), ("group", group), ("measure", measure), ("source", source),
            ("stage", stage), ("column", column));
        return TypedResults.Ok(await reader.ListAsync(
            http.GetSession(),
            new WorkOrderFilter(
                search, status, priority, facilityId, assetId, teamId, departmentId, assigneeId, workTypeId, categoryId,
                dueFrom?.ToUniversalTime(), dueTo?.ToUniversalTime(), unassigned, isRequest, group, measure,
                WorkPeriod.Read(today, from, to), source, stage, column),
            new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Created<WorkOrderDetails>> CreateAsync(
        NewWorkOrder work, HttpContext http, WorkOrderService service, CancellationToken cancellationToken)
    {
        var named = work with { Proof = work.Proof?.WithoutPosition() };
        var created = await service.CreateAsync(
            http.GetSession(), work, WriteKeys.Read(http.Request, "CreateWorkOrder", named), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    private static async Task<Ok<WorkOrderDetails>> ReadAsync(
        Guid id, HttpContext http, WorkOrderReader reader, CancellationToken cancellationToken) =>
        TypedResults.Ok(await reader.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<WorkOrderDetails>> UpdateAsync(
        Guid id, WorkOrderChange change, HttpContext http, WorkOrderService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.UpdateAsync(http.GetSession(), id, change, cancellationToken));

    private static async Task<Ok<Page<WorkOrderHistoryItem>>> ReadHistoryAsync(
        Guid id, HttpContext http, WorkOrderReader reader, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await reader.ReadHistoryAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<WorkOrderDetails>> CancelAsync(
        Guid id, WorkOrderCancellation cancellation, HttpContext http, WorkOrderService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.CancelAsync(
            http.GetSession(), id, cancellation, WriteKeys.Read(http.Request, $"CancelWorkOrder:{id}", cancellation),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<Page<PersonItem>>> ListAssigneesAsync(
        Guid facilityId, HttpContext http, AssignmentService service, CancellationToken cancellationToken,
        Guid? workTypeId = null, string? search = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ListAssigneesAsync(
            http.GetSession(), facilityId, workTypeId, search, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<WorkOrderDetails>> AssignAsync(
        Guid id, AssignmentChange change, HttpContext http, AssignmentService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.AssignAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"AssignWorkOrder:{id}", change),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<IReadOnlyList<BulkResult>>> BulkAssignAsync(
        BulkAssignment change, HttpContext http, BulkService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.AssignAsync(
            http.GetSession(), change, WriteKeys.Read(http.Request, "BulkAssignWorkOrders", change), Collection(http),
            cancellationToken));

    private static async Task<Ok<IReadOnlyList<BulkResult>>> BulkCancelAsync(
        BulkCancellation cancellation, HttpContext http, BulkService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.CancelAsync(
            http.GetSession(), cancellation, WriteKeys.Read(http.Request, "BulkCancelWorkOrders", cancellation),
            Collection(http), cancellationToken));

    private static async Task<Ok<WorkOrderDetails>> ClaimAsync(
        Guid id, WorkOrderClaim claim, HttpContext http, AssignmentService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ClaimAsync(
            http.GetSession(), id, claim, WriteKeys.Read(http.Request, $"ClaimWorkOrder:{id}", claim),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<WorkOrderDetails>> ViewAsync(
        Guid id, WorkOrderStep step, HttpContext http, ExecutionService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ViewAsync(
            http.GetSession(), id, step, WriteKeys.Read(http.Request, $"ViewWorkOrder:{id}", step),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<WorkOrderDetails>> StartAsync(
        Guid id, WorkOrderStep step, HttpContext http, ExecutionService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.StartAsync(
            http.GetSession(), id, step, WriteKeys.Read(http.Request, $"StartWorkOrder:{id}", step),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<WorkOrderDetails>> HoldAsync(
        Guid id, WorkOrderHold hold, HttpContext http, ExecutionService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.HoldAsync(
            http.GetSession(), id, hold, WriteKeys.Read(http.Request, $"HoldWorkOrder:{id}", hold),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<WorkOrderDetails>> ResumeAsync(
        Guid id, WorkOrderStep step, HttpContext http, ExecutionService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ResumeAsync(
            http.GetSession(), id, step, WriteKeys.Read(http.Request, $"ResumeWorkOrder:{id}", step),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<WorkOrderDetails>> SubmitAsync(
        Guid id, WorkOrderSubmission submission, HttpContext http, ExecutionService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.SubmitAsync(
            http.GetSession(), id, submission, WriteKeys.Read(http.Request, $"SubmitWorkOrder:{id}", submission),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<WorkOrderDetails>> EscalateAsync(
        Guid id, WorkOrderEscalation escalation, HttpContext http, EscalationService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.EscalateAsync(
            http.GetSession(), id, escalation,
            WriteKeys.Read(http.Request, $"EscalateWorkOrder:{id}", escalation), $"{Collection(http)}/{id}",
            cancellationToken));

    private static async Task<Ok<WorkOrderDetails>> PostponeAsync(
        Guid id, WorkOrderPostponement postponement, HttpContext http, PostponeService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.PostponeAsync(
            http.GetSession(), id, postponement,
            WriteKeys.Read(http.Request, $"PostponeWorkOrder:{id}", postponement), $"{Collection(http)}/{id}",
            cancellationToken));

    private static async Task<FileContentHttpResult> DownloadPdfAsync(
        Guid id, HttpContext http, WorkOrderPdfService service, CancellationToken cancellationToken,
        string? language = null)
    {
        var file = await service.CreateAsync(http.GetSession(), id, language, cancellationToken);
        return TypedResults.File(file.Content, WorkOrderPdf.ContentType, file.Name);
    }

    /// <summary>The worker sends the messages, so a mail server that is down does not hold up the answer.</summary>
    private static async Task<Accepted> EmailPdfAsync(
        Guid id, PdfRecipients recipients, HttpContext http, PdfMailService service, CancellationToken cancellationToken)
    {
        await service.RequestAsync(
            http.GetSession(), id, recipients, WriteKeys.Read(http.Request, $"EmailWorkOrderPdf:{id}", recipients),
            $"{Collection(http)}/{id}", cancellationToken);
        return TypedResults.Accepted((string?)null);
    }

    private static async Task<Ok<WorkOrderDetails>> CloseAsync(
        Guid id, WorkOrderStep step, HttpContext http, ClosureService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.CloseAsync(
            http.GetSession(), id, step, WriteKeys.Read(http.Request, $"CloseWorkOrder:{id}", step),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<WorkOrderDetails>> ReturnAsync(
        Guid id, WorkOrderReturn request, HttpContext http, ClosureService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReturnAsync(
            http.GetSession(), id, request, WriteKeys.Read(http.Request, $"ReturnWorkOrder:{id}", request),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<WorkOrderDetails>> ReopenAsync(
        Guid id, WorkOrderReturn request, HttpContext http, ClosureService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReopenAsync(
            http.GetSession(), id, request, WriteKeys.Read(http.Request, $"ReopenWorkOrder:{id}", request),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<Page<TimeEntryItem>>> ListTimeAsync(
        Guid id, HttpContext http, ExecutionService service, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await service.ListTimeAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<TimeEntryItem>> AddTimeAsync(
        Guid id, NewTimeEntry time, HttpContext http, ExecutionService service, CancellationToken cancellationToken)
    {
        var location = $"{Collection(http)}/{id}/time-entries";
        return TypedResults.Created(location, await service.AddTimeAsync(
            http.GetSession(), id, time, WriteKeys.Read(http.Request, $"AddWorkOrderTimeEntry:{id}", time), location,
            cancellationToken));
    }

    private static async Task<Ok<Page<CommentItem>>> ListCommentsAsync(
        Guid id, HttpContext http, CommentService service, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(
            http.GetSession(), id, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<CommentItem>> AddCommentAsync(
        Guid id, NewComment comment, HttpContext http, CommentService service, CancellationToken cancellationToken)
    {
        var location = $"{Collection(http)}/{id}/comments";
        return TypedResults.Created(location, await service.AddAsync(
            http.GetSession(), id, comment, WriteKeys.Read(http.Request, $"AddWorkOrderComment:{id}", comment),
            location, cancellationToken));
    }

    private static async Task<Ok<Page<PersonItem>>> ListRecipientsAsync(
        Guid id, HttpContext http, PdfMailService service, CancellationToken cancellationToken, string? search = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ListRecipientsAsync(
            http.GetSession(), id, search, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<Page<PersonItem>>> ListCandidatesAsync(
        Guid id, HttpContext http, CommentService service, CancellationToken cancellationToken, string? search = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ListCandidatesAsync(
            http.GetSession(), id, search, new PageRequest(page, pageSize), cancellationToken));
}
