using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Api.Inspections;

/// <summary>The programs, and the rounds that they produce.</summary>
internal static class InspectionRoundEndpoints
{
    public static void MapInspectionRounds(this IEndpointRouteBuilder organization)
    {
        var programs = organization.MapGroup("/inspection-programs");
        programs.MapGet("", ListProgramsAsync).WithName("ListInspectionPrograms");
        programs.MapPost("", CreateProgramAsync).WithName("CreateInspectionProgram");
        programs.MapGet("/{id:guid}", GetProgramAsync).WithName("GetInspectionProgram");
        programs.MapPut("/{id:guid}", ChangeProgramAsync).WithName("ChangeInspectionProgram");
        programs.MapPost("/{id:guid}/rounds", StartRoundAsync).WithName("StartInspectionRound");

        var rounds = organization.MapGroup("/inspection-rounds");
        rounds.MapGet("", ListRoundsAsync).WithName("ListInspectionRounds");
        rounds.MapGet("/{id:guid}", GetRoundAsync).WithName("GetInspectionRound");
        rounds.MapPost("/{id:guid}/checkpoints/{checkpoint:guid}/open", OpenAsync).WithName("OpenRoundCheckpoint");
        rounds.MapPost("/{id:guid}/checkpoints/{checkpoint:guid}/settle", SettleAsync).WithName("SettleRoundCheckpoint");
    }

    private static string Collection(HttpContext http, string name) => $"/api/v1/orgs/{http.GetSession().TenantId}/{name}";

    private static string Programs(HttpContext http) => Collection(http, "inspection-programs");

    private static string Rounds(HttpContext http) => Collection(http, "inspection-rounds");

    private static async Task<Ok<Page<InspectionProgramItem>>> ListProgramsAsync(
        HttpContext http, InspectionProgramReader programs, CancellationToken cancellationToken, Guid? facilityId = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await programs.ListAsync(
            http.GetSession(), facilityId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<InspectionProgramDetails>> CreateProgramAsync(
        NewInspectionProgram request, HttpContext http, InspectionProgramService programs,
        CancellationToken cancellationToken)
    {
        var created = await programs.CreateAsync(
            http.GetSession(), request, WriteKeys.Read(http.Request, "CreateInspectionProgram", request), Programs(http),
            cancellationToken);
        return TypedResults.Created($"{Programs(http)}/{created.Id}", created);
    }

    private static async Task<Ok<InspectionProgramDetails>> GetProgramAsync(
        Guid id, HttpContext http, InspectionProgramReader programs, CancellationToken cancellationToken) =>
        TypedResults.Ok(await programs.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<InspectionProgramDetails>> ChangeProgramAsync(
        Guid id, InspectionProgramChange change, HttpContext http, InspectionProgramService programs,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await programs.ChangeAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"ChangeInspectionProgram:{id}", change),
            $"{Programs(http)}/{id}", cancellationToken));

    private static async Task<Created<InspectionRoundDetails>> StartRoundAsync(
        Guid id, HttpContext http, InspectionRoundService rounds, CancellationToken cancellationToken)
    {
        var created = await rounds.StartAsync(
            http.GetSession(), id, WriteKeys.Read(http.Request, $"StartInspectionRound:{id}", string.Empty), Rounds(http),
            cancellationToken);
        return TypedResults.Created($"{Rounds(http)}/{created.Id}", created);
    }

    private static async Task<Ok<Page<InspectionRoundItem>>> ListRoundsAsync(
        HttpContext http, InspectionRoundReader rounds, CancellationToken cancellationToken, bool mine = false,
        InspectionRoundState? state = null, Guid? facilityId = null, Guid? programId = null, int? page = null,
        int? pageSize = null)
    {
        QueryValues.Check(("state", state));
        return TypedResults.Ok(await rounds.ListAsync(
            http.GetSession(), new InspectionRoundFilter(mine, state, facilityId, programId), new PageRequest(page, pageSize),
            cancellationToken));
    }

    private static async Task<Ok<InspectionRoundDetails>> GetRoundAsync(
        Guid id, HttpContext http, InspectionRoundReader rounds, CancellationToken cancellationToken) =>
        TypedResults.Ok(await rounds.ReadAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Created<InspectionDetails>> OpenAsync(
        Guid id, Guid checkpoint, HttpContext http, InspectionRoundService rounds, CancellationToken cancellationToken)
    {
        var inspections = Collection(http, "inspections");
        var opened = await rounds.OpenAsync(
            http.GetSession(), id, checkpoint,
            WriteKeys.Read(http.Request, $"OpenRoundCheckpoint:{checkpoint}", string.Empty), inspections, cancellationToken);
        return TypedResults.Created($"{inspections}/{opened.Id}", opened);
    }

    private static async Task<Ok<InspectionRoundDetails>> SettleAsync(
        Guid id, Guid checkpoint, CheckpointSettlement settlement, HttpContext http, InspectionRoundService rounds,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await rounds.SettleAsync(
            http.GetSession(), id, checkpoint, settlement,
            WriteKeys.Read(http.Request, $"SettleRoundCheckpoint:{checkpoint}", settlement), $"{Rounds(http)}/{id}",
            cancellationToken));
}
