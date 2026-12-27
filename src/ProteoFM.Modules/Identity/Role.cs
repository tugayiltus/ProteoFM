namespace ProteoFM.Modules.Identity;

public enum Role
{
    OrgAdmin,
    FacilityAdmin,
    Planner,
    Technician,
    Requester,

    /// <summary>Handles what happened at a facility and who visits it. Whoever walks patrols is a technician besides.</summary>
    SecurityGuard,
}
