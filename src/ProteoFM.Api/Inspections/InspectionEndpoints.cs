using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Files;
using ProteoFM.Api.Locations;
using ProteoFM.Api.Procedures;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Procedures;

namespace ProteoFM.Api.Inspections;

internal static class InspectionEndpoints
{
    public static void MapInspections(this IEndpointRouteBuilder organization)
    {
        var group = organization.MapGroup("/inspections");
        group.MapGet("", ListAsync).WithName("ListInspections");
        group.MapPost("", CreateAsync).WithName("CreateInspection");
        group.MapGet("/procedures", ListProceduresAsync).WithName("ListInspectionProcedures");
        group.MapGet("/{id:guid}", GetAsync).WithName("GetInspection");
        group.MapGet("/{id:guid}/procedure", GetProcedureAsync).WithName("GetInspectionProcedure");
        group.MapGet("/{id:guid}/result", GetResultAsync).WithName("GetInspectionResult");
        group.MapGet("/{id:guid}/pdf", DownloadPdfAsync).WithName("DownloadInspectionPdf")
            .Produces<byte[]>(contentType: InspectionPdf.ContentType);
        group.MapPost("/{id:guid}/start", StartAsync).WithName("StartInspection");
        group.MapPut("/{id:guid}/answers/{field:guid}", AnswerAsync).WithName("AnswerInspection")
            .Accepts<InspectionAnswerChange>(MediaTypeNames.Application.Json);
        group.MapPut("/{id:guid}/reviews/{field:guid}", ConfirmReviewAsync).WithName("ConfirmInspectionReview");
        group.MapPost("/{id:guid}/evidence", AddEvidenceAsync).WithName("AddInspectionEvidence").Accepts<Stream>("*/*");
        group.MapPut("/{id:guid}/evidence/{piece:guid}", NoteEvidenceAsync).WithName("NoteInspectionEvidence");
        group.MapDelete("/{id:guid}/evidence/{piece:guid}", RemoveEvidenceAsync).WithName("RemoveInspectionEvidence");
        group.MapPost("/{id:guid}/evidence/{piece:guid}/sign", SignAsync).WithName("SignInspection");
        group.MapPost("/{id:guid}/submit", HandInAsync).WithName("HandInInspection");
        group.MapPost("/{id:guid}/cancel", CancelAsync).WithName("CancelInspection");
        organization.MapGet("/inspection-queues/{queue}", ReadQueueAsync).WithName("ListInspectionQueue");
    }

    private static string Collection(HttpContext http) => $"/api/v1/orgs/{http.GetSession().TenantId}/inspections";

    private static async Task<Ok<Page<InspectionItem>>> ListAsync(
        HttpContext http, InspectionReader inspections, CancellationToken cancellationToken, bool mine = false,
        InspectionState? state = null, Guid? facilityId = null, Guid? workOrderId = null, int? page = null,
        int? pageSize = null)
    {
        QueryValues.Check(("state", state));
        return TypedResults.Ok(await inspections.ListAsync(
            http.GetSession(), new InspectionFilter(mine, state, facilityId, workOrderId), new PageRequest(page, pageSize),
            cancellationToken));
    }

