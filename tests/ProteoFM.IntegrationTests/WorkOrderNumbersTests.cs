using ProteoFM.IntegrationTests.Support;
using ProteoFM.Migrator;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.IntegrationTests;

public sealed class WorkOrderNumbersTests(DatabaseFixture database)
{
    private const int Many = 20;

    private readonly TestClock clock = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task NumbersTakenAtOnceHaveNoGapAndNoDouble()
    {
        var organization = await TestOrganization.CreateAsync(database);

        var taken = await Task.WhenAll(Enumerable.Range(0, Many).Select(_ => TakeAsync(organization)));

        Assert.Equal(Enumerable.Range(1, Many), taken.Select(number => number.Sequence).Order());
    }

    [Fact]
    public async Task ARecordThatIsNotSavedLeavesNoGap()
    {
        var organization = await TestOrganization.CreateAsync(database);
        await TakeAsync(organization);

        await Assert.ThrowsAsync<InvalidOperationException>(() => TakeAsync(organization, fails: true));

        Assert.Equal(2, (await TakeAsync(organization)).Sequence);
    }

    [Fact]
    public async Task EachOrganizationCountsAlone()
    {
        var first = await TestOrganization.CreateAsync(database);
        var second = await TestOrganization.CreateAsync(database);
        await TakeAsync(first);

        Assert.Equal(1, (await TakeAsync(second)).Sequence);
        Assert.Equal(2, (await TakeAsync(first)).Sequence);
    }

    [Fact]
    public async Task TheYearChangesAtMidnightOfTheOrganizationAndStartsAgainAtOne()
    {
        var organization = await TestOrganization.CreateAsync(database);
        await organization.ExecuteAsync(
            "UPDATE platform.tenants SET time_zone = 'Europe/Istanbul' WHERE id = $1", organization.Id);
        clock.Advance(new DateTimeOffset(2026, 12, 31, 20, 59, 0, TimeSpan.Zero) - clock.GetUtcNow());
        var before = await TakeAsync(organization);
        clock.Advance(new DateTimeOffset(2026, 12, 31, 22, 30, 0, TimeSpan.Zero) - clock.GetUtcNow());

        Assert.Equal((2026, 1), before);
        Assert.Equal((2027, 1), await TakeAsync(organization));
    }

    private async Task<(int Year, int Sequence)> TakeAsync(TestOrganization organization, bool fails = false)
    {
        var current = new TenantContext();
        await using var context = new ProteoDbContext(
            ProteoDbContextFactory.CreateOptions(database.ApiConnection), current);
        return await new TenantSession(context, current).ExecuteAsync(
            new TenantScope(organization.Id, null),
            async token =>
            {
                var number = await new WorkOrderNumbers(context, clock).TakeAsync(organization.Id, token);
                return fails ? throw new InvalidOperationException("The record is refused.") : number;
            },
            Token);
    }
}
