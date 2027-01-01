using ProteoFM.Modules.Assets;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.WorkOrders;

namespace ProteoFM.Modules.Reliability;

/// <summary>
/// The method against what really happened. Only counts are given, never a rate: an asset has too few failures for one.
/// </summary>
/// <param name="Checks">How often the method looked, once a week.</param>
/// <param name="ChecksWithoutData">The looks without enough data. They are neither right nor wrong.</param>
/// <param name="Undecided">The signs whose horizon is not over yet.</param>
/// <param name="Hits">The signs that a failure followed within the horizon.</param>
/// <param name="FalseAlarms">The signs that no failure followed.</param>
/// <param name="Failures">The failures of the period.</param>
/// <param name="FoundFailures">Those with a sign before them.</param>
/// <param name="MissedFailures">Those without a sign, although there was enough data.</param>
/// <param name="FailuresWithoutData">Those before which there was never enough data.</param>
/// <param name="IsSampleSufficient">Whether there were enough failures to judge the method at all.</param>
public sealed record RiskReviewResult(
    RiskKind Kind, int HorizonDays, int Checks, int ChecksWithoutData, int Undecided, int Hits, int FalseAlarms,
    int Failures, int FoundFailures, int MissedFailures, int FailuresWithoutData, bool IsSampleSufficient);

public sealed record RiskReview(
    AssetReference Asset, DateOnly From, DateOnly To, string Method, int MethodVersion,
    IReadOnlyList<RiskReviewResult> Results);

/// <summary>Runs the method over an earlier period, each time with only the data that was known on that day.</summary>
public sealed class RiskReviewService(
    ProteoDbContext context, OrganizationAccess access, AssetReader assets, RiskHistory history, TimeProvider clock)
{
    /// <summary>With fewer failures the counts say nothing about the method.</summary>
    public const int MinimumFailures = 10;

    private const int DaysOfStep = 7;
    private const int DefaultDays = 180;
    private const int LongestDays = 366;

    public Task<RiskReview> ReadAsync(
        ActiveSession active, Guid assetId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var last = to ?? today;
        if (last > today || last.DayNumber < LongestDays)
        {
            RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["to"] = ["invalid"] });
        }

        var first = from ?? last.AddDays(-DefaultDays);
        if (first > last || last.DayNumber - first.DayNumber > LongestDays)
        {
            RejectedException.ThrowIfAny(new Dictionary<string, string[]> { ["from"] = ["invalid"] });
        }

        return access.ExecuteForMemberAsync(active, async (grants, token) =>
        {
            var scope = AccessRules.ScopeOf(grants, Permission.ViewReports)
                ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            var asset = await assets.FindAsync(scope, assetId, token);
            var withWork = AccessRules.ScopeOf(grants, Permission.ManageWorkOrders)?.Includes(asset.FacilityId) == true
                && await context.ReadLimitsAsync(active.UserId, token) is null;
            var records = await history.ReadAsync(assetId, withWork, isPast: true, token);
            var start = new DateTimeOffset(first.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            var looks = new List<(DateTimeOffset At, AssetPast Past)>();
            for (var at = start; at <= now && DateOnly.FromDateTime(at.UtcDateTime) <= last; at = at.AddDays(DaysOfStep))
            {
                looks.Add((at, await history.ReadPastAsync(records, at, token)));
            }

            var happened = records.KnownAt(now).Failures.Select(row => row.At).Where(row => row > start).ToList();
            return new RiskReview(
                new(asset.Id, asset.Code, asset.Name, asset.SampleSetId is not null), first, last, RiskMethod.Name,
                RiskMethod.Version,
                [.. Enum.GetValues<RiskKind>().Select(kind => Count(
                    kind, [.. looks.Select(look => (look.At, RiskMethod.Assess(kind, look.Past, look.At)))],
                    happened, start, EndOf(last, now), now))]);
        }, cancellationToken);
    }

    /// <param name="kind">The kind that is checked.</param>
    /// <param name="looks">What the method said, each time with the data of that moment.</param>
    /// <param name="happened">When the asset failed, also after the period, as it is known now.</param>
    /// <param name="from">The start of the period.</param>
    /// <param name="until">Its end. Later failures only decide about the last signs.</param>
    /// <param name="now">The present moment.</param>
    public static RiskReviewResult Count(
        RiskKind kind, IReadOnlyList<(DateTimeOffset At, RiskAssessment Result)> looks,
        IReadOnlyList<DateTimeOffset> happened, DateTimeOffset from, DateTimeOffset until, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(looks);
        ArgumentNullException.ThrowIfNull(happened);
        var horizon = TimeSpan.FromDays(RiskMethod.HorizonDaysOf(kind));
        var (hits, falseAlarms, undecided) = (0, 0, 0);
        foreach (var (at, _) in looks.Where(look => look.Result.IsSign))
        {
            if (happened.Any(row => row > at && row <= at + horizon))
            {
                hits++;
            }
            else if (at + horizon > now)
            {
                undecided++;
            }
            else
            {
                falseAlarms++;
            }
        }

        var (found, missed, unknown) = (0, 0, 0);
        var failures = happened.Where(row => row > from && row <= until).ToList();
        foreach (var failure in failures)
        {
            var before = looks.Where(look => look.At < failure && look.At + horizon >= failure)
                .Select(look => look.Result).ToList();
            if (before.Any(row => row.IsSign))
            {
                found++;
            }
            else if (before.All(row => row.Confidence is RiskConfidence.Insufficient))
            {
                unknown++;
            }
            else
            {
                missed++;
            }
        }

        return new(
            kind, RiskMethod.HorizonDaysOf(kind), looks.Count,
            looks.Count(look => look.Result.Confidence is RiskConfidence.Insufficient), undecided, hits, falseAlarms,
            failures.Count, found, missed, unknown, failures.Count >= MinimumFailures);
    }

    private static DateTimeOffset EndOf(DateOnly day, DateTimeOffset now)
    {
        var end = new DateTimeOffset(day.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        return end < now ? end : now;
    }
}
