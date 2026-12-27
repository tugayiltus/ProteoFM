using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Locations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Trials;

public enum SampleKind
{
    WorkOrder,
    Asset,
    Location,
    AssetCategory,
    Facility,
}

/// <param name="FacilityId">The sample site. Null when only other samples are left.</param>
/// <param name="Records">How many samples there are.</param>
/// <param name="WithRecordedTime">How many of them carry recorded time. The removal deletes that time too.</param>
public sealed record SampleSummary(
    Guid Id, DateTimeOffset CreatedAt, Guid? FacilityId, int Records, int WithRecordedTime);

public sealed record SampleItem(SampleKind Kind, Guid Id, string Name);

/// <param name="Removed">How many samples are gone.</param>
/// <param name="Kept">The samples that something refers to, for example real work or a comment. They stay as they are.</param>
public sealed record SampleRemoval(int Removed, IReadOnlyList<SampleItem> Kept);

/// <summary>
/// Adds a small sample site with the services that people use, and removes it again. The removal deletes marked
/// records only, and the database refuses to delete any other.
/// </summary>
public sealed class SampleSetService(
    ProteoDbContext context, ITenantSession session, TenantContext current, OrganizationAccess access,
    LocationService locations, CategoryService categories, AssetService assets, WorkOrderService work,
    EventRecorder events, IOptions<TrialOptions> options, TimeProvider clock)
{
    private const string CodePrefix = "SAMPLE";
    private const string Savepoint = "sample";

    private static readonly Criticality[] AssetPlan = [Criticality.High, Criticality.Medium, Criticality.Low];

    /// <summary>The position of the asset, the kind of work, how urgent it is and in how many days it is due.</summary>
    private static readonly (int Asset, string WorkType, WorkPriority Priority, int DueInDays)[] WorkPlan =
    [
        (0, "corrective", WorkPriority.High, 1),
        (0, "preventive", WorkPriority.Medium, 7),
        (1, "inspection", WorkPriority.Medium, 3),
        (1, "corrective", WorkPriority.Low, 14),
        (2, "preventive", WorkPriority.None, 30),
    ];

    /// <summary>Adds the samples. When there are some already, nothing changes.</summary>
    public Task<SampleSummary> CreateAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return session.ExecuteTogetherAsync(new TenantScope(active.TenantId, active.UserId), async token =>
        {
            await RequireAdministratorAsync(active, token);
            if (await FindAsync(token) is { } present)
            {
                return present;
            }

            var period = await context.TrialPeriods.AsNoTracking().SingleOrDefaultAsync(token);
            if (TrialRules.StateOf(options.Value, period, clock.GetUtcNow()) is not TrialState.Running)
            {
                throw new RejectedException(RejectionKind.Conflict, "trial.not_running");
            }

            var set = new SampleSet
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                CreatedAt = clock.GetUtcNow(),
                CreatedBy = active.UserId,
            };
            context.Add(set);
            events.Audit("samples.added", SampleSet.Subject, set.Id, active.UserId);
            await context.SaveChangesAsync(token);
            current.SampleSetId = set.Id;
            try
            {
                await FillAsync(active, token);
            }
            finally
            {
                current.SampleSetId = null;
            }

            return (await FindAsync(token))!;
        }, cancellationToken);
    }

    /// <summary>
    /// Removes the samples that nothing else refers to. The others stay, and the next call tries them again. It works
    /// after the trial too, and when the installation offers no trials any more.
    /// </summary>
    public Task<SampleRemoval> RemoveAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return session.ExecuteAsync(new TenantScope(active.TenantId, active.UserId), async token =>
        {
            await RequireAdministratorAsync(active, token);
            var set = await context.SampleSets.AsNoTracking().SingleOrDefaultAsync(token);
            if (set is null)
            {
                return new SampleRemoval(0, []);
            }

            // The worker also takes the work first and its period after that, so neither waits for the other in a circle.
            await context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM org.work_orders WHERE sample_set_id IS NOT NULL ORDER BY id FOR UPDATE", token);
            var all = await ListAsync(token);
            var kept = await RemoveAsync(all, token);
            if (kept.Count == 0)
            {
                await context.SampleSets.Where(row => row.Id == set.Id).ExecuteDeleteAsync(token);
            }

            var result = new SampleRemoval(all.Count - kept.Count, kept);
            events.Audit(
                "samples.removed", SampleSet.Subject, set.Id, active.UserId,
                new { result.Removed, Kept = kept.Count });
            await context.SaveChangesAsync(token);
            return result;
        }, cancellationToken);
    }

    /// <summary>Describes the samples of the current organization. Null when there are none.</summary>
    internal async Task<SampleSummary?> FindAsync(CancellationToken cancellationToken)
    {
        var set = await context.SampleSets.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (set is null)
        {
            return null;
        }

        var items = await ListAsync(cancellationToken);
        return new SampleSummary(
            set.Id, set.CreatedAt, items.FirstOrDefault(item => item.Kind is SampleKind.Facility)?.Id, items.Count,
            await context.WorkOrders.CountAsync(
                row => row.SampleSetId != null && context.TimeEntries.Any(entry => entry.WorkOrderId == row.Id),
                cancellationToken));
    }

    private async Task RequireAdministratorAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        var scope = await access.LockAsync(active, Permission.ManageOrgSettings, cancellationToken);
        if (!scope.IsWholeOrganization)
        {
            throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
        }
    }

    private async Task FillAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        var texts = SampleTexts.Languages[active.Language];
        var code = await FindCodeAsync(cancellationToken);
        var zone = await context.Tenants.Where(row => row.Id == active.TenantId).Select(row => row.TimeZone)
            .SingleAsync(cancellationToken);

        async Task<Guid> AddPlaceAsync(LocationKind kind, Guid? parentId, string placeCode, string name) =>
            (await locations.CreateAsync(
                active,
                new NewLocation(kind, parentId, placeCode, name, kind is LocationKind.Facility ? zone : null),
                key: null, string.Empty, cancellationToken)).Id;

        var facility = await AddPlaceAsync(LocationKind.Facility, null, code, texts.Facility);
        var building = await AddPlaceAsync(LocationKind.Building, facility, "B1", texts.Building);
        var room = await AddPlaceAsync(LocationKind.Area, building, "R1", texts.Room);
        var category = await categories.CreateAsync(
            active, new NewCategory(code, texts.Category), key: null, string.Empty, cancellationToken);
        var things = new List<Guid>();
        foreach (var (index, criticality) in AssetPlan.Index())
        {
            var asset = await assets.CreateAsync(
                active,
                new NewAsset
                {
                    Code = string.Create(CultureInfo.InvariantCulture, $"{code}-A{index + 1}"),
                    Name = texts.Assets[index],
                    CategoryId = category.Id,
                    FacilityId = facility,
                    LocationId = room,
                    Criticality = criticality,
                },
                key: null, string.Empty, cancellationToken);
            things.Add(asset.Id);
        }

        await AddWorkAsync(active, facility, things, texts.Work, cancellationToken);
    }

    /// <summary>Nobody is assigned and nobody is reminded.</summary>
    private async Task AddWorkAsync(
        ActiveSession active, Guid facility, List<Guid> things, IReadOnlyList<SampleWorkText> texts,
        CancellationToken cancellationToken)
    {
        var types = await context.WorkTypes.AsNoTracking().Where(row => row.IsActive)
            .OrderBy(row => row.Id).ToListAsync(cancellationToken);
        if (types.Count == 0)
        {
            // An organization can switch off every kind of work. Then it cannot have work, not even a sample.
            return;
        }

        var now = clock.GetUtcNow();
        foreach (var (index, plan) in WorkPlan.Index())
        {
            var type = types.Find(row => row.Key == plan.WorkType) ?? types[0];
            await work.CreateAsync(
                active,
                new NewWorkOrder(
                    facility, LocationId: null, things[plan.Asset], CategoryId: null, type.Id, plan.Priority,
                    texts[index].Title, texts[index].Description, now.AddDays(plan.DueInDays), EstimateMinutes: null,
                    RemindAt: null, Assignment: null),
                key: null, string.Empty, cancellationToken);
        }
    }

    /// <summary>The samples of an earlier set can still be there under a name of their own, and real records too.</summary>
    private async Task<string> FindCodeAsync(CancellationToken cancellationToken)
    {
        var taken = await context.Facilities.Select(row => row.Code)
            .Concat(context.AssetCategories.Select(row => row.Code))
            .Concat(context.Assets.Select(row => row.Code))
            .Where(code => code.StartsWith(CodePrefix)).ToListAsync(cancellationToken);
        for (var number = 1; ; number++)
        {
            var code = number == 1 ? CodePrefix : string.Create(CultureInfo.InvariantCulture, $"{CodePrefix}-{number}");
            if (!taken.Exists(other => other == code || other.StartsWith($"{code}-A", StringComparison.Ordinal)))
            {
                return code;
            }
        }
    }

    /// <summary>The samples, each before the ones that it usually refers to.</summary>
    private async Task<List<SampleItem>> ListAsync(CancellationToken cancellationToken) =>
    [
        .. await context.WorkOrders.Where(row => row.SampleSetId != null).OrderBy(row => row.Id)
            .Select(row => new SampleItem(SampleKind.WorkOrder, row.Id, row.Title)).ToListAsync(cancellationToken),
        .. await context.Assets.Where(row => row.SampleSetId != null).OrderBy(row => row.Id)
            .Select(row => new SampleItem(SampleKind.Asset, row.Id, row.Name)).ToListAsync(cancellationToken),
        .. await context.Locations.Where(row => row.SampleSetId != null).OrderByDescending(row => row.Id)
            .Select(row => new SampleItem(SampleKind.Location, row.Id, row.Name)).ToListAsync(cancellationToken),
        .. await context.AssetCategories.Where(row => row.SampleSetId != null).OrderBy(row => row.Id)
            .Select(row => new SampleItem(SampleKind.AssetCategory, row.Id, row.Name)).ToListAsync(cancellationToken),
        .. await context.Facilities.Where(row => row.SampleSetId != null).OrderBy(row => row.Id)
            .Select(row => new SampleItem(SampleKind.Facility, row.Id, row.Name)).ToListAsync(cancellationToken),
    ];

    /// <returns>The samples that stay. People can have moved samples below others, so it goes on while it helps.</returns>
    private async Task<List<SampleItem>> RemoveAsync(
        List<SampleItem> items, CancellationToken cancellationToken)
    {
        while (true)
        {
            var kept = new List<SampleItem>();
            foreach (var item in items)
            {
                if (!await TryRemoveAsync(item, cancellationToken))
                {
                    kept.Add(item);
                }
            }

            if (kept.Count == 0 || kept.Count == items.Count)
            {
                return kept;
            }

            items = kept;
        }
    }

    private async Task<bool> TryRemoveAsync(SampleItem item, CancellationToken cancellationToken)
    {
        var transaction = context.Database.CurrentTransaction!;
        await transaction.CreateSavepointAsync(Savepoint, cancellationToken);
        try
        {
            var count = await DeleteAsync(item, cancellationToken);
            await transaction.ReleaseSavepointAsync(Savepoint, cancellationToken);
            return count == 1;
        }
        catch (PostgresException exception) when (exception.SqlState
            is PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.RestrictViolation)
        {
            // Something refers to the sample. The savepoint also brings back what was deleted along with it.
            await transaction.RollbackToSavepointAsync(Savepoint, cancellationToken);
            return false;
        }
    }

    private async Task<int> DeleteAsync(SampleItem item, CancellationToken cancellationToken)
    {
        switch (item.Kind)
        {
            case SampleKind.WorkOrder:
                await context.Translations.Where(row => row.SourceId == item.Id
                        || context.Comments.Any(comment => comment.WorkOrderId == item.Id && comment.Id == row.SourceId))
                    .ExecuteDeleteAsync(cancellationToken);
                await context.Escalations.Where(row => row.WorkOrderId == item.Id).ExecuteDeleteAsync(cancellationToken);
                await context.SlaPeriods.Where(row => row.WorkOrderId == item.Id).ExecuteDeleteAsync(cancellationToken);
                await context.TimeEntries.Where(row => row.WorkOrderId == item.Id).ExecuteDeleteAsync(cancellationToken);
                return await context.WorkOrders.Where(row => row.Id == item.Id && row.SampleSetId != null)
                    .ExecuteDeleteAsync(cancellationToken);
            case SampleKind.Asset:
                await context.AssetAttributeValues.Where(row => row.AssetId == item.Id)
                    .ExecuteDeleteAsync(cancellationToken);
                return await context.Assets.Where(row => row.Id == item.Id && row.SampleSetId != null)
                    .ExecuteDeleteAsync(cancellationToken);
            case SampleKind.Location:
                return await context.Locations.Where(row => row.Id == item.Id && row.SampleSetId != null)
                    .ExecuteDeleteAsync(cancellationToken);
            case SampleKind.AssetCategory:
                return await context.AssetCategories.Where(row => row.Id == item.Id && row.SampleSetId != null)
                    .ExecuteDeleteAsync(cancellationToken);
            case SampleKind.Facility:
                return await context.Facilities.Where(row => row.Id == item.Id && row.SampleSetId != null)
                    .ExecuteDeleteAsync(cancellationToken);
            default:
                throw new ArgumentOutOfRangeException(nameof(item), item.Kind, null);
        }
    }
}
