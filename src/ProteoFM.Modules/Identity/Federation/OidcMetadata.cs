using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace ProteoFM.Modules.Identity.Federation;

/// <summary>Reads and checks what an OpenID Connect provider says about itself.</summary>
public sealed partial class OidcMetadata(
    IHttpClientFactory clients, ApprovedDestinations destinations, ILogger<OidcMetadata> logger)
{
    private const string MetadataPath = "/.well-known/openid-configuration";
    private const string NotApproved = "destination_not_approved";
    private const string Unreachable = "unreachable";

    /// <summary>Caches the metadata and the signing keys of one provider and renews them when keys change.</summary>
    public ConfigurationManager<OpenIdConnectConfiguration> CreateManager(OidcSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new ConfigurationManager<OpenIdConnectConfiguration>(
            AddressOf(settings), new OpenIdConnectConfigurationRetriever(), CreateRetriever(),
            new Validator(configuration => FindProblem(configuration, settings)));
    }

    /// <summary>Checks the metadata, then the client's credentials with a code that cannot exist.</summary>
    /// <returns>The code of the first problem, or null when the provider is ready.</returns>
    public async Task<string?> TestAsync(
        OidcSettings settings, string secret, Uri callback, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(callback);
        try
        {
            var configuration = await OpenIdConnectConfigurationRetriever.GetAsync(
                AddressOf(settings), CreateRetriever(), cancellationToken);
            return FindProblem(configuration, settings)
                ?? await TestClientAsync(configuration, settings, secret, callback, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested
            && exception is IOException or HttpRequestException or OperationCanceledException or JsonException
                or ArgumentException or InvalidOperationException)
        {
            LogFailure(logger, exception.GetType().Name, exception.GetBaseException().GetType().Name);
            return exception.GetBaseException() is DestinationNotApprovedException ? NotApproved : Unreachable;
        }
    }

    private static string AddressOf(OidcSettings settings) => settings.Issuer.TrimEnd('/') + MetadataPath;

    private HttpDocumentRetriever CreateRetriever() =>
        new(clients.CreateClient(ApprovedDestinations.HttpClientName)) { RequireHttps = true };

    private string? FindProblem(OpenIdConnectConfiguration configuration, OidcSettings settings)
    {
        if (configuration.Issuer != settings.Issuer)
        {
            return "issuer_mismatch";
        }

        if (!IsWebAddress(configuration.AuthorizationEndpoint) || configuration.SigningKeys.Count == 0
            || (!string.IsNullOrEmpty(configuration.EndSessionEndpoint)
                && !IsWebAddress(configuration.EndSessionEndpoint)))
        {
            return "metadata_invalid";
        }

        string?[] called =
            [configuration.TokenEndpoint, configuration.JwksUri, configuration.PushedAuthorizationRequestEndpoint];
        return called.Where(address => !string.IsNullOrEmpty(address)).All(
            address => Uri.TryCreate(address, UriKind.Absolute, out var parsed) && destinations.Allows(parsed))
            && !string.IsNullOrEmpty(configuration.TokenEndpoint)
            ? null
            : NotApproved;
    }

    private static bool IsWebAddress(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var parsed) && ApprovedDestinations.IsWebAddress(parsed);

    private async Task<string?> TestClientAsync(
        OpenIdConnectConfiguration configuration, OidcSettings settings, string secret, Uri callback,
        CancellationToken cancellationToken)
    {
        using var client = clients.CreateClient(ApprovedDestinations.HttpClientName);
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = settings.ClientId,
            ["client_secret"] = secret,
            ["code"] = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)),
            ["code_verifier"] = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
            ["redirect_uri"] = callback.AbsoluteUri,
        });
        using var response = await client.PostAsync(new Uri(configuration.TokenEndpoint), form, cancellationToken);
        if (response.StatusCode is not (HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized))
        {
            return "unexpected_response";
        }

        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        var error = body.ValueKind == JsonValueKind.Object && body.TryGetProperty("error", out var value)
            && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        // A provider looks at the code only after it has accepted the client.
        return error == "invalid_grant" ? null : "client_rejected";
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "An identity provider test failed: {Error}, caused by {Cause}.")]
    private static partial void LogFailure(ILogger logger, string error, string cause);

    private sealed class Validator(Func<OpenIdConnectConfiguration, string?> findProblem)
        : IConfigurationValidator<OpenIdConnectConfiguration>
    {
        public ConfigurationValidationResult Validate(OpenIdConnectConfiguration configuration)
        {
            var problem = findProblem(configuration);
            return new ConfigurationValidationResult { Succeeded = problem is null, ErrorMessage = problem };
        }
    }
}
