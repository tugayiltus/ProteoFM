using Microsoft.EntityFrameworkCore;
using ProteoFM.Modules.Data;
using ProteoFM.Modules.FieldRules;

namespace ProteoFM.Modules.Findings;

/// <summary>Reads what was measured for a finding that comes from a measurement outside its limits.</summary>
internal static class FindingMeasurements
{
    /// <summary>Null for every other finding.</summary>
    public static async Task<FindingMeasurement?> ReadMeasurementAsync(
        this ProteoDbContext context, Guid findingId, CancellationToken cancellationToken)
    {
        var first = await context.FieldProofs.AsNoTracking().SingleOrDefaultAsync(
            proof => context.ThresholdFollowUps.Any(row => row.FindingId == findingId && row.ProofId == proof.Id),
            cancellationToken);
        if (first is null)
        {
            return null;
        }

        var definition = await context.FieldRuleVersions.Where(version => version.Id == first.FieldRuleVersionId)
            .Select(version => version.Definition).SingleAsync(cancellationToken);
        var condition = FieldRuleJson.Read(definition).Single(one => one.Id == first.ConditionId);
        var latest = await context.FieldProofs.AsNoTracking()
            .Where(proof => proof.WorkOrderId == first.WorkOrderId && proof.ConditionId == first.ConditionId
                && proof.FieldRuleVersionId == first.FieldRuleVersionId && proof.Id != first.Id
                && proof.RecordedAt >= first.RecordedAt)
            .OrderByDescending(proof => proof.RecordedAt).ThenByDescending(proof => proof.Id)
            .FirstOrDefaultAsync(cancellationToken);
        return new FindingMeasurement(
            condition.Quantity!.Value, first.Unit!.Value, condition.Least, condition.Most, first.Value!.Value,
            first.RecordedAt,
            latest is null
                ? null
                : new LaterMeasurement(
                    latest.Value!.Value, latest.RecordedAt, MeasuredUnits.IsExceeded(condition, latest.Value.Value)));
    }

    /// <summary>Whether somebody recorded a value for the condition of the finding, at any time.</summary>
    public static Task<bool> HasMeasuredAsync(
        this ProteoDbContext context, Guid findingId, Guid userId, CancellationToken cancellationToken) =>
        context.ThresholdFollowUps.AnyAsync(
            row => row.FindingId == findingId && context.FieldProofs.Any(
                proof => proof.WorkOrderId == row.WorkOrderId && proof.ConditionId == row.ConditionId
                    && proof.RecordedBy == userId),
            cancellationToken);
}
