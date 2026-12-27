namespace ProteoFM.Modules.FieldService;

/// <summary>Who draws the map of the day. A provider is a connection point and comes with a decision of its own.</summary>
public enum MapProvider
{
    /// <summary>No map. The list of the places is always there.</summary>
    None,
}

public sealed class FieldServiceOptions
{
    public const string Section = "FieldService";

    /// <summary>Another value than one of the enumeration stops the start.</summary>
    public MapProvider MapProvider { get; set; } = MapProvider.None;
}
