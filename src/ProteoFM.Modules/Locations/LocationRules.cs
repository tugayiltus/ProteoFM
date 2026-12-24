namespace ProteoFM.Modules.Locations;

public static class LocationRules
{
    /// <summary>Tells whether a location of one kind may stand directly below another one.</summary>
    public static bool CanContain(LocationKind parent, LocationKind child) => child switch
    {
        LocationKind.Building => parent is LocationKind.Facility,
        LocationKind.Floor => parent is LocationKind.Facility or LocationKind.Building,
        LocationKind.Area => true,
        _ => false,
    };
}
