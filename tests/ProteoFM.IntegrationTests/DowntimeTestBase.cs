using System.Net;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>A pump that stood still, with a technician who records it and a planner who corrects it.</summary>
public abstract class DowntimeTestBase(DatabaseFixture database) : MaintenanceTestBase(database)
{
    protected static readonly (HttpStatusCode, string) AlreadyOpen = (HttpStatusCode.Conflict, "downtime.already_open");
    protected static readonly (HttpStatusCode, string) NoSuchRecord = (HttpStatusCode.NotFound, "not_found");
    protected static readonly (HttpStatusCode, string) NotAllowed = (HttpStatusCode.Forbidden, "auth.forbidden");

    protected DateTimeOffset Now => Api.Clock.GetUtcNow();

    protected static string DowntimesOf(Guid asset) => $"assets/{asset}/downtimes";

    /// <summary>What a person sends. Without an end the asset still stands still.</summary>
    protected static Dictionary<string, object?> Stop(
        DateTimeOffset startedAt, DateTimeOffset? endedAt = null, bool isPlanned = false) => new()
        {
            ["isPlanned"] = isPlanned,
            ["startedAt"] = startedAt,
            ["endedAt"] = endedAt,
            ["reason"] = "The bearing is hot.",
        };

    protected async Task<Answer> RecordAsync(Dictionary<string, object?> stop, Guid? asset = null)
    {
        var answer = await Technician.PostAsync(DowntimesOf(asset ?? Pump), stop);
        Assert.True(answer.Status == HttpStatusCode.Created, $"{answer.Status} {answer.Body}");
        return answer;
    }

    protected async Task<Guid> AddFailureModeAsync(string name)
    {
        var created = await Admin.PostAsync("failure-modes", new { name });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    protected async Task<Guid> AddWorkOnAsync(Guid asset, Guid? assignee = null)
    {
        var created = await Planner.PostAsync("work-orders", new
        {
            facilityId = Organization.FacilityId,
            workTypeId = WorkType,
            priority = "Medium",
            title = "Pump leaks",
            description = "Water below the pump.",
            assetId = asset,
            assignment = new { assigneeId = assignee },
        });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    /// <summary>The technician does the work and the planner closes it.</summary>
    protected async Task FinishAsync(Guid work, int minutes = 0)
    {
        await ActAsync(Technician, work, "start");
        Api.Clock.Advance(TimeSpan.FromMinutes(minutes));
        await ActAsync(Technician, work, "submit", version => new { version, solution = "New bearing." });
        await ActAsync(Planner, work, "close");
    }
}
