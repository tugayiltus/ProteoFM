namespace ProteoFM.Modules.Identity;

public enum Role
{
    OrgAdmin,
    FacilityAdmin,
    Planner,
    Technician,
    Requester,

    /// <summary>Looks after the stores of a facility: receives, issues, moves and counts parts.</summary>
    StoreKeeper,

    /// <summary>Keeps the vendors of a facility, their contracts and their ratings.</summary>
    Purchaser,
}
