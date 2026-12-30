using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.FieldRules;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.LocationSharing;

/// <param name="PolicyNumber">The decision that the person has read and agrees to.</param>
public sealed record SharingStart([property: JsonRequired] Guid ShiftId, [property: JsonRequired] int PolicyNumber);

/// <param name="PolicyNumber">The decision that the person has read and agrees to.</param>
public sealed record SharingConsent([property: JsonRequired] int PolicyNumber);

/// <summary>A shift of the person that runs now.</summary>
public sealed record SharingShift(
    Guid ShiftId, string ShiftName, Guid FacilityId, string FacilityName, DateTimeOffset StartsAt,
    DateTimeOffset EndsAt);

/// <param name="EndsAt">When it ends by itself at the latest.</param>
/// <param name="NeedsConsent">The organization has decided anew. No position is taken until the person agrees.</param>
/// <param name="IsThisDevice">Whether this sign-in shares. No other one can send positions.</param>
public sealed record OwnSharing(
    Guid Id, string ShiftName, string FacilityName, DateTimeOffset StartedAt, DateTimeOffset EndsAt, bool IsPaused,
    bool NeedsConsent, bool IsThisDevice, DateTimeOffset? LastPointAt);

/// <param name="Session">Empty while the person shares nothing.</param>
/// <param name="Shifts">The running shifts in which the person can start.</param>
public sealed record SharingState(SharingPolicyItem Policy, OwnSharing? Session, IReadOnlyList<SharingShift> Shifts);

/// <param name="IsStored">
/// False when another position is closer than the sampling, or when this one is older than the organization keeps them.
/// Then it is forgotten.
/// </param>
public sealed record SharingReceipt(bool IsStored);

