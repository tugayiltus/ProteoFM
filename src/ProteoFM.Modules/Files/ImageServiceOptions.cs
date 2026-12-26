using System.ComponentModel.DataAnnotations;

namespace ProteoFM.Modules.Files;

/// <summary>Where uploaded images are decoded.</summary>
public sealed class ImageServiceOptions
{
    public const string Section = "Images";

    /// <summary>The service asks nobody who they are, so it belongs into a network that only the API reaches.</summary>
    [Required]
    [Url]
    public string Url { get; set; } = string.Empty;

    /// <summary>One image from the request to the answer. The service lets an image wait for 45 seconds.</summary>
    [Range(1, 300)]
    public int TimeoutSeconds { get; set; } = 90;
}
