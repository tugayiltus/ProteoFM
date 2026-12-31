using System.Net;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Modules.Identity;

namespace ProteoFM.IntegrationTests;

/// <summary>A permit is as visible as its work: facility, sensitive category and the limit by kind of work.</summary>
public sealed class WorkPermitVisibilityTests(DatabaseFixture database, StorageFixture storage)
    : WorkPermitTestBase(database, storage)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HiddenWorkHidesItsPermits(bool isSensitive)
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var category = (await Admin.PostAsync("request-categories", new { name = "Theft", priority = "High" })).Id;
        var work = await SaveWorkAsync(("categoryId", category), ("assignment", new { assigneeId = Technician.Member }));
        var permit = await Office.ApproveAsync(Technician.Client, Approver.Client, work, type, [Technician.Member]);
        var picture = (await Approver.Client.ReadAsync($"{PermitOffice.Permits}/{permit}")).GetProperty("approvalFileId").GetGuid();
        var second = await SignInAsync("second", Role.FacilityAdmin);
        Assert.Equal(permit, PermitOffice.IdOf(await second.Client.ReadAsync($"{PermitOffice.Permits}/{permit}")));
        Assert.Equal(1, await CountAsync(second));

        if (isSensitive)
        {
            await MakeSensitiveAsync(category, await CreateTeamAsync(Technician.Member));
        }
        else
        {
            await LimitToAsync(second.Member, "preventive");
        }

        Assert.Equal(0, await CountAsync(second));
        Assert.DoesNotContain(
            permit.ToString(), (await second.Client.ReadAsync($"{PermitOffice.Permits}?search=pump")).GetRawText(),
            StringComparison.Ordinal);
        foreach (var address in new[]
        {
            $"{PermitOffice.Permits}/{permit}", $"work-orders/{work}/permits",
            $"work-orders/{work}/permit-crew?permitTypeId={type}", $"files/{picture}/content",
        })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await second.Client.GetAsync(address)).Status);
        }

        Assert.Equal(NotFound, (await Office.TryStepAsync(
            second.Client, permit, "suspend", version => new { version, note = "Stop." })).Refusal);
        Assert.Equal(NotFound, (await Office.TryDraftAsync(second.Client, work, type, [Technician.Member])).Refusal);
        Assert.Equal(1, await CountAsync(Technician));
    }

    [Fact]
    public async Task ThePermitsOfAnotherFacilityAreNotFound()
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var permit = await Office.DraftAsync(Technician.Client, await GivenWorkAsync(), type, [Technician.Member]);
        var requester = await SignInAsync("requester", Role.Requester);

        Assert.NotEqual(HttpStatusCode.OK, (await requester.Client.GetAsync($"{PermitOffice.Permits}/{permit}")).Status);
        Assert.NotEqual(HttpStatusCode.OK, (await requester.Client.GetAsync(PermitOffice.Permits)).Status);
    }

    [Fact]
    public async Task TheListIsFilteredByStateAndSearch()
    {
        var type = await Office.ProtectAsync(Admin, WorkType);
        var work = await GivenWorkAsync();
        await Office.DraftAsync(Technician.Client, work, type, [Technician.Member]);
        await Office.SubmitAsync(Technician.Client, work, type, [Technician.Member]);

        Assert.Equal(2, await CountAsync(Approver));
        Assert.Equal(1, await CountAsync(Approver, "?state=Submitted"));
        Assert.Equal(2, await CountAsync(Approver, "?search=pump"));
        Assert.Equal(0, await CountAsync(Approver, "?search=elevator"));
        Assert.Equal(2, await CountAsync(Approver, $"?permitTypeId={type}&facilityId={Organization.FacilityId}"));
    }

    private static async Task<int> CountAsync(Person person, string filter = "")
    {
        var page = await person.Client.ReadAsync($"{PermitOffice.Permits}{filter}");
        var total = page.GetProperty("total").GetInt32();
        Assert.Equal(total, ItemsOf(page).Count);
        return total;
    }
}
