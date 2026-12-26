using System.ComponentModel.DataAnnotations;

namespace ProteoFM.Modules.WorkOrders.Guests;

/// <summary>How much people without an account can send. The API limits single addresses on top of that.</summary>
public sealed class GuestOptions
{
    public const string Section = "Guests";

    /// <summary>The most requests through one link in an hour.</summary>
    [Range(1, int.MaxValue)]
    public int MostRequestsPerLink { get; set; } = 60;

    /// <summary>The most requests through one link in 24 hours. One link must not use up the day of the organization.</summary>
    [Range(1, int.MaxValue)]
    public int MostRequestsPerLinkInADay { get; set; } = 150;

    /// <summary>The most requests of guests that one organization takes in 24 hours.</summary>
    [Range(1, int.MaxValue)]
    public int MostRequestsPerDay { get; set; } = 500;

    /// <summary>The most photos through one link in an hour.</summary>
    [Range(1, int.MaxValue)]
    public int MostPhotosPerLink { get; set; } = 300;

    /// <summary>The most photos through one link in 24 hours.</summary>
    [Range(1, int.MaxValue)]
    public int MostPhotosPerLinkInADay { get; set; } = 750;

    /// <summary>The most photos of guests that one organization takes in 24 hours.</summary>
    [Range(1, int.MaxValue)]
    public int MostPhotosPerDay { get; set; } = 2500;
}
