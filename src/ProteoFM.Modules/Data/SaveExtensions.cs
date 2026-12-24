using Microsoft.EntityFrameworkCore;
using Npgsql;
using ProteoFM.Modules.Platform;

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
    }
}
