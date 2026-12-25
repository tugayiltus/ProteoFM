using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace ProteoFM.Modules.Files;

/// <summary>Where the files are. The keys come from a file in every deployed environment.</summary>
public sealed class StorageOptions
{
    public const string Section = "Storage";

    [Required]
    public string ServiceUrl { get; set; } = string.Empty;

    [Required]
    public string Bucket { get; set; } = string.Empty;

    public string? AccessKey { get; set; }

    public string? SecretKey { get; set; }

    /// <summary>The key file of SeaweedFS itself, so that an installation keeps the keys in one place.</summary>
    public string? CredentialsFile { get; set; }

    internal (string AccessKey, string SecretKey) ReadKeys()
    {
        if (CredentialsFile is null)
        {
            return AccessKey is { Length: > 0 } access && SecretKey is { Length: > 0 } secret
                ? (access, secret)
                : throw new InvalidOperationException(
                    "Storage:CredentialsFile, or Storage:AccessKey and Storage:SecretKey, are required.");
        }

        using var document = JsonDocument.Parse(File.ReadAllText(CredentialsFile));
        var keys = document.RootElement.GetProperty("identities")[0].GetProperty("credentials")[0];
        return (keys.GetProperty("accessKey").GetString()!, keys.GetProperty("secretKey").GetString()!);
    }
}
