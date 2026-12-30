using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.LocationSharing;

/// <summary>What a person agrees to before the first position.</summary>
public sealed record SharingTerms(string Purpose, SharingAudience Audience, int SamplingSeconds, int RetentionHours);

/// <param name="Number">The number of the decision that applies. 0 while the organization has never decided.</param>
/// <param name="Terms">Empty while the organization collects no positions.</param>
public sealed record SharingPolicyItem(int Number, SharingTerms? Terms, DateTimeOffset? DecidedAt);

/// <param name="Number">The number of the decision that the person has seen.</param>
public sealed record SharingPolicyChange(
    [property: JsonRequired] int Number, string Purpose, [property: JsonRequired] SharingAudience Audience,
    [property: JsonRequired] int SamplingSeconds, [property: JsonRequired] int RetentionHours);

/// <summary>Keeps the decisions of the organization about live positions. Without one nothing is collected.</summary>
public sealed class SharingPolicyService(
    ProteoDbContext context, OrganizationAccess access, EventRecorder events, TimeProvider clock)
{
    internal const int ShortestSamplingSeconds = 15;
    internal const int LongestSamplingSeconds = 900;
    internal const int ShortestRetentionHours = 1;
    internal const int LongestRetentionHours = 720;
    private const string Subject = "sharing_policy";

    public Task<SharingPolicyItem> ReadAsync(ActiveSession active, CancellationToken cancellationToken) =>
        access.ExecuteAsync(active, Permission.ManageOrgSettings, context.ReadSharingPolicyAsync, cancellationToken);

    public Task<SharingPolicyItem> PublishAsync(
        ActiveSession active, SharingPolicyChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("purpose", change.Purpose, Lengths.Reason);
        CheckRange(errors, "samplingSeconds", change.SamplingSeconds, ShortestSamplingSeconds, LongestSamplingSeconds);
        CheckRange(errors, "retentionHours", change.RetentionHours, ShortestRetentionHours, LongestRetentionHours);
        if (!Enum.IsDefined(change.Audience))
        {
            errors["audience"] = ["not_supported"];
        }

        RejectedException.ThrowIfAny(errors);
        return DecideAsync(
            active, change.Number,
            new SharingTerms(change.Purpose.Trim(), change.Audience, change.SamplingSeconds, change.RetentionHours),
            cancellationToken);
    }

    /// <summary>Ends the collection for everybody. Whoever shares a position now does not any more.</summary>
    public Task<SharingPolicyItem> WithdrawAsync(
        ActiveSession active, int number, CancellationToken cancellationToken) =>
        DecideAsync(active, number, terms: null, cancellationToken);

    private Task<SharingPolicyItem> DecideAsync(
        ActiveSession active, int seen, SharingTerms? terms, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManageOrgSettings, async token =>
        {
            // Whoever sends a position shares this lock, so none is kept after the answer to a withdrawal.
            await access.LockAsync(active, Permission.ManageOrgSettings, token);
            var current = await context.ReadSharingPolicyAsync(token);
            if (current.Number != seen)
            {
                throw new RejectedException(RejectionKind.Conflict, "version.conflict");
            }

            if (current.Terms == terms)
            {
                return current;
            }

            var policy = new SharingPolicy
            {
                TenantId = active.TenantId,
                Number = current.Number + 1,
                Purpose = terms?.Purpose,
                Audience = terms?.Audience,
                SamplingSeconds = terms?.SamplingSeconds,
                RetentionHours = terms?.RetentionHours,
                DecidedAt = clock.GetUtcNow(),
            };
            context.Add(policy);
            events.Audit(
                terms is null ? "sharing_policy.withdrawn" : "sharing_policy.published", Subject, active.TenantId,
                active.UserId, new { policy.Number });
            await context.SaveChangesAsync(token);
            if (terms is not null)
            {
                // A longer time counts only for new positions. Nobody agreed to it for those that exist.
                await context.Database.ExecuteSqlAsync(
                    $"""
                    UPDATE org.sharing_points
                    SET keep_until = measured_at + make_interval(hours => {terms.RetentionHours})
                    WHERE tenant_id = {active.TenantId}
                        AND keep_until > measured_at + make_interval(hours => {terms.RetentionHours})
                    """, token);
            }

            return new SharingPolicyItem(policy.Number, terms, policy.DecidedAt);
        }, cancellationToken);
    }

    private static void CheckRange(Dictionary<string, string[]> errors, string field, int value, int least, int most)
    {
        if (value < least || value > most)
        {
            errors[field] = ["not_supported"];
        }
    }
}

internal static class SharingPolicyQueries
{
    /// <summary>The decision that applies. An organization without one collects nothing.</summary>
    public static async Task<SharingPolicyItem> ReadSharingPolicyAsync(
        this ProteoDbContext context, CancellationToken cancellationToken)
    {
        var row = await context.SharingPolicies.AsNoTracking().OrderByDescending(policy => policy.Number)
            .FirstOrDefaultAsync(cancellationToken);
        return row is null
            ? new SharingPolicyItem(0, null, null)
            : new SharingPolicyItem(
                row.Number,
                row.Purpose is null
                    ? null
                    : new SharingTerms(
                        row.Purpose, row.Audience!.Value, row.SamplingSeconds!.Value, row.RetentionHours!.Value),
                row.DecidedAt);
    }
}
