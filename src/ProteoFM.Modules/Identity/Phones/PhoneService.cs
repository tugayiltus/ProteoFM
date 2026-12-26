using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.Phones;

/// <param name="IsAvailable">Whether this installation can send a code.</param>
/// <param name="Number">The own number, or null.</param>
/// <param name="IsConfirmed">Whether the person has entered the code that went to this number.</param>
public sealed record PhoneState(bool IsAvailable, string? Number, bool IsConfirmed);

/// <param name="Phone">The number with its country, in any usual spelling.</param>
public sealed record PhoneChange(string Phone);

/// <param name="Code">The code from the text message.</param>
public sealed record PhoneConfirmation(string Code);

/// <summary>Lets people keep one phone number in their own profile and confirm it with a code.</summary>
public sealed class PhoneService(
    ProteoDbContext context, ITenantSession session, PhoneCodes codes, SmsLimit limit, EventRecorder events)
{
    private const string Subject = "user";

    public Task<PhoneState> ReadAsync(ActiveSession active, CancellationToken cancellationToken) =>
        ExecuteAsync(active, async token =>
        {
            var user = await context.Users.AsNoTracking().SingleAsync(row => row.Id == active.UserId, token);
            return Describe(user);
        }, cancellationToken);

    /// <summary>
    /// Stores the number without a confirmation and sends a code to it. The same number again sends the next code, and
    /// changes nothing when it is confirmed.
    /// </summary>
    public Task<PhoneState> ChangeAsync(ActiveSession active, PhoneChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        codes.RequireOn();
        var phone = PhoneNumbers.Read("phone", change.Phone);
        return ExecuteAsync(active, async token =>
        {
            var user = await LockAsync(active, token);
            if (user.PhoneNumber == phone && user.PhoneNumberConfirmed)
            {
                return Describe(user);
            }

            switch (await codes.RequestAsync(active.TenantId, new(user.Id), phone, user.Locale, token))
            {
                case PhoneCodeResult.TooSoon:
                    throw PhoneCodes.TooSoon();
                case PhoneCodeResult.TooOften or PhoneCodeResult.Exhausted:
                    throw PhoneCodes.Limited();
                default:
                    // A number that gets no more messages answers like any other, because the difference tells about others.
                    break;
            }

            if (user.PhoneNumber != phone)
            {
                user.PhoneNumber = phone;
                user.PhoneNumberConfirmed = false;
                events.Audit("phone.changed", Subject, user.Id, user.Id);
            }

            await context.SaveChangesAsync(token);
            return Describe(user);
        }, cancellationToken);
    }

    public async Task<PhoneState> ConfirmAsync(
        ActiveSession active, PhoneConfirmation confirmation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(confirmation);
        var confirmed = await ExecuteAsync(active, async token =>
        {
            var user = await LockAsync(active, token);
            var isRight = user.PhoneNumber is { } phone
                && await codes.ConfirmAsync(new(user.Id), phone, confirmation.Code, token);
            if (isRight)
            {
                user.PhoneNumberConfirmed = true;
                events.Audit("phone.confirmed", Subject, user.Id, user.Id);
            }

            // Also after a wrong code, which counts as a try. For that reason the refusal comes after the commit.
            await context.SaveChangesAsync(token);
            return isRight ? Describe(user) : null;
        }, cancellationToken);
        return confirmed ?? throw PhoneCodes.Invalid();
    }

    public Task<PhoneState> RemoveAsync(ActiveSession active, CancellationToken cancellationToken) =>
        ExecuteAsync(active, async token =>
        {
            var user = await LockAsync(active, token);
            if (user.PhoneNumber is not null)
            {
                user.PhoneNumber = null;
                user.PhoneNumberConfirmed = false;
                events.Audit("phone.removed", Subject, user.Id, user.Id);
                await context.SaveChangesAsync(token);
            }

            return Describe(user);
        }, cancellationToken);

    private Task<T> ExecuteAsync<T>(
        ActiveSession active, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(active);
        return session.ExecuteAsync(new TenantScope(active.TenantId, active.UserId), work, cancellationToken);
    }

    /// <summary>The organization comes before the account, as everywhere.</summary>
    private async Task<User> LockAsync(ActiveSession active, CancellationToken cancellationToken)
    {
        await context.LockTenantAsync(active.TenantId, cancellationToken);
        await ProfileService.RequireOwnProfileAsync(context, active, cancellationToken);
        return await context.LockUserAsync(active.UserId, cancellationToken);
    }

    private PhoneState Describe(User user) => new(limit.IsOn, user.PhoneNumber, user.PhoneNumberConfirmed);
}
