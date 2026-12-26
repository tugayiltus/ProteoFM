using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using ProteoFM.Modules.Platform;

namespace ProteoFM.Modules.Identity.Federation;

/// <summary>The settings of a provider without its secret. Exactly the part of its kind is present.</summary>
/// <param name="SessionMinutes">Shortens sessions of this provider. Null keeps the normal limit.</param>
/// <param name="Oidc">The settings of an OpenID Connect provider.</param>
/// <param name="Ldap">The settings of an LDAP directory.</param>
public sealed record ProviderSettings(int? SessionMinutes, OidcSettings? Oidc, LdapSettings? Ldap = null)
{
    /// <summary>Everything that decides who receives the secret. When it changes, the secret has to be entered again.</summary>
    internal string SecretTarget => Ldap is { } ldap
        ? $"ldap:{ldap.Security}:{ldap.BindDn}:{string.Join(',', ldap.Servers)}"
        : $"{Oidc?.AuthorityKey}:{Oidc?.ClientId}";

    /// <summary>
    /// Names the authority behind the subjects. A directory tells its name only when it answers, so an LDAP
    /// provider has a placeholder until its first passed test.
    /// </summary>
    internal string InitialAuthorityKey(Guid providerId) => Oidc?.AuthorityKey ?? $"ldap:untested:{providerId}";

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
    internal string AuthorityKey => $"oidc:{Issuer}";
}

public enum LdapSecurity
{
    Ldaps,
    StartTls,
}

/// <summary>The attribute that never changes for a person, even when the person is renamed or moved.</summary>
public enum LdapSubjectKey
{
    EntryUuid,
    ObjectGuid,
}

/// <param name="Servers">Servers of one directory as <c>host:port</c>, in the order in which they are tried.</param>
/// <param name="Security">How the connection is encrypted. There is no way to send a password in the clear.</param>
/// <param name="BindDn">The read-only account that searches for people. Its password is the provider's secret.</param>
/// <param name="BaseDn">Where the search starts.</param>
/// <param name="LoginAttribute">The attribute that people type, such as <c>uid</c> or <c>sAMAccountName</c>.</param>
/// <param name="SubjectAttribute">The attribute that identifies a person for good.</param>
public sealed record LdapSettings(
    IReadOnlyList<string> Servers, LdapSecurity Security, string BindDn, string BaseDn, string LoginAttribute,
    LdapSubjectKey SubjectAttribute);

/// <summary>Finds mistakes in what an administrator typed.</summary>
internal static partial class ProviderValidation
{
    private const int MinSessionMinutes = 5;
    private const int MaxSessionMinutes = 600;
    private const int MaxNameLength = 200;
    private const int MaxIssuerLength = 400;
    private const int MaxClientIdLength = 200;
    private const int MaxServers = 5;
    private const int MaxServerLength = 260;
    private const int MaxDnLength = 500;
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
        else if (name.Length > MaxNameLength || !FieldChecks.CanBeStored(name))
        {
            errors["name"] = [Invalid];
        }

        if (settings?.SessionMinutes is < MinSessionMinutes or > MaxSessionMinutes)
        {
            errors["settings.sessionMinutes"] = [Invalid];
        }

        switch (kind)
        {
            case AuthProviderKind.Oidc when settings is { Oidc: { } oidc, Ldap: null }:
                CheckOidc(oidc, destinations, errors);
                break;
            case AuthProviderKind.Ldap when settings is { Ldap: { } ldap, Oidc: null }:
                CheckLdap(ldap, destinations, errors);
                break;
            case AuthProviderKind.Oidc or AuthProviderKind.Ldap:
                errors["settings"] = [Invalid];
                break;
            default:
                errors["kind"] = [Invalid];
                break;
        }

        return errors;
    }

    /// <returns>The host and the port, or null when the text is not <c>host:port</c>.</returns>
    public static (string Host, int Port)? ParseServer(string? server) =>
        server is { Length: <= MaxServerLength } && ServerName().Match(server) is { Success: true } match
            && ushort.TryParse(match.Groups["port"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var port)
            ? (match.Groups["host"].Value, port)
            : null;

    [GeneratedRegex(@"\A(?<host>[A-Za-z0-9](?:[A-Za-z0-9.-]*[A-Za-z0-9])?):(?<port>[0-9]{1,5})\z")]
    private static partial Regex ServerName();

    [GeneratedRegex(@"\A[A-Za-z][A-Za-z0-9-]{0,63}\z")]
    private static partial Regex AttributeName();

    private static void CheckLdap(
        LdapSettings settings, ApprovedDestinations destinations, Dictionary<string, string[]> errors)
    {
        const string Prefix = "settings.ldap.";
        var servers = (settings.Servers ?? []).Select(ParseServer).ToList();
        if (servers.Count is 0 or > MaxServers || servers.Contains(null))
        {
            errors[$"{Prefix}servers"] = [Invalid];
        }
        else if (!servers.TrueForAll(server => destinations.Allows(server!.Value.Host, server.Value.Port)))
        {
            errors[$"{Prefix}servers"] = ["destination_not_approved"];
        }

        if (!Enum.IsDefined(settings.Security))
        {
            errors[$"{Prefix}security"] = [Invalid];
        }

        if (!Enum.IsDefined(settings.SubjectAttribute))
        {
            errors[$"{Prefix}subjectAttribute"] = [Invalid];
        }

        if (!IsText(settings.BindDn, MaxDnLength))
        {
            errors[$"{Prefix}bindDn"] = [Invalid];
        }

        if (!IsText(settings.BaseDn, MaxDnLength))
        {
            errors[$"{Prefix}baseDn"] = [Invalid];
        }

        if (settings.LoginAttribute is null || !AttributeName().IsMatch(settings.LoginAttribute))
        {
            errors[$"{Prefix}loginAttribute"] = [Invalid];
        }
    }

    private static bool IsText(string? text, int longest) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= longest && FieldChecks.CanBeStored(text);

    private static void CheckOidc(
        OidcSettings settings, ApprovedDestinations destinations, Dictionary<string, string[]> errors)
    {
        if (!IsText(settings.ClientId, MaxClientIdLength))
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
