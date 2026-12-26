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

    /// <summary>Somebody has already taken the record to a state that does not allow the action.</summary>
    public static RejectedException WrongStatus() => new(RejectionKind.Conflict, "work_order.wrong_status");
}
