using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Security;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.Security;

/// <summary>The patrol routes, the patrols, and how they were kept.</summary>
internal static class PatrolEndpoints
{
    public static void MapPatrols(this IEndpointRouteBuilder organization)
    {
        var programs = organization.MapGroup("/security/patrol-programs");
        programs.MapGet("", ListProgramsAsync).WithName("ListPatrolPrograms");
        programs.MapPost("", CreateProgramAsync).WithName("CreatePatrolProgram");
        programs.MapGet("/{id:guid}", GetProgramAsync).WithName("GetPatrolProgram");
        programs.MapPut("/{id:guid}", ChangeProgramAsync).WithName("ChangePatrolProgram");
        programs.MapPost("/{id:guid}/rounds", StartAsync).WithName("StartPatrol");

        var patrols = organization.MapGroup("/security/patrols");
        patrols.MapGet("", ListAsync).WithName("ListPatrols");
        patrols.MapGet("/{id:guid}", GetAsync).WithName("GetPatrol");
        patrols.MapPost("/{id:guid}/checkpoints/{checkpoint:guid}/visit", VisitAsync).WithName("VisitPatrolPoint");
        patrols.MapPost("/{id:guid}/checkpoints/{checkpoint:guid}/leave-out", LeaveOutAsync).WithName("LeaveOutPatrolPoint");

        organization.MapGet("/reports/patrols", ReadReportAsync).WithName("GetPatrolReport");
    }

    private static string Collection(HttpContext http, string name) => $"/api/v1/orgs/{http.GetSession().TenantId}/{name}";

    private static string Programs(HttpContext http) => Collection(http, "security/patrol-programs");

    private static string Patrols(HttpContext http) => Collection(http, "security/patrols");

    private static async Task<Ok<Page<PatrolProgramItem>>> ListProgramsAsync(
        HttpContext http, PatrolProgramService programs, CancellationToken cancellationToken, Guid? facilityId = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await programs.ListAsync(
            http.GetSession(), facilityId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<PatrolProgramDetails>> CreateProgramAsync(
        NewPatrolProgram request, HttpContext http, PatrolProgramService programs, CancellationToken cancellationToken)
    {
        var created = await programs.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreatePatrolProgram", request), Programs(http),
            cancellationToken);
        return TypedResults.Created($"{Programs(http)}/{created.Id}", created);
    }

    private static async Task<Ok<PatrolProgramDetails>> GetProgramAsync(
        Guid id, HttpContext http, PatrolProgramService programs, CancellationToken cancellationToken) =>
        TypedResults.Ok(await programs.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<PatrolProgramDetails>> ChangeProgramAsync(
        Guid id, PatrolProgramChange change, HttpContext http, PatrolProgramService programs,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await programs.ChangeAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"ChangePatrolProgram:{id}", change),
            $"{Programs(http)}/{id}", cancellationToken));

    private static async Task<Created<PatrolDetails>> StartAsync(
        Guid id, HttpContext http, PatrolService patrols, CancellationToken cancellationToken)
    {
        var created = await patrols.StartAsync(
            http.GetSession(), id, WriteKeys.Read(http.Request, $"StartPatrol:{id}", string.Empty), Patrols(http),
            cancellationToken);
        return TypedResults.Created($"{Patrols(http)}/{created.Id}", created);
    }

    private static async Task<Ok<Page<PatrolItem>>> ListAsync(
        HttpContext http, PatrolReader patrols, CancellationToken cancellationToken, bool mine = false,
        InspectionRoundState? state = null, Guid? facilityId = null, Guid? programId = null, int? page = null,
        int? pageSize = null)
    {
        QueryValues.Check(("state", state));
        return TypedResults.Ok(await patrols.ListAsync(
            http.GetSession(), new InspectionRoundFilter(mine, state, facilityId, programId),
            new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Ok<PatrolDetails>> GetAsync(
        Guid id, HttpContext http, PatrolReader patrols, CancellationToken cancellationToken) =>
        TypedResults.Ok(await patrols.ReadAsync(http.GetSession(), id, cancellationToken));

    /// <summary>Answers with the inspection of the point, which has the questions.</summary>
    private static async Task<Created<InspectionDetails>> VisitAsync(
        Guid id, Guid checkpoint, PatrolArrival arrival, HttpContext http, PatrolService patrols,
        CancellationToken cancellationToken)
    {
        var inspections = Collection(http, "inspections");
        var opened = await patrols.VisitAsync(
            http.GetSession(), id, checkpoint, arrival,
            WriteKeys.Read(http.Request, $"VisitPatrolPoint:{checkpoint}", arrival), inspections, cancellationToken);
        return TypedResults.Created($"{inspections}/{opened.Id}", opened);
    }

    private static async Task<Ok<PatrolDetails>> LeaveOutAsync(
        Guid id, Guid checkpoint, PatrolOmission omission, HttpContext http, PatrolService patrols,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await patrols.LeaveOutAsync(
            http.GetSession(), id, checkpoint, omission,
            WriteKeys.Read(http.Request, $"LeaveOutPatrolPoint:{checkpoint}", omission), $"{Patrols(http)}/{id}",
            cancellationToken));

    private static async Task<Ok<IReadOnlyList<PatrolReportRow>>> ReadReportAsync(
        HttpContext http, PatrolReport report, CancellationToken cancellationToken, Guid? facilityId = null,
        bool? today = null, DateOnly? from = null, DateOnly? to = null) =>
        TypedResults.Ok(await report.ReadAsync(
            http.GetSession(), facilityId, WorkPeriod.Read(today, from, to) ?? new WorkPeriod(null, null),
            cancellationToken));
}
