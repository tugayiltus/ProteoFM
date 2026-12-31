using Microsoft.EntityFrameworkCore;
using Npgsql;
using ProteoFM.Modules.Platform;
using ProteoFM.Modules.Workforce;

namespace ProteoFM.Modules.Data;

internal static class SaveExtensions
{
    /// <summary>Saves, and refuses the request when a parallel change or an equal record is in the way.</summary>
    /// <param name="context">The context with the changes.</param>
    /// <param name="duplicateCode">The error code when a unique index already has the value.</param>
    /// <param name="cancellationToken">Stops the save.</param>
    public static async Task SaveOrRejectAsync(
        this ProteoDbContext context, string duplicateCode, CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new RejectedException(RejectionKind.Conflict, "version.conflict");
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new RejectedException(RejectionKind.Conflict, duplicateCode);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.ExclusionViolation, ConstraintName: ChannelConfiguration.OneMachineAtATime,
            })
        {
            throw new RejectedException(RejectionKind.Conflict, duplicateCode);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation })
        {
            // Otherwise only the bookings have such a rule: two of one person overlap.
            throw new RejectedException(RejectionKind.Conflict, ScheduleRefusals.Overlap);
        }
    }

    /// <summary>
    /// Saves a membership or a request for one. The database refuses both for a closed account, also when the person
    /// closes it at the same moment.
    /// </summary>
    public static async Task SaveForOpenAccountAsync(
        this ProteoDbContext context, string closedCode, CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { ConstraintName: "ck_users_account_open" })
        {
            throw new RejectedException(RejectionKind.Conflict, closedCode);
        }
    }
}
