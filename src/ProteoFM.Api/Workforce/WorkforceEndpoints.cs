using Microsoft.AspNetCore.Http.HttpResults;
using ProteoFM.Api.Auth;
using ProteoFM.Api.Files;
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
        people.MapGet("/affected", ListAffectedAsync).WithName("ListAffectedWork");
        people.MapGet("/mine/qualifications", ListOwnQualificationsAsync).WithName("ListOwnQualifications");
        people.MapGet("/{id:guid}/qualifications", ListQualificationsAsync).WithName("ListQualifications");
        people.MapPost("/{id:guid}/qualifications", AddQualificationAsync).WithName("AddQualification");
        people.MapDelete("/{id:guid}/qualifications/{qualificationId:guid}", RemoveQualificationAsync)
            .WithName("RemoveQualification");
        people.MapPost("/{id:guid}/qualifications/{qualificationId:guid}/document", SetDocumentAsync)
            .WithName("SetQualificationDocument").Accepts<Stream>(FileEndpoints.EveryType);

        var zones = organization.MapGroup("/service-zones");
        zones.MapGet("/", ListZonesAsync).WithName("ListServiceZones");
        zones.MapPost("/", CreateZoneAsync).WithName("CreateServiceZone");
        zones.MapPut("/{id:guid}", ChangeZoneAsync).WithName("ChangeServiceZone");
        zones.MapPut("/{id:guid}/members", SetZoneMembersAsync).WithName("SetServiceZoneMembers");

        var leave = organization.MapGroup("/leave-requests");
        leave.MapGet("/", ListLeaveAsync).WithName("ListLeaveRequests");
        leave.MapGet("/mine", ListOwnLeaveAsync).WithName("ListOwnLeaveRequests");
        leave.MapPost("/", AskForLeaveAsync).WithName("AskForLeave");
        leave.MapPost("/{id:guid}/cancel", CancelLeaveAsync).WithName("CancelLeave");
        leave.MapGet("/{id:guid}/impact", ReadLeaveImpactAsync).WithName("GetLeaveImpact");
        leave.MapPost("/{id:guid}/decision", DecideLeaveAsync).WithName("DecideLeave");

        var conflicts = organization.MapGroup("/outside-people/conflicts");
        conflicts.MapGet("", ListOutsideConflictsAsync).WithName("ListOutsideConflicts");
        conflicts.MapPost("/{id:guid}/decide", DecideOutsideConflictAsync).WithName("DecideOutsideConflict");
    }

    private static async Task<Ok<Page<OutsideConflictItem>>> ListOutsideConflictsAsync(
        HttpContext http, OutsideConflictService service, CancellationToken cancellationToken, Guid? facilityId = null,
        OutsideReview? review = null, int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("review", review));
        return TypedResults.Ok(await service.ListAsync(
            http.GetSession(), facilityId, review, new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Ok<OutsideConflictItem>> DecideOutsideConflictAsync(
        Guid id, OutsideDecision decision, HttpContext http, OutsideConflictService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.DecideAsync(
            http.GetSession(), id, decision, WriteKeys.Read(http.Request, $"DecideOutsideConflict:{id}", decision),
            Collection(http, "outside-people/conflicts"), cancellationToken));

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

    private static async Task<Ok<Page<AffectedWork>>> ListAffectedAsync(
        Guid facilityId, HttpContext http, AffectedWorkReader reader, CancellationToken cancellationToken,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await reader.ListAsync(
            http.GetSession(), facilityId, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Ok<IReadOnlyList<QualificationItem>>> ListQualificationsAsync(
        Guid id, HttpContext http, QualificationService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ListAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<IReadOnlyList<QualificationItem>>> ListOwnQualificationsAsync(
        HttpContext http, QualificationService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ListOwnAsync(http.GetSession(), cancellationToken));

    private static async Task<Ok<IReadOnlyList<QualificationItem>>> AddQualificationAsync(
        Guid id, NewQualification qualification, HttpContext http, QualificationService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.AddAsync(
            http.GetSession(), id, qualification,
            WriteKeys.Read(http.Request, $"AddQualification:{id}", qualification), Qualifications(http, id),
            cancellationToken));

    private static async Task<Ok<IReadOnlyList<QualificationItem>>> RemoveQualificationAsync(
        Guid id, Guid qualificationId, HttpContext http, QualificationService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.RemoveAsync(
            http.GetSession(), id, qualificationId,
            WriteKeys.Read(http.Request, $"RemoveQualification:{qualificationId}", qualificationId),
            Qualifications(http, id), cancellationToken));

    private static async Task<Ok<IReadOnlyList<QualificationItem>>> SetDocumentAsync(
        Guid id, Guid qualificationId, string name, HttpContext http, QualificationService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.SetDocumentAsync(
            http.GetSession(), id, qualificationId, FileEndpoints.ReadUpload(http.Request, name),
            FileEndpoints.ReadKey(http.Request, $"SetQualificationDocument:{qualificationId}", name),
            Qualifications(http, id), cancellationToken));

    private static async Task<Ok<Page<ServiceZoneItem>>> ListZonesAsync(
        HttpContext http, ServiceZoneService service, CancellationToken cancellationToken, Guid? facilityId = null,
        bool? isActive = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await service.ListAsync(
            http.GetSession(), facilityId, isActive, new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<ServiceZoneItem>> CreateZoneAsync(
        NewServiceZone zone, HttpContext http, ServiceZoneService service, CancellationToken cancellationToken)
    {
        var item = await service.CreateAsync(
            http.GetSession(), zone, WriteKeys.Read(http.Request, "CreateServiceZone", zone),
            Collection(http, "service-zones"), cancellationToken);
        return TypedResults.Created($"{Collection(http, "service-zones")}/{item.Id}", item);
    }

    private static async Task<Ok<ServiceZoneItem>> ChangeZoneAsync(
        Guid id, ServiceZoneChange change, HttpContext http, ServiceZoneService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ChangeAsync(
            http.GetSession(), id, change, WriteKeys.Read(http.Request, $"ChangeServiceZone:{id}", change),
            Collection(http, "service-zones"), cancellationToken));

    private static async Task<Ok<ServiceZoneItem>> SetZoneMembersAsync(
        Guid id, MemberSelection selection, HttpContext http, ServiceZoneService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.SetMembersAsync(
            http.GetSession(), id, selection, WriteKeys.Read(http.Request, $"SetServiceZoneMembers:{id}", selection),
            Collection(http, "service-zones"), cancellationToken));

    private static async Task<Ok<Page<LeaveItem>>> ListLeaveAsync(
        Guid facilityId, HttpContext http, LeaveService service, CancellationToken cancellationToken,
        LeaveStatus? status = null, int? page = null, int? pageSize = null)
    {
        QueryValues.Check(("status", status));
        return TypedResults.Ok(await service.ListAsync(
            http.GetSession(), facilityId, status, new PageRequest(page, pageSize), cancellationToken));
    }

    private static async Task<Ok<Page<LeaveItem>>> ListOwnLeaveAsync(
        HttpContext http, LeaveService service, CancellationToken cancellationToken, int? page = null,
        int? pageSize = null) =>
        TypedResults.Ok(await service.ListOwnAsync(
            http.GetSession(), new PageRequest(page, pageSize), cancellationToken));

    private static async Task<Created<LeaveItem>> AskForLeaveAsync(
        NewLeaveRequest leave, HttpContext http, LeaveService service, CancellationToken cancellationToken)
    {
        var item = await service.AskAsync(
            http.GetSession(), leave, WriteKeys.Read(http.Request, "AskForLeave", leave),
            Collection(http, "leave-requests"), cancellationToken);
        return TypedResults.Created($"{Collection(http, "leave-requests")}/{item.Id}", item);
    }

    private static async Task<Ok<LeaveItem>> CancelLeaveAsync(
        Guid id, LeaveCancellation cancellation, HttpContext http, LeaveService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.CancelAsync(
            http.GetSession(), id, cancellation, WriteKeys.Read(http.Request, $"CancelLeave:{id}", cancellation),
            Collection(http, "leave-requests"), cancellationToken));

    private static async Task<Ok<LeaveImpact>> ReadLeaveImpactAsync(
        Guid id, HttpContext http, LeaveService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.ReadImpactAsync(http.GetSession(), id, cancellationToken));

    private static async Task<Ok<LeaveImpact>> DecideLeaveAsync(
        Guid id, LeaveDecision decision, HttpContext http, LeaveService service,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await service.DecideAsync(
            http.GetSession(), id, decision, WriteKeys.Read(http.Request, $"DecideLeave:{id}", decision),
            Collection(http, "leave-requests"), cancellationToken));

    private static string Qualifications(HttpContext http, Guid membershipId) =>
        $"{Collection(http, "workforce")}/{membershipId}/qualifications";

    private static string Collection(HttpContext http, string name) =>
        $"/api/v1/orgs/{http.GetSession().TenantId}/{name}";
}
