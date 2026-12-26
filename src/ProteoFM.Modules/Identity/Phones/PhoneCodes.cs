using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Onboarding;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.Phones;

/// <summary>Asks the worker to write the message. The event holds neither the number nor the code.</summary>
/// <param name="CodeId">The request.</param>
/// <param name="Language">The language of the message. Null means that of the organization.</param>
public sealed record PhoneCodeEvent(Guid CodeId, string? Language = null);

internal enum PhoneCodeResult
{
    Requested,

    /// <summary>The same person or guest asked a moment ago.</summary>
    TooSoon,

    /// <summary>The same person or guest asked too often.</summary>
    TooOften,

    /// <summary>The link or the organization has used up its messages. A guest does not learn it.</summary>
    Exhausted,

    /// <summary>The number has used up its messages. Nobody learns it, because it tells what others did.</summary>
    NumberExhausted,
}

/// <summary>Who asks for a code: a person in the own profile, or a guest with a proven address.</summary>
/// <param name="Id">The person, or the value that stands for the address.</param>
/// <param name="ProofId">The proof of the guest, or null.</param>
/// <param name="LinkId">The link of the guest, or null.</param>
internal sealed record PhoneSubject(Guid Id, Guid? ProofId = null, Guid? LinkId = null);

/// <summary>
/// Requests and checks codes, inside the work of the caller. The caller holds the lock of the organization, so two
/// requests for one number, or two uses of one code, come one after the other.
/// </summary>
public sealed class PhoneCodes(
    ProteoDbContext context, EventRecorder events, SmsLimit limit, EarlyMailLimit earlyMail, PhoneCodeSecrets secrets,
    TimeProvider clock)
{
    public const string RequestedEvent = "phone.code_requested";
    private const int MostPerSubject = 5;
    private const int MostPerLink = 100;

    internal static RejectedException Unavailable() => new(RejectionKind.Conflict, "phone.unavailable");

    internal static RejectedException Invalid() => new(RejectionKind.Invalid, "phone.code_invalid");

    internal static RejectedException TooSoon() => new(RejectionKind.Conflict, "phone.too_soon");

    internal static RejectedException Limited() => new(RejectionKind.Conflict, "phone.limit");

    internal void RequireOn()
    {
        if (!limit.IsOn)
        {
            throw Unavailable();
        }
    }

    /// <summary>
    /// Adds a request. The caller saves, also when a limit of others is used up: the held attempt counts for the
    /// subject like a message, so the next answer does not give the limit away.
    /// </summary>
    /// <param name="tenantId">The organization that the message names.</param>
    /// <param name="subject">The person or the guest.</param>
    /// <param name="phone">The number in its stored form.</param>
    /// <param name="language">The language of the message, or null.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    internal async Task<PhoneCodeResult> RequestAsync(
        Guid tenantId, PhoneSubject subject, string phone, string? language, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var start = now - SmsLimit.Window;
        await context.PhoneCodes.Where(row => row.CreatedAt <= start).ExecuteDeleteAsync(cancellationToken);
        var own = await context.PhoneCodes.Where(row => row.SubjectId == subject.Id).Select(row => row.CreatedAt)
            .ToListAsync(cancellationToken);
        if (own.Exists(time => time > now - SmsLimit.Interval))
        {
            return PhoneCodeResult.TooSoon;
        }

        if (own.Count >= MostPerSubject)
        {
            return PhoneCodeResult.TooOften;
        }

        var result = await FindRoomAsync(subject.LinkId, phone, cancellationToken);
        var isSent = result == PhoneCodeResult.Requested;
        var code = new PhoneCode
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            SubjectId = subject.Id,
            ProofId = subject.ProofId,
            JoinLinkId = isSent ? subject.LinkId : null,
            Phone = isSent ? phone : null,
            CreatedAt = now,
            ExpiresAt = now + PhoneCode.Lifetime,
        };
        context.Add(code);
        if (isSent)
        {
            // The number is personal data, so the audit row names the request only.
            events.Audit(SmsLimit.CodeRequested, "phone_code", code.Id, subject.ProofId is null ? subject.Id : null);
            events.Publish(RequestedEvent, $"{code.Id}", new PhoneCodeEvent(code.Id, language));
        }

        return result;
    }

    /// <summary>
    /// Checks a code and uses it up. Only the newest request counts, so an older code stops with the next one, and a
    /// guest needs the proof of that request. The caller saves in both cases, because a wrong code has to count.
    /// </summary>
    internal async Task<bool> ConfirmAsync(
        PhoneSubject subject, string phone, string? code, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var row = await context.PhoneCodes.Where(item => item.SubjectId == subject.Id)
            .OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null || row.ProofId != subject.ProofId || row.Phone != phone || row.UsedAt is not null
            || row.ExpiresAt <= now || row.Tries >= PhoneCode.MostTries)
        {
            return false;
        }

        row.Tries++;
        if (!secrets.Matches(row, code))
        {
            return false;
        }

        row.UsedAt = now;
        row.CodeHash = null;
        row.CodeKey = null;
        return true;
    }

    /// <summary>
    /// Forgets the numbers that a person or a guest has entered here. The rows stay without them until the day is over,
    /// so the limits of the person, the link and the organization go on.
    /// </summary>
    internal Task<int> ForgetAsync(
        Guid subjectId, IReadOnlyCollection<string> phones, CancellationToken cancellationToken) =>
        context.PhoneCodes.Where(row => row.SubjectId == subjectId || phones.Contains(row.Phone!))
            .ExecuteUpdateAsync(
                row => row.SetProperty(item => item.Phone, (string?)null)
                    .SetProperty(item => item.CodeHash, (byte[]?)null)
                    .SetProperty(item => item.CodeKey, (byte[]?)null),
                cancellationToken);

    private async Task<PhoneCodeResult> FindRoomAsync(
        Guid? linkId, string phone, CancellationToken cancellationToken)
    {
        if ((linkId is not null && await context.PhoneCodes.CountAsync(
                row => row.JoinLinkId == linkId, cancellationToken) >= MostPerLink)
            || !await limit.HasRoomAsync(cancellationToken)
            || !await earlyMail.HasRoomAsync(1, cancellationToken))
        {
            return PhoneCodeResult.Exhausted;
        }

        return await limit.HasRoomForNumberAsync(phone, cancellationToken)
            ? PhoneCodeResult.Requested
            : PhoneCodeResult.NumberExhausted;
    }
}
