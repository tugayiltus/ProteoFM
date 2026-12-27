using ProteoFM.Modules.Data;
using ProteoFM.Modules.Identity;

namespace ProteoFM.Modules.Inspections;

/// <summary>
/// In which facilities a person sees everything because they plan work there, and in which only what names them. It is the same
/// for inspections, programs and rounds.
/// </summary>
internal sealed record InspectionSight(
    bool PlansAll, IReadOnlyCollection<Guid> PlannedIds, bool SeesAll, IReadOnlyCollection<Guid> SeenIds)
{
    public static InspectionSight Of(IReadOnlyCollection<AccessGrant> grants)
    {
        var seen = AccessRules.ScopeOf(grants, Permission.ViewWorkOrders) ?? throw InspectionRefusals.Forbidden();
        var planned = AccessRules.ScopeOf(grants, Permission.ManageWorkOrders);
        return new InspectionSight(
            planned is { IsWholeOrganization: true }, planned?.FacilityIds ?? [], seen.IsWholeOrganization,
            seen.FacilityIds ?? []);
    }
}
