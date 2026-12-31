using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity.Federation;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Trials;

namespace ProteoFM.Modules.Assistance;

/// <summary>How far a server outside the installation came with one recording or one draft.</summary>
public enum AssistanceState
{
    /// <summary>The answer is awaited. The person can go on without it.</summary>
    Waiting,

    Done,

    /// <summary>The server gave no answer that can be used. What the person has stays.</summary>
    Failed,

    /// <summary>The organization uses no such server, so nothing was sent.</summary>
    Off,

    /// <summary>The server may not see this, because it is sensitive or nobody knows whether it is.</summary>
    Withheld,
}

/// <summary>Decides whether something may leave the installation. It is asked before each call and again after it.</summary>
public sealed class AssistanceGate(ProteoDbContext context, AssistanceSecrets secrets, TrialGate trial)
{
    /// <summary>After this many calls the person learns that it failed.</summary>
    internal const int MostCalls = 3;

    /// <summary>
    /// Off without the decision of the organization. The same holds after a trial, because nobody could turn it off any more.
    /// </summary>
    /// <param name="service">What the server would do.</param>
    /// <param name="isOpen">True when it is known that nothing sensitive is in it.</param>
    /// <param name="cancellationToken">Ends the work.</param>
    /// <returns><see cref="AssistanceState.Waiting"/> when it may be sent.</returns>
    internal async Task<AssistanceState> CheckAsync(
        AssistanceService service, bool isOpen, CancellationToken cancellationToken)
    {
        var settings = await context.AssistanceSettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (settings is null || AddressOf(settings, service) is null || !await trial.MayWriteAsync(cancellationToken))
        {
            return AssistanceState.Off;
        }

        return isOpen || settings.SendsSensitive ? AssistanceState.Waiting : AssistanceState.Withheld;
    }

    /// <summary>An unknown category is not open, because nobody can say what the words are about.</summary>
    internal Task<bool> IsOpenAsync(Guid? categoryId, CancellationToken cancellationToken) =>
        context.RequestCategories.AnyAsync(row => row.Id == categoryId && !row.IsSensitive, cancellationToken);

    /// <summary>Comes after <see cref="CheckAsync"/> in the same transaction.</summary>
    /// <exception cref="CryptographicException">The stored key cannot be read.</exception>
    internal async Task<AssistanceServer> OpenAsync(AssistanceService service, CancellationToken cancellationToken)
    {
        var settings = await context.AssistanceSettings.AsNoTracking().SingleAsync(cancellationToken);
        var address = AddressOf(settings, service)
            ?? throw new InvalidOperationException("The organization turned this server off.");

        // One server drafts, explains and reads manuals, so there is one key for all three.
        var (owner, stored) = service == AssistanceService.Transcription
            ? (service, settings.TranscriptionKey)
            : (AssistanceService.Drafting, settings.DraftingKey);
        return new AssistanceServer(
            new Uri(address), stored is null ? null : secrets.Unprotect(settings.TenantId, owner, address, stored));
    }

    /// <summary>What a call to a server ends with when it does not work. A mistake of this program is not among it.</summary>
    internal static bool IsOutage(Exception error, CancellationToken cancellationToken) =>
        error is HttpRequestException or CryptographicException or FileNotCheckedException or RejectedException { Kind: RejectionKind.Unavailable }
        || (error is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    /// <summary>
    /// Whether the event comes again. A file that waits for its virus scan has called no server, so it waits as long as the
    /// outbox tries. At the last attempt the person learns that it failed.
    /// </summary>
    internal static bool ComesAgain(Exception error, int attempts) => error switch
    {
        DestinationNotApprovedException => false,
        FileNotCheckedException => attempts < OutboxProcessor.MaxAttempts,
        _ => attempts < MostCalls,
    };

    private static string? AddressOf(AssistanceSettings settings, AssistanceService service) => service switch
    {
        AssistanceService.Transcription => settings.Transcribes ? settings.TranscriptionAddress : null,
        AssistanceService.Explanation => settings.Explains ? settings.DraftingAddress : null,
        AssistanceService.ManualSteps => settings.SuggestsSteps ? settings.DraftingAddress : null,
        _ => settings.Drafts ? settings.DraftingAddress : null,
    };
}

/// <summary>The virus scan has not looked at the file yet, so nothing may leave.</summary>
public sealed class FileNotCheckedException() : Exception("The file is not checked yet.");

internal sealed record AssistanceServer(Uri Address, string? Key);
