using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Mail;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Onboarding;

/// <summary>
/// Sends the messages that confirm an address, and removes what has expired. A registration belongs to no organization,
/// so it cannot use the outbox. Several workers can run this at once.
/// </summary>
public sealed partial class RegistrationMailSweep(
    IServiceScopeFactory scopes, SmtpMailSender sender, IOptions<MailOptions> options,
    IOptions<OutboundOptions> outbound, TimeProvider clock,
    ILogger<RegistrationMailSweep> logger)
{
    private const int BatchSize = 100;
    private const int MostDoublings = 6;
    private static readonly TimeSpan FirstDelay = TimeSpan.FromMinutes(1);

    /// <returns>The number of messages that this run has sent.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var count = 0;
        foreach (var id in await FindAsync(cancellationToken))
        {
            try
            {
                count += await SendAsync(id, cancellationToken) ? 1 : 0;
            }
            catch (Exception error) when (!cancellationToken.IsCancellationRequested)
            {
                // The message of the error can hold the address.
                LogFailure(logger, id, error.GetType().Name, error.StackTrace);
                await PostponeAsync(id, cancellationToken);
            }
        }

        return count;
    }

    private async Task<List<Guid>> FindAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        await context.Registrations.Where(row => row.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
        if (outbound.Value.Paused)
        {
            return [];
        }

        return await context.Registrations.Where(row => row.NextMailAt <= now)
            .OrderBy(row => row.NextMailAt).ThenBy(row => row.Id).Take(BatchSize)
            .Select(row => row.Id).ToListAsync(cancellationToken);
    }

    /// <returns>False when another worker was faster or the registration is gone.</returns>
    private async Task<bool> SendAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var now = clock.GetUtcNow();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var rows = await context.Registrations.FromSql(
            $"SELECT * FROM identity.registrations WHERE id = {id} AND next_mail_at <= {now} FOR UPDATE SKIP LOCKED")
            .ToListAsync(cancellationToken);
        if (rows is not [var registration])
        {
            return false;
        }

        // The code exists here and in the message only. A failure forgets it, and the next attempt creates another one.
        var code = LinkCode.Create();
        registration.CodeHash = LinkCode.Hash(code);
        registration.NextMailAt = null;
        await context.SaveChangesAsync(cancellationToken);
        await sender.SendAsync(
            registration.Id, registration.Email,
            AccountMailTexts.In(registration.Locale).Registration
                .Fill(string.Empty, options.Value.CreateLink("/register/confirm", $"code={code}")),
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task PostponeAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProteoDbContext>();
        var registration = await context.Registrations.SingleOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (registration is null)
        {
            return;
        }

        registration.NextMailAt = clock.GetUtcNow() + FirstDelay * (1 << Math.Min(registration.MailAttempts, MostDoublings));
        registration.MailAttempts++;
        await context.SaveChangesAsync(cancellationToken);
    }

    [LoggerMessage(LogLevel.Error, "The message of registration {Id} could not be sent: {Error}\n{StackTrace}")]
    private static partial void LogFailure(ILogger logger, Guid id, string error, string? stackTrace);
}
