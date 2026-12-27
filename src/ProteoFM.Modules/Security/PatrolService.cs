using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;
using ProteoFM.Modules.Inspections;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Security;

/// <summary>Leads through a patrol, on the rounds of the inspections.</summary>
public sealed class PatrolService(InspectionRoundService service, PatrolReader reader)
{
    /// <summary>Starts a patrol by hand.</summary>
    public Task<PatrolDetails> StartAsync(
        ActiveSession active, Guid programId, WriteKey? key, string collection, CancellationToken cancellationToken) =>
        service.StartAsync(
            active, programId, key, collection, (_, round, token) => reader.DescribeAsync(round, token), cancellationToken);

    /// <summary>
    /// Confirms by the label that the person is at the next point, and opens its questions in the same step. It asks for no
    /// location, so it works on a device that shares none.
    /// </summary>
    public Task<InspectionDetails> VisitAsync(
        ActiveSession active, Guid id, Guid checkpointId, PatrolArrival arrival, WriteKey? key, string collection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arrival);
        var errors = new Dictionary<string, string[]>();
        errors.CheckText("code", arrival.Code, Lengths.Reason);
        RejectedException.ThrowIfAny(errors);
        return service.OpenAsync(active, id, checkpointId, arrival.Code, key, collection, cancellationToken);
    }

    /// <summary>Leaves the next point out. It is raised as missed when the round ends.</summary>
    public Task<PatrolDetails> LeaveOutAsync(
        ActiveSession active, Guid id, Guid checkpointId, PatrolOmission omission, WriteKey? key, string location,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(omission);
        return service.SettleAsync(
            active, id, checkpointId, new CheckpointSettlement(CheckpointOutcome.LeftOut, omission.Reason), key, location,
            (_, round, token) => reader.DescribeAsync(round, token), cancellationToken);
    }
}
