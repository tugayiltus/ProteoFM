using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ProteoFM.Modules.Data;

namespace ProteoFM.Modules.Trials;

/// <summary>Tells the API and the worker whether the current organization can still change something.</summary>
public sealed class TrialGate(ProteoDbContext context, IOptions<TrialOptions> options, TimeProvider clock)
{
    /// <summary>Runs inside the unit of work of the organization. The worker can read only the columns named here.</summary>
    /// <returns>False when the trial is over and the operator chose that people then only read.</returns>
    public async Task<bool> MayWriteAsync(CancellationToken cancellationToken)
    {
        if (options.Value is not { Enabled: true, AtEnd: TrialEnd.ReadOnly })
        {
            return true;
        }

        var now = clock.GetUtcNow();
        return !await context.TrialPeriods.AnyAsync(row => row.ContinuedAt == null && row.EndsAt <= now, cancellationToken);
    }
}
