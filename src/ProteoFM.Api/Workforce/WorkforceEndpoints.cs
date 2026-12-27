using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Api.Workforce;

/// <summary>Who works when, and what each person can do.</summary>
internal static class WorkforceEndpoints
{
    public static void MapWorkforce(this IEndpointRouteBuilder organization)
    {
        var shifts = organization.MapGroup("/shifts");
        shifts.MapGet("/", ListShiftsAsync).WithName("ListShifts");
        shifts.MapPost("/", CreateShiftAsync).WithName("CreateShift");
        shifts.MapPut("/{id:guid}", ChangeShiftAsync).WithName("ChangeShift");
        shifts.MapPut("/{id:guid}/members", SetShiftMembersAsync).WithName("SetShiftMembers");

        var skills = organization.MapGroup("/skills");
        skills.MapGet("/", ListSkillsAsync).WithName("ListSkills");
        skills.MapPost("/", CreateSkillAsync).WithName("CreateSkill");
        skills.MapPut("/{id:guid}", ChangeSkillAsync).WithName("ChangeSkill");

        var people = organization.MapGroup("/workforce");
        people.MapGet("/", ListPeopleAsync).WithName("ListWorkforce");
        people.MapPut("/{id:guid}", ChangeProfileAsync).WithName("ChangeWorkforceProfile");
        people.MapPost("/{id:guid}/absences", AddAbsenceAsync).WithName("AddAbsence");
        people.MapDelete("/{id:guid}/absences/{absenceId:guid}", RemoveAbsenceAsync).WithName("RemoveAbsence");
    }

    private static async Task<Ok<Page<ShiftItem>>> ListShiftsAsync(
        HttpContext http, ShiftService service, CancellationToken cancellationToken, Guid? facilityId = null,
        bool? isActive = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(
            http.GetSession(), facilityId, isActive, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<ShiftItem>> CreateShiftAsync(
        NewShift shift, HttpContext http, ShiftService service, CancellationToken cancellationToken)
    {
        var item = await service.CreateAsync(
            http.GetSession(), shift, WriteKeys.Read(http.Request, "CreateShift", shift), Collection(http, "shifts"),
            cancellationToken);
        return TypedResults.Created($"{Collection(http, "shifts")}/{item.Id}", item);
    }

    private static async Task<Ok<ShiftItem>> ChangeShiftAsync(
        Guid id, ShiftChange change, HttpContext http, ShiftService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ChangeAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"ChangeShift:{id}", change),
            Collection(http, "shifts"), cancellationToken));

    private static async Task<Ok<ShiftItem>> SetShiftMembersAsync(
        Guid id, MemberSelection selection, HttpContext http, ShiftService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.SetMembersAsync(
            http.GetSession(), id, selection, WriteKeys.Read(http.Request, $"SetShiftMembers:{id}", selection),
            Collection(http, "shifts"), cancellationToken));

    private static async Task<Ok<Page<SkillItem>>> ListSkillsAsync(
        HttpContext http, SkillService service, CancellationToken cancellationToken, bool? isActive = null,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(
            http.GetSession(), isActive, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<SkillItem>> CreateSkillAsync(
        NewSkill skill, HttpContext http, SkillService service, CancellationToken cancellationToken)
    {
        var item = await service.CreateAsync(
            http.GetSession(), skill, WriteKeys.Read(http.Request, "CreateSkill", skill), Collection(http, "skills"),
            cancellationToken);
        return TypedResults.Created($"{Collection(http, "skills")}/{item.Id}", item);
    }

    private static async Task<Ok<SkillItem>> ChangeSkillAsync(
        Guid id, SkillChange change, HttpContext http, SkillService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ChangeAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"ChangeSkill:{id}", change),
            Collection(http, "skills"), cancellationToken));

    private static async Task<Ok<Page<WorkforcePerson>>> ListPeopleAsync(
        Guid facilityId, HttpContext http, WorkforceService service, CancellationToken cancellationToken,
        string? search = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(
            http.GetSession(), facilityId, search, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<WorkforcePerson>> ChangeProfileAsync(
        Guid id, WorkforceProfileChange change, HttpContext http, WorkforceService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ChangeProfileAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"ChangeWorkforceProfile:{id}", change),
            Collection(http, "workforce"), cancellationToken));

    private static async Task<Ok<WorkforcePerson>> AddAbsenceAsync(
        Guid id, NewAbsence absence, HttpContext http, WorkforceService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.AddAbsenceAsync(
            http.GetSession(), id, absence, WriteKeys.Read(http.Request, $"AddAbsence:{id}", absence),
            Collection(http, "workforce"), cancellationToken));

    private static async Task<Ok<WorkforcePerson>> RemoveAbsenceAsync(
        Guid id, Guid absenceId, HttpContext http, WorkforceService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.RemoveAbsenceAsync(
            http.GetSession(), id, absenceId, WriteKeys.Read(http.Request, $"RemoveAbsence:{absenceId}", absenceId),
            Collection(http, "workforce"), cancellationToken));

    private static string Collection(HttpContext http, string name) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/{name}";
}
