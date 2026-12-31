using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Cleaning;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.Translations;

namespace ProteoFM.Modules.Assistance;

/// <summary>
/// Tells whether the words of a suggestion may leave the installation without a decision about sensitive text. The work that
/// a finding or an alarm comes from counts as much as the suggestion itself, and it can become sensitive at any moment.
/// </summary>
public sealed class SuggestionOrigins(ProteoDbContext context, AssistanceGate gate, TranslationSources sensitivity)
{
    /// <summary>Is asked when a suggestion is made, right before the call and again after it.</summary>
    public async Task<bool> IsOpenAsync(
        Guid? categoryId, Guid? workTypeId, Guid? findingId, Guid? alarmId, CancellationToken cancellationToken)
    {
        if (!await gate.IsOpenAsync(categoryId, cancellationToken)
            || !await sensitivity.IsOpenTypeAsync(workTypeId, cancellationToken))
        {
            return false;
        }

        return await FindWorkAsync(findingId, alarmId, cancellationToken) is not { } originId
            || !await sensitivity.IsAnySensitiveAsync(
                context.WorkOrders.Where(work => work.Id == originId), cancellationToken);
    }

    /// <returns>Null for words and pictures, and for a finding or an alarm without work.</returns>
    private async Task<Guid?> FindWorkAsync(Guid? findingId, Guid? alarmId, CancellationToken cancellationToken)
    {
        if (findingId is not null)
        {
            var finding = await context.Findings.AsNoTracking().SingleAsync(row => row.Id == findingId, cancellationToken);
            return finding.WorkOrderId ?? await context.FindFirstWorkAsync(finding, cancellationToken);
        }

        // The worker may read these columns only.
        return alarmId is null
            ? null
            : await context.MeasurementAlarms.Where(alarm => alarm.Id == alarmId)
                .Join(context.MeterReadings, alarm => alarm.ReadingId, reading => reading.Id, (_, reading) => reading.WorkOrderId)
                .SingleOrDefaultAsync(cancellationToken);
    }
}
