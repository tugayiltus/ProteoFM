using System.ComponentModel.DataAnnotations;

namespace ProteoFM.Modules.Integrations;

/// <summary>What the operator sets for outside systems.</summary>
public sealed class IntegrationOptions
{
    public const string Section = "Integrations";

    /// <summary>What one key can ask for in a minute, on each server.</summary>
    [Range(1, int.MaxValue)]
    public int RequestsPerMinute { get; set; } = 120;

    /// <summary>How many failed entries of one system may wait before new ones are held back.</summary>
    [Range(1, int.MaxValue)]
    public int MostFailedEvents { get; set; } = 100;
}
