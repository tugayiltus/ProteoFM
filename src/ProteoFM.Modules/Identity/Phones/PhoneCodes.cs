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

    /// <summary>The number, the link or the organization has used up its messages. A guest does not learn it.</summary>
    Exhausted,
}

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

    /// <summary>Adds a request. The caller saves.</summary>
    /// <param name="tenantId">The organization that the message names.</param>
    /// <param name="subjectId">The person or the proven address.</param>
    /// <param name="linkId">The link of a guest, or null.</param>
    /// <param name="phone">The number in its stored form.</param>
    /// <param name="language">The language of the message, or null.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    internal async Task<PhoneCodeResult> RequestAsync(
        Guid tenantId, Guid subjectId, Guid? linkId, string phone, string? language,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var start = now - SmsLimit.Window;
        await context.PhoneCodes.Where(row => row.CreatedAt <= start).ExecuteDeleteAsync(cancellationToken);
        var own = await context.PhoneCodes.Where(row => row.SubjectId == subjectId).Select(row => row.CreatedAt)
            .ToListAsync(cancellationToken);
        if (own.Exists(time => time > now - SmsLimit.Interval))
        {
            return PhoneCodeResult.TooSoon;
        }

        if (own.Count >= MostPerSubject)
        {
            return PhoneCodeResult.TooOften;
        }

        if ((linkId is not null && await context.PhoneCodes.CountAsync(
                row => row.JoinLinkId == linkId, cancellationToken) >= MostPerLink)
            || !await limit.HasRoomAsync(phone, cancellationToken)
            || !await earlyMail.HasRoomAsync(1, cancellationToken))
        {
            return PhoneCodeResult.Exhausted;
        }

        var code = new PhoneCode
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            SubjectId = subjectId,
            JoinLinkId = linkId,
            Phone = phone,
            CreatedAt = now,
            ExpiresAt = now + PhoneCode.Lifetime,
        };
        context.Add(code);

        // The number is personal data, so the audit row names the request only.
        events.Audit(SmsLimit.CodeRequested, "phone_code", code.Id, linkId is null ? subjectId : null);
        events.Publish(RequestedEvent, $"{code.Id}", new PhoneCodeEvent(code.Id, language));
        return PhoneCodeResult.Requested;
    }

    /// <summary>
    /// Checks a code and uses it up. Only the newest request counts, so an older code stops with the next one. The
    /// caller saves in both cases, because a wrong code has to count.
    /// </summary>
    internal async Task<bool> ConfirmAsync(
        Guid subjectId, string phone, string? code, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var row = await context.PhoneCodes.Where(item => item.SubjectId == subjectId)
            .OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (row is null || row.Phone != phone || row.UsedAt is not null || row.ExpiresAt <= now
            || row.Tries >= PhoneCode.MostTries)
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

    /// <summary>Forgets the numbers that a person or a guest has entered here.</summary>
    internal Task<int> ForgetAsync(
        Guid subjectId, IReadOnlyCollection<string> phones, CancellationToken cancellationToken) =>
        context.PhoneCodes.Where(row => row.SubjectId == subjectId || phones.Contains(row.Phone))
            .ExecuteDeleteAsync(cancellationToken);
}
