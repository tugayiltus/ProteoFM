using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.PersonalData;

/// <param name="Kind">Whether the data should be corrected or deleted.</param>
/// <param name="Details">What is wrong, or anything the organization should know. A correction needs it.</param>
public sealed record NewPersonalDataRequest(PersonalDataRequestKind? Kind, string? Details);

/// <summary>A request as its own person sees it.</summary>
/// <param name="IsOwnOrganization">Whether it was sent to the organization of the session.</param>
/// <param name="Fields">What an approved deletion cleared, and what is left and why.</param>
public sealed record OwnPersonalDataRequest(
    Guid Id, PersonalDataRequestKind Kind, string? Details, string OrganizationName, bool IsOwnOrganization,
    PersonalDataRequestStatus Status, DateTimeOffset CreatedAt, DateTimeOffset? DecidedAt, string? Reason,
    DateTimeOffset? ClearedAt, IReadOnlyList<PersonalDataFieldItem> Fields);

/// <summary>A request as the organization sees it.</summary>
/// <param name="DisplayName">The person. A neutral name once the personal data is cleared.</param>
/// <param name="IsMember">Whether the person still belongs to the organization.</param>
/// <param name="IsOwn">Whether the reader is the person. Somebody else has to decide then.</param>
/// <param name="Confirmation">How the person proved who they are.</param>
public sealed record PersonalDataRequestItem(
    Guid Id, PersonalDataRequestKind Kind, string? Details, string DisplayName, string? Email, bool IsMember,
    bool IsOwn, IdentityConfirmation Confirmation, PersonalDataRequestStatus Status, DateTimeOffset CreatedAt,
    DateTimeOffset? DecidedAt, string? DecidedByName, string? Reason, DateTimeOffset? ClearedAt,
    IReadOnlyList<PersonalDataFieldItem> Fields, int Version);

/// <param name="Reason">What the person gets to read. Never empty.</param>
/// <param name="Version">The version that the decision is based on.</param>
public sealed record PersonalDataDecision(string? Reason, int Version);

