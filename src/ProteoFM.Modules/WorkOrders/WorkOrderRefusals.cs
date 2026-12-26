using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.WorkOrders;

internal static class WorkOrderRefusals
{
    /// <summary>The chosen place, asset, category or person does not exist, is inactive or does not fit there.</summary>
    public static RejectedException WrongTarget(string field) => new(RejectionKind.Mismatch, "work_order.wrong_target")
    {
        Errors = new Dictionary<string, string[]> { [field] = ["not_supported"] },
    };

    /// <summary>A template would replace these values. The person has to confirm it first.</summary>
    public static RejectedException Overwrites(IEnumerable<string> fields) =>
        new(RejectionKind.Conflict, "work_order.template_overwrites")
        {
            Errors = fields.ToDictionary<string, string, string[]>(field => field, _ => ["work_order.template_overwrites"]),
        };

    /// <summary>Samples send nothing to anybody and make no further work (ADR-0039).</summary>
    public static void RefuseSample(WorkOrder work)
    {
        if (work.SampleSetId is not null)
        {
            throw SampleNotAllowed();
        }
    }

    public static RejectedException SampleNotAllowed() => new(RejectionKind.Conflict, "sample.not_allowed");

    /// <summary>Somebody has already taken the record to a state that does not allow the action.</summary>
    public static RejectedException WrongStatus() => new(RejectionKind.Conflict, "work_order.wrong_status");
}