    private static async Task<Ok<Page<InspectionItem>>> ReadQueueAsync(
        InspectionGap queue, HttpContext http, InspectionQueues queues, CancellationToken cancellationToken,
        Guid? facilityId = null, Guid? procedureId = null, Guid? programId = null, int? page = null,
        int? pageSize = null)
    {
        QueryValues.Check(("queue", queue));
        return TypedResults.Ok(await queues.ReadAsync(
            http.GetSession(), queue, new InspectionQueueFilter(facilityId, procedureId, programId),
            new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Created<InspectionDetails>> CreateAsync(
        NewInspection request, HttpContext http, InspectionService inspections, CancellationToken cancellationToken)
    {
        var created = await inspections.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateInspection", request), Collection(http),
            cancellationToken);
        return TypedResults.Created($"{Collection(http)}/{created.Id}", created);
    }

    /// <summary>The published procedures for an inspection that stands alone, also for a technician.</summary>
    private static async Task<Ok<Page<InspectionProcedure>>> ListProceduresAsync(
        HttpContext http, ProcedureService procedures, CancellationToken cancellationToken, string? search = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await procedures.ListForInspectionsAsync(
            http.GetSession(), search, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<InspectionDetails>> GetAsync(
        Guid id, HttpContext http, InspectionReader inspections, CancellationToken cancellationToken) =>
        TypedResults.Ok(await inspections.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<PublishedProcedureDetail>> GetProcedureAsync(
        Guid id, HttpContext http, InspectionReader inspections, CancellationToken cancellationToken) =>
        TypedResults.Ok(await inspections.ReadProcedureAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<InspectionDetails>> StartAsync(
        Guid id, VersionBody body, HttpContext http, InspectionService inspections, CancellationToken cancellationToken) =>
        TypedResults.Ok(await inspections.StartAsync(
            http.GetSession(), id, body.Version, WriteKeys.Read(http.Request, $"StartInspection:{id}", body),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<InspectionDetails>> AnswerAsync(
        Guid id, Guid field, HttpContext http, InspectionAnswerService inspections, CancellationToken cancellationToken)
    {
        var change = await ProcedureEndpoints.ReadBodyAsync<InspectionAnswerChange>(http.Request, cancellationToken);
        return TypedResults.Ok(await inspections.AnswerAsync(
            http.GetSession(), id, field, change, WriteKeys.Read(http.Request, $"AnswerInspection:{id}:{field}", change),
            $"{Collection(http)}/{id}", cancellationToken));
    }

    private static async Task<Ok<InspectionDetails>> ConfirmReviewAsync(
        Guid id, Guid field, InspectionReviewChange body, HttpContext http, InspectionReviewService inspections,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await inspections.ConfirmAsync(
            http.GetSession(), id, field, body,
            WriteKeys.Read(http.Request, $"ConfirmInspectionReview:{id}:{field}", body), $"{Collection(http)}/{id}",
            cancellationToken));

    /// <summary>The body is the file. A note comes in a request of its own, because the address goes into logs.</summary>
    private static async Task<Ok<InspectionDetails>> AddEvidenceAsync(
        Guid id, Guid field, string name, HttpContext http, InspectionEvidenceService inspections,
        CancellationToken cancellationToken, Guid? originalId = null) =>
        TypedResults.Ok(await inspections.AddAsync(
            http.GetSession(), id, new NewEvidence(field, originalId, FileEndpoints.ReadUpload(http.Request, name)),
            FileEndpoints.ReadKey(http.Request, $"AddInspectionEvidence:{id}:{field}:{originalId}", name),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<InspectionDetails>> NoteEvidenceAsync(
        Guid id, Guid piece, InspectionEvidenceNote body, HttpContext http, InspectionEvidenceService inspections,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await inspections.NoteAsync(
            http.GetSession(), id, piece, body, WriteKeys.Read(http.Request, $"NoteInspectionEvidence:{piece}", body),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<InspectionDetails>> RemoveEvidenceAsync(
        Guid id, Guid piece, HttpContext http, InspectionEvidenceService inspections, CancellationToken cancellationToken) =>
        TypedResults.Ok(await inspections.RemoveAsync(
            http.GetSession(), id, piece, $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<InspectionDetails>> SignAsync(
        Guid id, Guid piece, InspectionDeclaration body, HttpContext http, InspectionEvidenceService inspections,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await inspections.SignAsync(
            http.GetSession(), id, piece, body, WriteKeys.Read(http.Request, $"SignInspection:{piece}", body),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<InspectionResultPage>> GetResultAsync(
        Guid id, HttpContext http, InspectionResultReader results, CancellationToken cancellationToken) =>
        TypedResults.Ok(await results.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<FileContentHttpResult> DownloadPdfAsync(
        Guid id, HttpContext http, InspectionPdfService inspections, CancellationToken cancellationToken,
        string? language = null)
    {
        var file = await inspections.CreateAsync(http.GetSession(), id, language, cancellationToken);
        return TypedResults.File(file.Content, InspectionPdf.ContentType, file.Name);
    }

    private static async Task<Ok<InspectionDetails>> HandInAsync(
        Guid id, InspectionSubmission body, HttpContext http, InspectionHandIn inspections,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await inspections.HandInAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"HandInInspection:{id}", body),
            $"{Collection(http)}/{id}", cancellationToken));

    private static async Task<Ok<InspectionDetails>> CancelAsync(
        Guid id, InspectionCancellation body, HttpContext http, InspectionService inspections,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await inspections.CancelAsync(
            http.GetSession(), id, body, WriteKeys.Read(http.Request, $"CancelInspection:{id}", body),
            $"{Collection(http)}/{id}", cancellationToken));
}