/// <summary>Lets a person share positions during the own shift. Only the person starts it, and can end it at any time.</summary>
public sealed class SharingService(
    ProteoDbContext context, OrganizationAccess access, SharingFactReader facts, SharingShiftReader shifts,
    EventRecorder events, TimeProvider clock)
{
    private const string Subject = "sharing_session";

    /// <summary>How long the organization and the person can see that positions were shared, and who looked.</summary>
    internal static readonly TimeSpan SessionLifetime = TimeSpan.FromDays(90);

    public Task<SharingState> ReadAsync(ActiveSession active, CancellationToken cancellationToken) =>
        ExecuteAsync(active, (memberId, token) => ReadStateAsync(active, memberId, token), cancellationToken);

    public Task<SharingState> StartAsync(
        ActiveSession active, SharingStart start, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(start);
        return ExecuteAsync(active, async (memberId, token) =>
        {
            await context.ShareTenantAsync(active.TenantId, token);
            await RequireCurrentAsync(start.PolicyNumber, token);
            var now = clock.GetUtcNow();
            if (await HoldAsync(memberId, token) is { } open)
            {
                if (!(await facts.FindEndsAsync([open], now, token)).TryGetValue(open.Id, out var end))
                {
                    throw new RejectedException(RejectionKind.Conflict, "sharing.already_sharing");
                }

                // The worker has not come by yet. The person has only one open session at a time.
                End(open, end);
                await context.SaveChangesAsync(token);
            }

            var shift = (await shifts.ReadRunningAsync(memberId, now, token)).SingleOrDefault(row => row.Item.ShiftId == start.ShiftId)
                ?? throw new RejectedException(RejectionKind.Conflict, "sharing.not_on_shift");
            var session = new SharingSession
            {
                Id = Guid.CreateVersion7(),
                TenantId = active.TenantId,
                MembershipId = memberId,
                FacilityId = shift.Item.FacilityId,
                ShiftId = shift.Item.ShiftId,
                ShiftOn = shift.On,
                EndsAt = shift.Item.EndsAt,
                SignInId = active.Id,
                PolicyNumber = start.PolicyNumber,
                ConsentedAt = now,
                StartedAt = now,
                ActiveSince = now,
            };
            context.Add(session);
            AuditConsent(active, session);
            await context.SaveOrRejectAsync("sharing.already_sharing", token);
            return await ReadStateAsync(active, memberId, token);
        }, cancellationToken);
    }

    /// <summary>Begins a break. Nothing is taken in it.</summary>
    public Task<SharingState> PauseAsync(ActiveSession active, CancellationToken cancellationToken) =>
        ChangeAsync(active, (session, now) => session.PausedAt ??= now, cancellationToken);

    /// <summary>Ends a break. A position that the device measured in it stays refused.</summary>
    public Task<SharingState> ResumeAsync(ActiveSession active, CancellationToken cancellationToken) =>
        ChangeAsync(active, (session, now) =>
        {
            if (session.PausedAt is not null)
            {
                session.PausedAt = null;
                session.ActiveSince = now;
            }
        }, cancellationToken);

    /// <summary>Agrees to a new decision of the organization, without a new start.</summary>
    public Task<SharingState> ConsentAsync(
        ActiveSession active, SharingConsent consent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(consent);
        return ExecuteAsync(active, async (memberId, token) =>
        {
            await context.ShareTenantAsync(active.TenantId, token);
            await RequireCurrentAsync(consent.PolicyNumber, token);
            var now = clock.GetUtcNow();
            var session = await RequireOpenAsync(memberId, now, token);
            if (session.PolicyNumber != consent.PolicyNumber)
            {
                session.PolicyNumber = consent.PolicyNumber;
                session.ConsentedAt = now;
                session.ActiveSince = now;
                AuditConsent(active, session);
                await context.SaveChangesAsync(token);
            }

            return await ReadStateAsync(active, memberId, token);
        }, cancellationToken);
    }

    /// <summary>Works from every device of the person, and also when there is nothing to stop.</summary>
    public Task<SharingState> StopAsync(ActiveSession active, CancellationToken cancellationToken) =>
        ExecuteAsync(active, async (memberId, token) =>
        {
            if (await HoldAsync(memberId, token) is { } session)
            {
                var now = clock.GetUtcNow();
                var ends = await facts.FindEndsAsync([session], now, token);
                End(session, ends.GetValueOrDefault(session.Id) ?? new SharingEnd(now, SharingEndReason.Stopped));
                await context.SaveChangesAsync(token);
            }

            return await ReadStateAsync(active, memberId, token);
        }, cancellationToken);

    /// <summary>Keeps one position when everything allows it at this moment. The device cannot decide that.</summary>
    public Task<SharingReceipt> KeepAsync(ActiveSession active, Position position, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(position);
        RejectedException.ThrowIfAny(PlaceChecker.ErrorsOf(position));
        return ExecuteAsync(active, async (memberId, token) =>
        {
            // Whoever ends the collection or a membership holds this alone, so no position comes after that.
            await context.ShareTenantAsync(active.TenantId, token);
            var now = clock.GetUtcNow();
            var session = await RequireOpenAsync(memberId, now, token);
            var policy = await context.ReadSharingPolicyAsync(token);
            Require(session, active, policy, position.MeasuredAt, now);
            var measuredAt = position.MeasuredAt.ToUniversalTime();
            var terms = policy.Terms!;
            var keepUntil = measuredAt.AddHours(terms.RetentionHours);
            var before = measuredAt.AddSeconds(-terms.SamplingSeconds);
            var after = measuredAt.AddSeconds(terms.SamplingSeconds);
            if (keepUntil <= now || await context.SharingPoints.AnyAsync(
                row => row.SessionId == session.Id && row.MeasuredAt >= session.ActiveSince
                    && row.MeasuredAt > before && row.MeasuredAt < after, token))
            {
                return new SharingReceipt(IsStored: false);
            }

            context.Add(new SharingPoint
            {
                TenantId = active.TenantId,
                SessionId = session.Id,
                MeasuredAt = measuredAt,
                Latitude = position.Latitude,
                Longitude = position.Longitude,
                AccuracyMeters = position.AccuracyMeters,
                ReceivedAt = now,
                KeepUntil = keepUntil,
            });
            await context.SaveChangesAsync(token);
            return new SharingReceipt(IsStored: true);
        }, cancellationToken);
    }

    internal static void End(SharingSession session, SharingEnd end)
    {
        session.EndedAt = end.At;
        session.EndReason = end.Reason;
        session.KeepUntil = end.At + SessionLifetime;
    }

    private static void Require(
        SharingSession session, ActiveSession active, SharingPolicyItem policy, DateTimeOffset measuredAt,
        DateTimeOffset now)
    {
        var code = session switch
        {
            _ when session.SignInId != active.Id => "sharing.not_sharing",
            { PausedAt: not null } => "sharing.paused",
            _ when session.PolicyNumber != policy.Number || policy.Terms is null => "sharing.consent_needed",
            _ when measuredAt > now + SharingRules.ClockDifference => "sharing.position_time",
            _ when measuredAt < session.ActiveSince || measuredAt >= session.EndsAt => "sharing.outside_session",
            _ => null,
        };
        if (code is not null)
        {
            throw new RejectedException(RejectionKind.Conflict, code);
        }
    }

    private Task<T> ExecuteAsync<T>(
        ActiveSession active, Func<Guid, CancellationToken, Task<T>> work, CancellationToken cancellationToken) =>
        access.ExecuteForMemberAsync(active, async (_, token) => await work(
            await context.Memberships.Where(member => member.UserId == active.UserId && member.IsActive)
                .Select(member => (Guid?)member.Id).SingleOrDefaultAsync(token)
                ?? throw new RejectedException(RejectionKind.Forbidden, "auth.forbidden"), token), cancellationToken);

    private Task<SharingState> ChangeAsync(
        ActiveSession active, Action<SharingSession, DateTimeOffset> change, CancellationToken cancellationToken) =>
        ExecuteAsync(active, async (memberId, token) =>
        {
            var now = clock.GetUtcNow();
            change(await RequireOpenAsync(memberId, now, token), now);
            await context.SaveChangesAsync(token);
            return await ReadStateAsync(active, memberId, token);
        }, cancellationToken);

    /// <summary>The session of the person that nobody has ended, held until the transaction ends.</summary>
    private Task<SharingSession?> HoldAsync(Guid memberId, CancellationToken cancellationToken) =>
        context.SharingSessions.FromSql(
            $"SELECT * FROM org.sharing_sessions WHERE membership_id = {memberId} AND ended_at IS NULL FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

    private async Task<SharingSession> RequireOpenAsync(
        Guid memberId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await HoldAsync(memberId, cancellationToken) is { } session
            && (await facts.FindEndsAsync([session], now, cancellationToken)).Count == 0
                ? session
                : throw new RejectedException(RejectionKind.Conflict, "sharing.not_sharing");

    private async Task RequireCurrentAsync(int number, CancellationToken cancellationToken)
    {
        var policy = await context.ReadSharingPolicyAsync(cancellationToken);
        if (policy.Terms is null)
        {
            throw new RejectedException(RejectionKind.Conflict, "sharing.no_policy");
        }

        if (policy.Number != number)
        {
            throw new RejectedException(RejectionKind.Conflict, "sharing.policy_changed");
        }
    }

    private void AuditConsent(ActiveSession active, SharingSession session) => events.Audit(
        "sharing_session.consented", Subject, session.Id, active.UserId, new { session.PolicyNumber });

    private async Task<SharingState> ReadStateAsync(
        ActiveSession active, Guid memberId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var policy = await context.ReadSharingPolicyAsync(cancellationToken);
        var session = await context.SharingSessions.AsNoTracking()
            .SingleOrDefaultAsync(row => row.MembershipId == memberId && row.EndedAt == null, cancellationToken);
        if (session is not null && (await facts.FindEndsAsync([session], now, cancellationToken)).Count > 0)
        {
            session = null;
        }

        var running = policy.Terms is null ? [] : await shifts.ReadRunningAsync(memberId, now, cancellationToken);
        return new SharingState(
            policy, session is null ? null : await DescribeAsync(active, session, policy.Number, cancellationToken),
            [.. running.Select(row => row.Item)]);
    }

    private async Task<OwnSharing> DescribeAsync(
        ActiveSession active, SharingSession session, int policyNumber, CancellationToken cancellationToken)
    {
        var names = await context.Shifts.Where(row => row.Id == session.ShiftId)
            .Select(row => new
            {
                Shift = row.Name,
                Site = context.Facilities.Where(site => site.Id == row.FacilityId).Select(site => site.Name).Single(),
            }).SingleAsync(cancellationToken);
        var last = await context.SharingPoints.Where(row => row.SessionId == session.Id)
            .MaxAsync(row => (DateTimeOffset?)row.MeasuredAt, cancellationToken);
        return new OwnSharing(
            session.Id, names.Shift, names.Site, session.StartedAt, session.EndsAt, session.PausedAt is not null,
            session.PolicyNumber != policyNumber, session.SignInId == active.Id, last);
    }
}
