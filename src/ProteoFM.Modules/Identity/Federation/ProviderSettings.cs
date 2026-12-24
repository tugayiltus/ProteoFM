using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProteoFM.Modules.Identity.Federation;

/// <summary>The settings of a provider without its secret. Exactly the part of its kind is present.</summary>
/// <param name="SessionMinutes">Shortens sessions of this provider. Null keeps the normal limit.</param>
/// <param name="Oidc">The settings of an OpenID Connect provider.</param>
public sealed record ProviderSettings(int? SessionMinutes, OidcSettings? Oidc)
{
    private static readonly JsonSerializerOptions Format = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public static ProviderSettings Parse(string json) =>
        JsonSerializer.Deserialize<ProviderSettings>(json, Format)
        ?? throw new InvalidOperationException("The provider has no settings.");

    public string ToJson() => JsonSerializer.Serialize(this, Format);
}

/// <param name="Issuer">The exact issuer that the provider's metadata and tokens name.</param>
/// <param name="ClientId">The identifier of ProteoFM at the provider.</param>
public sealed record OidcSettings(string Issuer, string ClientId)
{
    public string AuthorityKey => $"oidc:{Issuer}";
}

/// <summary>Finds mistakes in what an administrator typed.</summary>
internal static class ProviderValidation
{
    private const int MinSessionMinutes = 5;
    private const int MaxSessionMinutes = 600;
    private const int MaxNameLength = 200;
    private const int MaxIssuerLength = 400;
    private const int MaxClientIdLength = 200;
    private const string Required = "required";
    private const string Invalid = "invalid";

    public static Dictionary<string, string[]> Check(
        AuthProviderKind kind, string? name, ProviderSettings? settings, ApprovedDestinations destinations)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(name))
        {
            errors["name"] = [Required];
        }
        else if (name.Length > MaxNameLength)
        {
            errors["name"] = [Invalid];
        }

        if (settings?.SessionMinutes is < MinSessionMinutes or > MaxSessionMinutes)
        {
            errors["settings.sessionMinutes"] = [Invalid];
        }

        if (kind != AuthProviderKind.Oidc)
        {
            errors["kind"] = [Invalid];
        }
        else if (settings?.Oidc is { } oidc)
        {
            CheckOidc(oidc, destinations, errors);
        }
        else
        {
            errors["settings.oidc"] = [Required];
        }

        return errors;
    }

    private static void CheckOidc(
        OidcSettings settings, ApprovedDestinations destinations, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(settings.ClientId) || settings.ClientId.Length > MaxClientIdLength)
        {
            errors["settings.oidc.clientId"] = [Invalid];
        }

        if (settings.Issuer is not { Length: > 0 and <= MaxIssuerLength }
            || !Uri.TryCreate(settings.Issuer, UriKind.Absolute, out var issuer)
            || !ApprovedDestinations.IsWebAddress(issuer) || issuer.Query.Length > 0 || issuer.Fragment.Length > 0)
        {
            errors["settings.oidc.issuer"] = [Invalid];
        }
        else if (!destinations.Allows(issuer))
        {
            errors["settings.oidc.issuer"] = ["destination_not_approved"];
        }
    }
}
