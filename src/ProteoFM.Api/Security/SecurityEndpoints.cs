using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Files;
using ProteoFM.Api.Trials;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Security;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.Security;

/// <summary>The incidents, the handover of a shift, the visitors, and how fast incidents were answered.</summary>
internal static class SecurityEndpoints
{
    public static void MapSecurity(this IEndpointRouteBuilder organization)
    {
        var incidents = organization.MapGroup("/security/incidents");
        incidents.MapGet("", ListIncidentsAsync).WithName("ListIncidents");
        incidents.MapPost("", CreateIncidentAsync).WithName("CreateIncident");
        incidents.MapGet("/{id:guid}", GetIncidentAsync).WithName("GetIncident");
        incidents.MapPost("/{id:guid}/respond", RespondAsync).WithName("RespondToIncident");
        incidents.MapPost("/{id:guid}/resolve", ResolveAsync).WithName("ResolveIncident");
        incidents.MapPost("/{id:guid}/review", ReviewAsync).WithName("ReviewIncident");
        incidents.MapPost("/{id:guid}/files", UploadFileAsync).WithName("UploadIncidentFile")
            .Accepts<Stream>(FileEndpoints.EveryType);

        var handovers = organization.MapGroup("/security/handovers");
        handovers.MapGet("", ListHandoversAsync).WithName("ListSecurityHandovers");
        handovers.MapPost("", OfferAsync).WithName("OfferSecurityHandover");
        handovers.MapGet("/{id:guid}", GetHandoverAsync).WithName("GetSecurityHandover");
        handovers.MapPost("/{id:guid}/accept", AcceptAsync).WithName("AcceptSecurityHandover");
        handovers.MapPost("/{id:guid}/withdraw", WithdrawAsync).WithName("WithdrawSecurityHandover");

        var visitors = organization.MapGroup("/security/visitors");
        visitors.MapGet("", ListVisitorsAsync).WithName("ListVisitors");
        visitors.MapPost("", ArriveAsync).WithName("SignVisitorIn");
        visitors.MapPost("/{id:guid}/leave", LeaveAsync).WithName("SignVisitorOut");
        visitors.MapDelete("/{id:guid}", DeleteVisitorAsync).WithName("DeleteVisitor").AllowAfterTrial();

        organization.MapGet("/security/people", ListPeopleAsync).WithName("ListSecurityPeople");
        organization.MapGet("/reports/incidents", ReadReportAsync).WithName("GetIncidentReport");
    }

    private static string Collection(HttpContext http, string name) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/security/{name}";

