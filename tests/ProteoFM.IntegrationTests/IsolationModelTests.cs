using Microsoft.EntityFrameworkCore;
using ProteoFM.IntegrationTests.Support;
using ProteoFM.Migrator;
using ProteoFM.Modules.Data;

namespace ProteoFM.IntegrationTests;

public sealed class IsolationModelTests(DatabaseFixture database)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void EveryEntityOfAnOrganizationHasAFilter()
    {
        using var context = new ProteoDbContextFactory().CreateDbContext([]);
        var entities = context.Model.GetEntityTypes()
            .Where(entity => entity.FindProperty("TenantId") is not null).ToList();

        Assert.NotEmpty(entities);
        Assert.Empty(entities.Where(entity => entity.GetDeclaredQueryFilters().Count == 0).Select(entity => entity.ClrType.Name));
    }

    /// <summary>The worker finds work of all organizations, and then handles each record inside its own.</summary>
    [Fact]
    public async Task TheWorkerForgetsOtherOrganizationsWhenItChoosesOne()
    {
        var own = await TestOrganization.CreateAsync(database);
        var other = await TestOrganization.CreateAsync(database);
        await IsolationSeed.FillAsync(own);
        await IsolationSeed.FillAsync(other);
        Guid[] both = [own.Id, other.Id];
        var expected = await WorkOfAsync(own);
        var others = await WorkOfAsync(other);
        Assert.Equal(3, expected.Length);
        var current = new TenantContext();
        await using var context = new ProteoDbContext(
            ProteoDbContextFactory.CreateOptions(database.WorkerConnection), current);
        var foreign = await context.WorkOrders.IgnoreQueryFilters()
            .Where(row => row.TenantId == other.Id).Select(row => row.Id).SingleAsync(Token);

        // Without an organization only the declared discovery sees something, and it says so with IgnoreQueryFilters.
        Assert.Empty(await context.WorkOrders.ToListAsync(Token));
        Assert.Empty(await context.SlaPeriods.ToListAsync(Token));
        Assert.Empty(await context.Recurrences.ToListAsync(Token));
        Assert.Empty(await context.MaintenancePlans.ToListAsync(Token));
        Assert.Empty(await context.Meters.ToListAsync(Token));
        Assert.Empty(await context.ImportBatches.Select(row => row.Id).ToListAsync(Token));
        Assert.Empty(await context.Outbox.ToListAsync(Token));
        Assert.Equal(both.Order(), (await WideAsync(context, both)).Distinct().Order());

        await new TenantSession(context, current).ExecuteAsync(new TenantScope(own.Id, null), async token =>
        {
            Assert.Equal([own.Id], (await WideAsync(context, both)).Distinct());
            Assert.Empty(await LockAsync(context, foreign, token));
            Assert.Empty(await context.WorkOrders.IgnoreQueryFilters().Where(row => row.Id == foreign).ToListAsync(token));
            Assert.Empty(await context.WorkOrders.IgnoreQueryFilters().Where(row => others.Contains(row.Id)).ToListAsync(token));

            // Exactly the work of this organization, and the worker can hold each of it.
            Assert.Equal(expected.Order(), (await context.WorkOrders.Select(row => row.Id).ToListAsync(token)).Order());
            foreach (var mine in expected)
            {
                Assert.Equal(mine, Assert.Single(await LockAsync(context, mine, token)));
            }

            return true;
        }, Token);
    }

    /// <summary>Every work of the organization, read past the policies.</summary>
    private static async Task<Guid[]> WorkOfAsync(TestOrganization organization) =>
        (Guid[])(await organization.ExecuteAsync(
            "SELECT array_agg(id) FROM org.work_orders WHERE tenant_id = $1", organization.Id))!;

    /// <summary>Without the filter of the model, so that only the policies of the database decide.</summary>
    private static Task<List<Guid>> LockAsync(ProteoDbContext context, Guid id, CancellationToken cancellationToken) =>
        context.WorkOrders.FromSql($"SELECT * FROM org.work_orders WHERE id = {id} FOR UPDATE SKIP LOCKED")
            .IgnoreQueryFilters().Select(row => row.Id).ToListAsync(cancellationToken);

    /// <summary>The organizations whose work, periods, rules, plans, meters, imports and events are visible without the filters of the model.</summary>
    private static async Task<List<Guid>> WideAsync(ProteoDbContext context, Guid[] organizations) =>
    [
        .. await context.WorkOrders.IgnoreQueryFilters().Where(row => organizations.Contains(row.TenantId))
            .Select(row => row.TenantId).ToListAsync(Token),
        .. await context.SlaPeriods.IgnoreQueryFilters().Where(row => organizations.Contains(row.TenantId))
            .Select(row => row.TenantId).ToListAsync(Token),
        .. await context.Recurrences.IgnoreQueryFilters().Where(row => organizations.Contains(row.TenantId))
            .Select(row => row.TenantId).ToListAsync(Token),
        .. await context.MaintenancePlans.IgnoreQueryFilters().Where(row => organizations.Contains(row.TenantId))
            .Select(row => row.TenantId).ToListAsync(Token),
        .. await context.Meters.IgnoreQueryFilters().Where(row => organizations.Contains(row.TenantId))
            .Select(row => row.TenantId).ToListAsync(Token),
        .. await context.ImportBatches.IgnoreQueryFilters().Where(row => organizations.Contains(row.TenantId))
            .Select(row => row.TenantId).ToListAsync(Token),
        .. await context.Outbox.IgnoreQueryFilters().Where(row => organizations.Contains(row.TenantId))
            .Select(row => row.TenantId).ToListAsync(Token),
    ];
}
