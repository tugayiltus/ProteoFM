using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Organizations;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.Integrations;

/// <param name="OutsideId">The number of the person in the outside system.</param>
/// <param name="MembershipId">The person here.</param>
public sealed record OutsidePersonItem(
    Guid Id, string SourceSystem, string OutsideId, Guid MembershipId, string Name, DateTimeOffset CreatedAt);

/// <param name="SourceSystem">The system of a connection that may send people.</param>
/// <param name="OutsideId">The number of the person there.</param>
/// <param name="MembershipId">An active member.</param>
public sealed record NewOutsidePerson(
    [property: JsonRequired] string SourceSystem, [property: JsonRequired] string OutsideId,
    [property: JsonRequired] Guid MembershipId);

/// <summary>Says which number of an outside system belongs to which of our people. Only an administrator does that.</summary>
public sealed class OutsidePersonService(
    ProteoDbContext context, OrganizationAccess access, BookingRules rules, PersonDirectory people,
    IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    public Task<Page<OutsidePersonItem>> ListAsync(
        ActiveSession active, string? sourceSystem, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManageIntegrations, async token =>
        {
            var rows = context.OutsidePeople.AsNoTracking()
                .Where(row => sourceSystem == null || row.SourceSystem == sourceSystem);
            var found = await rows.OrderBy(row => row.SourceSystem).ThenBy(row => row.OutsideId)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<OutsidePersonItem>(await DescribeAsync(found, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>What came before the match waits in the queue of errors and can be repeated from there.</summary>
    public Task<OutsidePersonItem> MatchAsync(
        ActiveSession active, NewOutsidePerson input, WriteKey? key, string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(input);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("sourceSystem", input.SourceSystem, Lengths.Code);
        errors.CheckText("outsideId", input.OutsideId, Lengths.Key);
        RejectedException.ThrowIfAny(errors);
        var outsideId = input.OutsideId.Trim();
        return access.ExecuteAsync(active, Permission.ManageIntegrations, async token =>
        {
            await idempotency.EnterAsync(key, token);
            await access.LockAsync(active, Permission.ManageIntegrations, token);
            if (!await context.Connectors.AnyAsync(
                row => row.SourceSystem == input.SourceSystem && row.RevokedAt == null
                    && row.Scopes.Contains(nameof(IntegrationScope.SendPeople)), token))
            {
                throw FieldChecks.NotSupported("sourceSystem");
            }

            if (!await context.Memberships.AnyAsync(row => row.Id == input.MembershipId && row.IsActive, token))
            {
                throw FieldChecks.NotSupported("membershipId");
            }

            if (await context.OutsidePeople.AnyAsync(
                row => row.SourceSystem == input.SourceSystem
                    && (row.OutsideId == outsideId || row.MembershipId == input.MembershipId), token))
            {
                throw new RejectedException(RejectionKind.Conflict, "integration.person_matched");
            }

            var person = new OutsidePerson
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                SourceSystem = input.SourceSystem,
                OutsideId = outsideId,
                MembershipId = input.MembershipId,
                CreatedBy = active.UserId,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(person);
            events.Audit(
                "outside_person.matched", OutsidePerson.Subject, person.Id, active.UserId,
                new { person.SourceSystem, person.MembershipId });
            idempotency.Complete(key, $"{collection}/{person.Id}");
            await context.SaveChangesAsync(token);
            return (await DescribeAsync([person], token))[0];
        }, cancellationToken);
    }

    /// <summary>
    /// Takes the match away with everything that came through it, so that it does not count for the plan any more. After a new
    /// match the outside system can send the same entries again.
    /// </summary>
    public Task RemoveAsync(ActiveSession active, Guid id, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return access.ExecuteAsync(active, Permission.ManageIntegrations, async token =>
        {
            await access.LockAsync(active, Permission.ManageIntegrations, token);
            var person = await context.OutsidePeople.SingleOrDefaultAsync(row => row.Id == id, token)
                ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
            await rules.HoldPersonAsync(person.MembershipId, token);
            await context.DeleteEntriesAsync(person, token);
            await context.OutsideAvailabilities.Where(row => row.OutsidePersonId == id).ExecuteDeleteAsync(token);
            await context.OutsideCertificates.Where(row => row.OutsidePersonId == id).ExecuteDeleteAsync(token);
            context.Remove(person);
            events.Audit(
                "outside_person.removed", OutsidePerson.Subject, id, active.UserId,
                new { person.SourceSystem, person.MembershipId });
            await context.SaveChangesAsync(token);
            return true;
        }, cancellationToken);
    }

    private async Task<IReadOnlyList<OutsidePersonItem>> DescribeAsync(
        List<OutsidePerson> rows, CancellationToken cancellationToken)
    {
        var names = (await people.ReadAsync([.. rows.Select(row => row.MembershipId).Distinct()], cancellationToken))
            .ToDictionary(row => row.Id, row => row.Name);
        return [.. rows.Select(row => new OutsidePersonItem(
            row.Id, row.SourceSystem, row.OutsideId, row.MembershipId, names[row.MembershipId], row.CreatedAt))];
    }
}