    private static async Task<Ok<Page<IncidentItem>>> ListIncidentsAsync(
        HttpContext http, IncidentReader incidents, CancellationToken cancellationToken, Guid? facilityId = null,
        IncidentState? state = null, IncidentSeverity? severity = null, bool includesClosed = false, int? page = null,
        int? pageSize = null)
    {
        QueryValues.Check(("state", state), ("severity", severity));
        return TypedResults.Ok(await incidents.ListAsync(
            http.GetSession(), new IncidentFilter(facilityId, state, severity, includesClosed),
            new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Created<IncidentDetails>> CreateIncidentAsync(
        NewIncident request, HttpContext http, IncidentService incidents, CancellationToken cancellationToken)
    {
        var collection = Collection(http, "incidents");
        var created = await incidents.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateIncident", request), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{created.Id}", created);
    }

    private static async Task<Ok<IncidentDetails>> GetIncidentAsync(
        Guid id, HttpContext http, IncidentReader incidents, CancellationToken cancellationToken) =>
        TypedResults.Ok(await incidents.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<IncidentDetails>> RespondAsync(
        Guid id, IncidentAnswer answer, HttpContext http, IncidentService incidents, CancellationToken cancellationToken) =>
        TypedResults.Ok(await incidents.RespondAsync(
            http.GetSession(), id, answer, WriteKeys.Read(http.Request, $"RespondToIncident:{id}", answer),
            $"{Collection(http, "incidents")}/{id}", cancellationToken));

    private static async Task<Ok<IncidentDetails>> ResolveAsync(
        Guid id, IncidentAnswer answer, HttpContext http, IncidentService incidents, CancellationToken cancellationToken) =>
        TypedResults.Ok(await incidents.ResolveAsync(
            http.GetSession(), id, answer, WriteKeys.Read(http.Request, $"ResolveIncident:{id}", answer),
            $"{Collection(http, "incidents")}/{id}", cancellationToken));

    private static async Task<Ok<IncidentDetails>> ReviewAsync(
        Guid id, IncidentReview review, HttpContext http, IncidentService incidents, CancellationToken cancellationToken) =>
        TypedResults.Ok(await incidents.ReviewAsync(
            http.GetSession(), id, review, WriteKeys.Read(http.Request, $"ReviewIncident:{id}", review),
            $"{Collection(http, "incidents")}/{id}", cancellationToken));

    private static async Task<Created<IncidentDetails>> UploadFileAsync(
        Guid id, string name, HttpContext http, IncidentService incidents, CancellationToken cancellationToken)
    {
        var location = $"{Collection(http, "incidents")}/{id}";
        var changed = await incidents.AddFileAsync(
            http.GetSession(), id, FileEndpoints.ReadUpload(http.Request, name),
            FileEndpoints.ReadKey(http.Request, $"UploadIncidentFile:{id}", name), location, cancellationToken);
        return TypedResults.Created(location, changed);
    }

    private static async Task<Ok<Page<HandoverItem>>> ListHandoversAsync(
        HttpContext http, HandoverService handovers, CancellationToken cancellationToken, Guid? facilityId = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await handovers.ListAsync(
            http.GetSession(), facilityId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<HandoverDetails>> OfferAsync(
        NewHandover request, HttpContext http, HandoverService handovers, CancellationToken cancellationToken)
    {
        var collection = Collection(http, "handovers");
        var created = await handovers.OfferAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "OfferSecurityHandover", request), collection,
            cancellationToken);
        return TypedResults.Created($"{collection}/{created.Id}", created);
    }

    private static async Task<Ok<HandoverDetails>> GetHandoverAsync(
        Guid id, HttpContext http, HandoverService handovers, CancellationToken cancellationToken) =>
        TypedResults.Ok(await handovers.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<HandoverDetails>> AcceptAsync(
        Guid id, HandoverAcceptance acceptance, HttpContext http, HandoverService handovers,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await handovers.AcceptAsync(
            http.GetSession(), id, acceptance, WriteKeys.Read(http.Request, $"AcceptSecurityHandover:{id}", acceptance),
            $"{Collection(http, "handovers")}/{id}", cancellationToken));

    private static async Task<Ok<HandoverDetails>> WithdrawAsync(
        Guid id, HttpContext http, HandoverService handovers, CancellationToken cancellationToken) =>
        TypedResults.Ok(await handovers.WithdrawAsync(
            http.GetSession(), id, WriteKeys.Read(http.Request, $"WithdrawSecurityHandover:{id}", string.Empty),
            $"{Collection(http, "handovers")}/{id}", cancellationToken));

    private static async Task<Ok<Page<VisitorItem>>> ListVisitorsAsync(
        HttpContext http, VisitorService visitors, CancellationToken cancellationToken, Guid? facilityId = null,
        bool? present = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await visitors.ListAsync(
            http.GetSession(), new VisitorFilter(facilityId, present), new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<VisitorItem>> ArriveAsync(
        NewVisitor request, HttpContext http, VisitorService visitors, CancellationToken cancellationToken)
    {
        var collection = Collection(http, "visitors");
        return TypedResults.Created(collection, await visitors.ArriveAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "SignVisitorIn", request), collection,
            cancellationToken));
    }

    private static async Task<Ok<VisitorItem>> LeaveAsync(
        Guid id, HttpContext http, VisitorService visitors, CancellationToken cancellationToken) =>
        TypedResults.Ok(await visitors.LeaveAsync(
            http.GetSession(), id, WriteKeys.Read(http.Request, $"SignVisitorOut:{id}", string.Empty),
            Collection(http, "visitors"), cancellationToken));

    private static async Task<NoContent> DeleteVisitorAsync(
        Guid id, HttpContext http, VisitorService visitors, CancellationToken cancellationToken)
    {
        await visitors.DeleteAsync(http.GetSession(), id, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<IReadOnlyList<SecurityPerson>>> ListPeopleAsync(
        HttpContext http, SecurityPeople people, Guid facilityId, CancellationToken cancellationToken) =>
        TypedResults.Ok(await people.ListAsync(http.GetSession(), facilityId, cancellationToken));

    private static async Task<Ok<IReadOnlyList<IncidentReportRow>>> ReadReportAsync(
        HttpContext http, IncidentReport report, CancellationToken cancellationToken, Guid? facilityId = null,
        bool? today = null, DateOnly? from = null, DateOnly? to = null) =>
        TypedResults.Ok(await report.ReadAsync(
            http.GetSession(), facilityId, WorkPeriod.Read(today, from, to) ?? new WorkPeriod(null, null),
            cancellationToken));
}
