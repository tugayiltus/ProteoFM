using System.Net;
using System.Text.Json;
using ProteoFM.IntegrationTests.Support;

namespace ProteoFM.IntegrationTests;

/// <summary>The fifteen kinds of work and the seven sources that people name (ADR-0054).</summary>
public sealed class WorkLabelTests(DatabaseFixture database) : FindingTestBase(database)
{
    [Theory]
    [InlineData("inspection")]
    [InlineData("project_task")]
    [InlineData("order_task")]
    [InlineData("preventive")]
    [InlineData("corrective")]
    [InlineData("predictive")]
    [InlineData("calibration")]
    [InlineData("general")]
    [InlineData("downtime")]
    [InlineData("condition_monitoring")]
    [InlineData("safety_incident")]
    [InlineData("service_request")]
    [InlineData("periodic")]
    [InlineData("emergency")]
    [InlineData("compliance")]
    public async Task EachKindOfWorkIsEnteredAndFound(string key)
    {
        await CreateWorkAsync();
        var type = await TypeAsync(key);
        var other = await TypeAsync(key == "general" ? "periodic" : "general");
        var created = await Admin.PostAsync("work-orders", Body(type));
        Assert.Equal(HttpStatusCode.Created, created.Status);

        var found = ItemsOf(await Admin.ReadAsync($"work-orders?workTypeId={type}"));

        var row = Assert.Single(found, one => one.GetProperty("id").GetGuid() == created.Id);
        Assert.Equal(key, TextOf(row.GetProperty("workType"), "key"));
        Assert.Equal("Open", TextOf(row, "status"));
        Assert.Empty(ItemsOf(await Admin.ReadAsync($"work-orders?workTypeId={other}")));
    }

    /// <summary>It is work with a name of its own. It opens no form and no finding.</summary>
    [Fact]
    public async Task ASafetyIncidentOpensNoOtherModule()
    {
        var created = await Admin.PostAsync("work-orders", Body(await TypeAsync("safety_incident")));

        Assert.Equal(HttpStatusCode.Created, created.Status);
        Assert.Empty(ItemsOf(await Admin.ReadAsync("inspections")));
        Assert.Empty(ItemsOf(await Admin.ReadAsync(Findings)));
    }

    [Fact]
    public async Task CorrectiveWorkFromATemplateIsCountedOnce()
    {
        await CreateWorkAsync();
        var template = await Admin.PostAsync("work-order-templates", new
        {
            name = "Pump",
            title = "Pump",
            description = "Look at it.",
            workTypeId = WorkType,
            priority = "Low",
        });
        Assert.Equal(HttpStatusCode.Created, template.Status);
        var created = await Admin.PostAsync("work-orders", Body(WorkType, template.Id));
        Assert.Equal(HttpStatusCode.Created, created.Status);

        var both = await Admin.ReadAsync($"work-orders?workTypeId={WorkType}&source=Template");

        Assert.Equal(1, both.GetProperty("total").GetInt32());
        var row = Assert.Single(ItemsOf(both));
        Assert.Equal(created.Id, row.GetProperty("id").GetGuid());
        Assert.Equal("Template", TextOf(row, "source"));
        Assert.Equal(2, (await Admin.ReadAsync($"work-orders?workTypeId={WorkType}")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task WorkForAFindingComesFromAnEvent()
    {
        await CreateWorkAsync();
        var (_, finding) = await CriticalFindingAsync();
        await AssignFindingAsync(finding, Technician.Member);
        var order = await CreateOrderAsync(Admin, finding);
        Assert.True(order.Status is HttpStatusCode.OK or HttpStatusCode.Created, $"order: {order.Status} {order.Body}");

        var row = Assert.Single(ItemsOf(await Admin.ReadAsync("work-orders?source=Event")));

        Assert.Equal("Event", TextOf(row, "source"));
        Assert.Empty(ItemsOf(await Admin.ReadAsync("work-orders?source=Template")));
    }

    [Theory]
    [InlineData("AutomaticAlarm")]
    [InlineData("StockThreshold")]
    [InlineData("AiFaultDetection")]
    [InlineData("AiPrediction")]
    [InlineData("AiAnomaly")]
    public async Task ASourceThatDoesNotExistYetIsRefused(string source)
    {
        var refused = await Admin.GetAsync($"work-orders?source={source}");

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), refused.Refusal);
        Assert.Equal(["source"], refused.Fields);
    }

    [Theory]
    [InlineData("None")]
    [InlineData("Low")]
    [InlineData("Medium")]
    [InlineData("High")]
    [InlineData("VeryHigh")]
    public async Task EachPriorityIsAFilter(string priority)
    {
        await CreateWorkAsync();
        var created = await Admin.PostAsync("work-orders", Body(WorkType, priority: priority));
        Assert.Equal(HttpStatusCode.Created, created.Status);

        var found = ItemsOf(await Admin.ReadAsync($"work-orders?priority={priority}"));

        Assert.Contains(found, row => row.GetProperty("id").GetGuid() == created.Id);
        Assert.All(found, row => Assert.Equal(priority, TextOf(row, "priority")));
    }

    private object Body(Guid workTypeId, Guid? templateId = null, string priority = "Medium") => new
    {
        facilityId = Organization.FacilityId,
        workTypeId,
        templateId,
        priority,
        title = "Work",
        description = "What has to be done.",
        assignment = new { },
    };

    private async Task<Guid> TypeAsync(string key) => (Guid)(await Organization.ExecuteAsync(
        "SELECT id FROM org.work_types WHERE tenant_id = $1 AND key = $2", Organization.Id, key))!;
}