/// <summary>Takes requests about the own data, shows them, and lets an organization decide its own ones.</summary>
public sealed class PersonalDataRequestService(
    ProteoDbContext context, ITenantSession session, OrganizationAccess access, IdentityProof proof,
    PersonalDataClearing clearing, IdempotencyGuard idempotency, EventRecorder events, TimeProvider clock)
{
    public const string DecidedEvent = "personal_data.decided";
    internal const string Subject = "personal_data_request";

    /// <summary>Stores a request to the organization of the session. No data changes.</summary>
    public async Task<OwnPersonalDataRequest> CreateAsync(
        ActiveSession active, NewPersonalDataRequest input, Credentials? credentials, WriteKey? key,
        string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(input);
        Validate(input);
        var confirmation = await proof.RequireAsync(active, credentials, cancellationToken);
        return await session.ExecuteAsync(new TenantScope(active.TenantId, active.UserId), async token =>
        {
            await idempotency.EnterAsync(key, token);
            await context.LockTenantAsync(active.TenantId, token);
            if (!await context.Memberships.AnyAsync(row => row.UserId == active.UserId && row.IsActive, token))
            {
                throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden");
            }

            var request = new PersonalDataRequest
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                UserId = active.UserId,
                Kind = input.Kind!.Value,
                Details = string.IsNullOrWhiteSpace(input.Details) ? null : input.Details.Trim(),
                OrganizationName = await context.Tenants.Where(row => row.Id == active.TenantId)
                    .Select(row => row.Name).SingleAsync(token),
                Confirmation = confirmation,
                CreatedAt = clock.GetUtcNow(),
            };
            context.Add(request);
            events.Audit(
                "personal_data.requested", Subject, request.Id, active.UserId,
                new { request.Kind, request.Confirmation });
            idempotency.Complete(key, collection);
            await context.SaveOrRejectAsync("personal_data.already_requested", token);
            return DescribeOwn(request, active);
        }, cancellationToken);
    }

    /// <summary>
    /// Lists the own requests, also those to an organization that the person has left. The identity provider of one
    /// organization vouches for nothing elsewhere, so such a session sees the requests of its own organization only.
    /// </summary>
    public Task<Page<OwnPersonalDataRequest>> ListOwnAsync(
        ActiveSession active, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return session.ExecuteAsync(new TenantScope(active.TenantId, active.UserId), async token =>
        {
            var rows = active.ProviderId is null
                ? context.PersonalDataRequests.IgnoreQueryFilters()
                : context.PersonalDataRequests;
            rows = rows.AsNoTracking().Where(row => row.UserId == active.UserId);
            var found = await rows.OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<OwnPersonalDataRequest>(
                [.. found.Select(row => DescribeOwn(row, active))], await rows.CountAsync(token));
        }, cancellationToken);
    }

    public Task<Page<PersonalDataRequestItem>> ListAsync(
        ActiveSession active, PersonalDataRequestStatus? status, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(page);
        return access.ExecuteAsync(active, Permission.ManagePersonalData, async token =>
        {
            var rows = context.PersonalDataRequests.AsNoTracking()
                .Where(row => status == null || row.Status == status);
            var found = await rows.OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id)
                .Skip(page.Offset).Take(page.Size).ToListAsync(token);
            return new Page<PersonalDataRequestItem>(
                await DescribeAsync(found, active, token), await rows.CountAsync(token));
        }, cancellationToken);
    }

    /// <summary>
    /// Approving a deletion clears the personal fields of this organization, now or as soon as the person has left.
    /// Approving a correction clears nothing: only the person can change the account.
    /// </summary>
    public Task<PersonalDataRequestItem> ApproveAsync(
        ActiveSession active, Guid id, PersonalDataDecision decision, WriteKey? key, string collection,
        CancellationToken cancellationToken) =>
        DecideAsync(active, id, decision, PersonalDataRequestStatus.Approved, key, collection, cancellationToken);

    public Task<PersonalDataRequestItem> RejectAsync(
        ActiveSession active, Guid id, PersonalDataDecision decision, WriteKey? key, string collection,
        CancellationToken cancellationToken) =>
        DecideAsync(active, id, decision, PersonalDataRequestStatus.Rejected, key, collection, cancellationToken);

    private static void Validate(NewPersonalDataRequest input)
    {
        var errors = new Dictionary<string, string[]>();
        if (input.Kind is null || !Enum.IsDefined(input.Kind.Value))
        {
            errors["kind"] = ["required"];
        }

        if (input.Kind == PersonalDataRequestKind.Correction)
        {
            errors.CheckText("details", input.Details, Lengths.Reason);
        }
        else
        {
            errors.CheckOptionalText("details", input.Details, Lengths.Reason);
        }

        RejectedException.ThrowIfAny(errors);
    }

    // Whoever reads the own requests has an account, so the account is not cleared.
    private static OwnPersonalDataRequest DescribeOwn(PersonalDataRequest row, ActiveSession active) => new(
        row.Id, row.Kind, row.Details, row.OrganizationName, row.TenantId == active.TenantId, row.Status,
        row.CreatedAt, row.DecidedAt, row.Reason, row.ClearedAt,
        PersonalDataFields.Describe(row, isAccountCleared: false));

    private Task<PersonalDataRequestItem> DecideAsync(
        ActiveSession active, Guid id, PersonalDataDecision decision, PersonalDataRequestStatus status, WriteKey? key,
        string collection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        ArgumentNullException.ThrowIfNull(decision);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("reason", decision.Reason, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return access.ExecuteAsync(active, Permission.ManagePersonalData, async token =>
        {
            await idempotency.EnterAsync(key, token);
            await access.LockAsync(active, Permission.ManagePersonalData, token);
            var request = await FindAsync(active, id, decision.Version, token);
            request.Status = status;
            request.Reason = decision.Reason!.Trim();
            request.DecidedAt = clock.GetUtcNow();
            request.DecidedBy = active.UserId;
            request.Version++;
            events.Audit(
                status == PersonalDataRequestStatus.Approved ? "personal_data.approved" : "personal_data.rejected",
                Subject, id, active.UserId, new { request.Kind });
            events.Publish(DecidedEvent, $"{id}", new AccountEvent(request.UserId));
            idempotency.Complete(key, $"{collection}/{id}");
            if (request is { Kind: PersonalDataRequestKind.Deletion, Status: PersonalDataRequestStatus.Approved })
            {
                var member = await context.Memberships.SingleAsync(row => row.UserId == request.UserId, token);
                await clearing.ClearIfDueAsync(member, active.UserId, token);
            }

            await context.SaveChangesAsync(token);
            return (await DescribeAsync([request], active, token))[0];
        }, cancellationToken);
    }

    private async Task<PersonalDataRequest> FindAsync(
        ActiveSession active, Guid id, int version, CancellationToken cancellationToken)
    {
        var request = await context.PersonalDataRequests.SingleOrDefaultAsync(row => row.Id == id, cancellationToken)
            ?? throw new RejectedException(RejectionKind.NotFound, "not_found");
        if (request.UserId == active.UserId)
        {
            throw new RejectedException(RejectionKind.Forbidden, "personal_data.own_request");
        }

        if (request.Version != version)
        {
            throw new RejectedException(RejectionKind.Conflict, "version.conflict");
        }

        return request.Status == PersonalDataRequestStatus.Open
            ? request
            : throw new RejectedException(RejectionKind.Conflict, "personal_data.closed");
    }

    private async Task<List<PersonalDataRequestItem>> DescribeAsync(
        List<PersonalDataRequest> rows, ActiveSession active, CancellationToken cancellationToken)
    {
        var ids = rows.SelectMany(row => new[] { row.UserId, row.DecidedBy ?? row.UserId }).Distinct().ToArray();
        var people = await context.MemberProfiles.AsNoTracking().Where(row => ids.Contains(row.UserId))
            .ToDictionaryAsync(row => row.UserId, cancellationToken);
        var members = (await context.Memberships.Where(row => row.IsActive && ids.Contains(row.UserId))
            .Select(row => row.UserId).ToListAsync(cancellationToken)).ToHashSet();
        return
        [
            .. from row in rows
               let person = people[row.UserId]
               select new PersonalDataRequestItem(
                   row.Id, row.Kind, row.Details, person.DisplayName, person.Email, members.Contains(row.UserId),
                   row.UserId == active.UserId, row.Confirmation, row.Status, row.CreatedAt, row.DecidedAt,
                   row.DecidedBy is { } decider ? people[decider].DisplayName : null, row.Reason, row.ClearedAt,
                   PersonalDataFields.Describe(row, person.IsAccountCleared), row.Version),
        ];
    }
}
