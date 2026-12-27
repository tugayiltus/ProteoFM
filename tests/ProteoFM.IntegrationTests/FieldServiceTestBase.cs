using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>A site that takes calls and sends its technician to visits.</summary>
public abstract class FieldServiceTestBase(DatabaseFixture database) : ScheduleTestBase(database)
{
    protected const string Phone = "+4930123456";
    protected const string Caller = "Robin Reed";
    private const int Seven = 420;

    private protected static readonly Place Gate = new(52.52, 13.405);

    protected static readonly (HttpStatusCode, string) Forbidden = (HttpStatusCode.Forbidden, "auth.forbidden");

    protected static readonly (HttpStatusCode, string) WrongStatus =
        (HttpStatusCode.Conflict, "work_order.wrong_status");

    /// <summary>The morning of the day of the visits: nobody arrives on an earlier day, and no shift has begun.</summary>
    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await GoToAsync(At(Tomorrow, Seven));
        Admin = Planner;
    }

    private protected Call Telephone => new(Organization.FacilityId);

    private protected Task<Answer> TryCallAsync(Call call, OrganizationClient? person = null, string? key = null) =>
        (person ?? Planner).PostAsync("service-calls", new
        {
            work = new
            {
                facilityId = call.Site,
                categoryId = call.Category,
                workTypeId = WorkType,
                priority = "High",
                title = call.Title,
                description = "No light since this morning.",
                estimateMinutes = Length,
                assignment = new { assigneeId = call.Assignee },
            },
            channel = call.Channel,
            callerName = call.CallerName,
            callerPhone = call.Phone,
            departmentId = call.Department,
            documentNumber = call.Document,
            placeNote = "Behind the gate",
            point = call.Point,
        }, key);

    private protected async Task<Guid> TakeCallAsync(Call call, OrganizationClient? person = null)
    {
        var taken = await TryCallAsync(call, person);
        Assert.True(taken.Status == HttpStatusCode.Created, $"call: {taken.Status} {taken.Body}");
        return IdOf(taken.Body.GetProperty("work"));
    }

    protected async Task<Guid> AddDepartmentAsync(string code = "OR", string name = "Operating rooms")
    {
        var department = await Admin.PostAsync("departments", new { code, name });
        Assert.Equal(HttpStatusCode.Created, department.Status);
        return department.Id;
    }

    protected static Guid IdOf(JsonElement row) => row.GetProperty("id").GetGuid();

    protected async Task<Answer> CallStepAsync(Guid call, string step, Func<int, object> createBody)
    {
        ArgumentNullException.ThrowIfNull(createBody);
        return await Planner.PostAsync($"service-calls/{call}/{step}", createBody(await WorkVersionAsync(call)));
    }

    protected static async Task<IReadOnlyList<Guid>> ListedAsync(OrganizationClient person, string filter = "")
    {
        ArgumentNullException.ThrowIfNull(person);
        return [.. ItemsOf(await person.ReadAsync($"service-calls{filter}")).Select(WorkOf)];
    }

    protected async Task<Answer> TryPlanAsync(
        Guid work, Guid? member = null, DateTimeOffset? startsAt = null, OrganizationClient? person = null,
        int? version = null) =>
        await (person ?? Planner).PostAsync("visits", new
        {
            workOrderId = work,
            workOrderVersion = version ?? await WorkVersionAsync(work),
            membershipId = member ?? Member,
            startsAt = startsAt ?? At(Today, Noon),
        });

    protected async Task<Answer> PlanVisitAsync(
        Guid work, Guid? member = null, DateTimeOffset? startsAt = null)
    {
        var planned = await TryPlanAsync(work, member, startsAt);
        Assert.True(planned.Status == HttpStatusCode.Created, $"visit: {planned.Status} {planned.Body}");
        return planned;
    }

    private protected static Task<Answer> TryArriveAsync(
        OrganizationClient person, Answer visit, Position? position = null) =>
        person.PostAsync($"visits/{visit.Id}/arrive", new { version = visit.Version, position });

    private protected async Task<Answer> ArriveAsync(Answer visit, Position? position = null)
    {
        var arrived = await TryArriveAsync(Technician, visit, position);
        Assert.True(arrived.Status == HttpStatusCode.OK, $"arrive: {arrived.Status} {arrived.Body}");
        return arrived;
    }

    /// <summary>A planner ends the visit of somebody else.</summary>
    protected static Task<Answer> TryCloseAsync(OrganizationClient person, Answer visit, string reason = "Went home ill.")
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(visit);
        return person.PostAsync($"visits/{visit.Id}/close", new { version = visit.Version, reason });
    }

    private protected static Task<Answer> TryFinishAsync(
        OrganizationClient person, Answer visit, Position? position = null, string? note = null) =>
        person.PostAsync($"visits/{visit.Id}/finish", new { version = visit.Version, note, position });

    private protected async Task<Answer> FinishAsync(Answer visit, Position? position = null, string? note = null)
    {
        var finished = await TryFinishAsync(Technician, visit, position, note);
        Assert.True(finished.Status == HttpStatusCode.OK, $"finish: {finished.Status} {finished.Body}");
        return finished;
    }

    private protected Position PositionNow(double latitude = 52.5, double longitude = 13.4) =>
        new(latitude, longitude, 12, Api.Clock.GetUtcNow());

    protected Task<JsonElement> ReadDayAsync(DateOnly day, string filter = "", OrganizationClient? person = null) =>
        (person ?? Planner).ReadAsync($"field-day?facilityId={Organization.FacilityId}&on={Text(day)}{filter}");

    protected static bool IsEmpty(JsonElement row, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return row.GetProperty(name).ValueKind is JsonValueKind.Null;
    }

    private protected sealed record Place(double Latitude, double Longitude);

    private protected sealed record Position(
        double Latitude, double Longitude, double? AccuracyMeters, DateTimeOffset MeasuredAt);

    private protected sealed record Call(
        Guid Site, string Channel = "Phone", string Title = "Lamp is dark", string CallerName = Caller,
        string? Phone = Phone, Guid? Department = null, string? Document = "DOC-17", Place? Point = null,
        Guid? Assignee = null, Guid? Category = null);
}
