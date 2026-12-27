using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Cleaning;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Api.Cleaning;

/// <summary>The programs of cleaning, their rounds, the check of the supervisor and the report.</summary>
internal static class CleaningEndpoints
{
    public static void MapCleaning(this IEndpointRouteBuilder organization)
    {
        var programs = organization.MapGroup("/cleaning/programs");
        programs.MapGet("", ListProgramsAsync).WithName("ListCleaningPrograms");
        programs.MapPost("", CreateProgramAsync).WithName("CreateCleaningProgram");
        programs.MapGet("/{id:guid}", GetProgramAsync).WithName("GetCleaningProgram");
        programs.MapPut("/{id:guid}", ChangeProgramAsync).WithName("ChangeCleaningProgram");
        programs.MapPost("/{id:guid}/rounds", StartRoundAsync).WithName("StartCleaningRound");

        var rounds = organization.MapGroup("/cleaning/rounds");
        rounds.MapGet("", ListRoundsAsync).WithName("ListCleaningRounds");
        rounds.MapGet("/{id:guid}", GetRoundAsync).WithName("GetCleaningRound");
        rounds.MapPost("/{id:guid}/checkpoints/{checkpoint:guid}/confirm", ConfirmAsync).WithName("ConfirmCleaningPlace");
        rounds.MapPost("/{id:guid}/checkpoints/{checkpoint:guid}/leave-out", LeaveOutAsync).WithName("LeaveOutCleaningPlace");
        rounds.MapPost("/{id:guid}/check", CheckAsync).WithName("CheckCleaningRound");

        organization.MapGet("/reports/cleaning", ReadReportAsync).WithName("GetCleaningReport");
    }

    private static string Collection(HttpContext http, string name) => $"/api/v1/orgs/{http.GetSession().TenantId}/{name}";

    private static string Programs(HttpContext http) => Collection(http, "cleaning/programs");

    private static string Rounds(HttpContext http) => Collection(http, "cleaning/rounds");

    private static async Task<Ok<Page<CleaningProgramItem>>> ListProgramsAsync(
        HttpContext http, CleaningProgramService programs, CancellationToken cancellationToken, Guid? facilityId = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await programs.ListAsync(
            http.GetSession(), facilityId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<CleaningProgramDetails>> CreateProgramAsync(
        NewCleaningProgram request, HttpContext http, CleaningProgramService programs, CancellationToken cancellationToken)
    {
        var created = await programs.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateCleaningProgram", request), Programs(http),
            cancellationToken);
        return TypedResults.Created($"{Programs(http)}/{created.Id}", created);
    }

    private static async Task<Ok<CleaningProgramDetails>> GetProgramAsync(
        Guid id, HttpContext http, CleaningProgramService programs, CancellationToken cancellationToken) =>
        TypedResults.Ok(await programs.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<CleaningProgramDetails>> ChangeProgramAsync(
        Guid id, CleaningProgramChange change, HttpContext http, CleaningProgramService programs,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await programs.ChangeAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"ChangeCleaningProgram:{id}", change),
            $"{Programs(http)}/{id}", cancellationToken));

    private static async Task<Created<CleaningRoundDetails>> StartRoundAsync(
        Guid id, HttpContext http, CleaningRoundService rounds, CancellationToken cancellationToken)
    {
        var created = await rounds.StartAsync(
            http.GetSession(), id, WriteKeys.Read(http.Request, $"StartCleaningRound:{id}", string.Empty), Rounds(http),
            cancellationToken);
        return TypedResults.Created($"{Rounds(http)}/{created.Id}", created);
    }

    private static async Task<Ok<Page<CleaningRoundItem>>> ListRoundsAsync(
        HttpContext http, CleaningRoundReader rounds, CancellationToken cancellationToken, bool mine = false,
        InspectionRoundState? state = null, Guid? facilityId = null, Guid? programId = null, Guid? zoneId = null,
        int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("state", state));
        return TypedResults.Ok(await rounds.ListAsync(
            http.GetSession(),
            new CleaningRoundFilter(new InspectionRoundFilter(mine, state, facilityId, programId), zoneId),
            new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Ok<CleaningRoundDetails>> GetRoundAsync(
        Guid id, HttpContext http, CleaningRoundReader rounds, CancellationToken cancellationToken) =>
        TypedResults.Ok(await rounds.ReadAsync(http.GetSession(), id, cancellationToken));

    /// <summary>Answers with the inspection of the place, which has the questions and the photos.</summary>
    private static async Task<Created<InspectionDetails>> ConfirmAsync(
        Guid id, Guid checkpoint, CleaningArrival arrival, HttpContext http, CleaningRoundService rounds,
        CancellationToken cancellationToken)
    {
        var inspections = Collection(http, "inspections");
        var opened = await rounds.ConfirmAsync(
            http.GetSession(), id, checkpoint, arrival,
            WriteKeys.Read(http.Request, $"ConfirmCleaningPlace:{checkpoint}", arrival), inspections, cancellationToken);
        return TypedResults.Created($"{inspections}/{opened.Id}", opened);
    }

    private static async Task<Ok<CleaningRoundDetails>> LeaveOutAsync(
        Guid id, Guid checkpoint, CleaningOmission omission, HttpContext http, CleaningRoundService rounds,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await rounds.LeaveOutAsync(
            http.GetSession(), id, checkpoint, omission,
            WriteKeys.Read(http.Request, $"LeaveOutCleaningPlace:{checkpoint}", omission), $"{Rounds(http)}/{id}",
            cancellationToken));

    private static async Task<Ok<CleaningRoundDetails>> CheckAsync(
        Guid id, CleaningDecision decision, HttpContext http, CleaningRoundService rounds,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await rounds.CheckAsync(
            http.GetSession(), id, decision, WriteKeys.Read(http.Request, $"CheckCleaningRound:{id}", decision),
            $"{Rounds(http)}/{id}", cancellationToken));

    private static async Task<Ok<IReadOnlyList<CleaningReportRow>>> ReadReportAsync(
        HttpContext http, CleaningReport report, CancellationToken cancellationToken, Guid? facilityId = null,
        bool? today = null, DateOnly? from = null, DateOnly? to = null) =>
        TypedResults.Ok(await report.ReadAsync(
            http.GetSession(), facilityId, WorkPeriod.Read(today, from, to) ?? new WorkPeriod(null, null),
            cancellationToken));
}
