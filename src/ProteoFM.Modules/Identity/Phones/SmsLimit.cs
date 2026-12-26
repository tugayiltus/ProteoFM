using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Sms;

namespace ProteoFM.Modules.Identity.Phones;

/// <summary>
/// Limits the text messages to one number and those of one organization, whatever they are for. A code leaves a row,
/// an invitation leaves an audit row for each message.
/// </summary>
public sealed class SmsLimit(ProteoDbContext context, IOptions<SmsOptions> options, TimeProvider clock)
{
    internal const string CodeRequested = "phone.code_requested";
    internal const string InvitationRequested = "invitation.sms_requested";
    internal const int MostPerNumber = 5;

    /// <summary>The time in which messages count.</summary>
    internal static readonly TimeSpan Window = TimeSpan.FromDays(1);

    /// <summary>The shortest time between two messages to one number.</summary>
    internal static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    internal bool IsOn => options.Value.IsOn;

    /// <summary>The caller holds the lock of the organization, which keeps two requests apart.</summary>
    internal async Task<bool> HasRoomAsync(string phone, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var start = now - Window;
        var messages = context.AuditEvents.Where(row => row.OccurredAt > start);
        if (await messages.CountAsync(
            row => row.Action == CodeRequested || row.Action == InvitationRequested, cancellationToken)
            >= options.Value.MostMessagesPerDay)
        {
            return false;
        }

        List<DateTimeOffset> sent =
        [
            .. await context.PhoneCodes.Where(row => row.Phone == phone && row.CreatedAt > start)
                .Select(row => row.CreatedAt).ToListAsync(cancellationToken),
            .. await messages.Where(row => row.Action == InvitationRequested
                    && context.Invitations.Any(item => item.Id == row.SubjectId && item.Phone == phone))
                .Select(row => row.OccurredAt).ToListAsync(cancellationToken),
        ];
        return sent.Count < MostPerNumber && sent.TrueForAll(time => time <= now - Interval);
    }
}
