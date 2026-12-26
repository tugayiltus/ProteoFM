using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>
/// A small OpenID Connect provider with its own keys and client. It checks the client secret, the exact
/// callback and PKCE, and accepts each code once, like a real one.
/// </summary>
public sealed class OidcIssuer : IDisposable
{
    public const string ClientId = "proteofm";
    private const string LogoutEvent = "http://schemas.openid.net/event/backchannel-logout";
    private readonly Dictionary<string, IssuedCode> grants = [];
    private RSA key = RSA.Create(2048);
    private int keyNumber = 1;

    public OidcIssuer(string name) => Issuer = $"https://{name}-{Guid.NewGuid():N}.test/tenant";

    public string Issuer { get; }

    public string ClientSecret { get; set; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    /// <summary>The issuer that the metadata names. It differs only when a test makes it lie.</summary>
    public string? ClaimedIssuer { get; set; }

    /// <summary>The token endpoint that the metadata names, if it is not the real one.</summary>
    public string? ClaimedTokenEndpoint { get; set; }

    /// <summary>Where the metadata request is redirected to, if anywhere.</summary>
    public string? RedirectMetadataTo { get; set; }

    public bool IsOffline { get; set; }

    /// <summary>Changes the claims of the next identity tokens.</summary>
    public Action<Dictionary<string, object>>? Tamper { get; set; }

    /// <summary>Signs with a key that the issuer never published.</summary>
    public bool SignsWithForeignKey { get; set; }

    /// <summary>The time in the claim <c>auth_time</c>. A provider that says nothing leaves it out.</summary>
    public DateTimeOffset? AuthenticatedAt { get; set; }

    /// <summary>The number of times somebody typed a password at this issuer.</summary>
    public int PasswordPrompts { get; private set; }

    /// <summary>The person whose session the browser holds at this issuer.</summary>
    public OidcPerson? Session { get; private set; }

    public void SignIn(OidcPerson person)
    {
        PasswordPrompts++;
        Session = person;
    }

    public void RotateKey()
    {
        key.Dispose();
        key = RSA.Create(2048);
        keyNumber++;
    }

    /// <summary>Does what the browser does at the authorization endpoint.</summary>
    /// <returns>The path and query of the callback.</returns>
    public string Authorize(Uri request)
    {
        ArgumentNullException.ThrowIfNull(request);
        Assert.False(Parse(request.Query).ContainsKey("prompt"), "An existing session at the issuer must be reused.");
        return Grant(request);
    }

    /// <summary>Does the same for a request that wants the person to be asked again.</summary>
    /// <returns>The path and query of the callback.</returns>
    public string AuthorizeAgain(Uri request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var query = Parse(request.Query);
        Assert.Equal(("login", "0"), (query["prompt"], query["max_age"]));
        return Grant(request);
    }

    private string Grant(Uri request)
    {
        Assert.Equal($"{Issuer}/authorize", request.GetLeftPart(UriPartial.Path));
        var query = Parse(request.Query);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal(ClientId, query["client_id"]);
        // Only who the person is. No right to read groups or to manage anything at the issuer.
        Assert.Equal("openid profile email", query["scope"]);
        Assert.NotNull(Session);
        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        grants[code] = new IssuedCode(Session, query["nonce"], query["code_challenge"], query["redirect_uri"]);
        return QueryHelpers.AddQueryString(new Uri(query["redirect_uri"]).AbsolutePath, new Dictionary<string, string?>
        {
            ["code"] = code,
            ["state"] = query["state"],
        });
    }

    public string CreateLogoutToken(OidcPerson person, Action<Dictionary<string, object>>? change = null)
    {
        ArgumentNullException.ThrowIfNull(person);
        var claims = CreateClaims(person);
        claims["events"] = new Dictionary<string, object> { [LogoutEvent] = new Dictionary<string, object>() };
        claims["jti"] = Guid.NewGuid().ToString();
        change?.Invoke(claims);
        return Sign(claims);
    }

    public async Task<HttpResponseMessage> RespondAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (IsOffline)
        {
            throw new HttpRequestException("Connection refused.");
        }

        var address = request.RequestUri!.GetLeftPart(UriPartial.Path);
        if (address == $"{Issuer}/.well-known/openid-configuration")
        {
            return RedirectMetadataTo is { } target
                ? new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri(target) } }
                : Json(CreateMetadata());
        }

        if (address == $"{Issuer}/keys")
        {
            return Json(CreateKeySet());
        }

        return address == $"{Issuer}/token"
            ? IssueToken(Parse(await request.Content!.ReadAsStringAsync(cancellationToken)))
            : new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    public void Dispose() => key.Dispose();

    private static Dictionary<string, string> Parse(string query) =>
        QueryHelpers.ParseQuery(query).ToDictionary(item => item.Key, item => item.Value.ToString());

    private static HttpResponseMessage Json(object body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = JsonContent.Create(body) };

    private object CreateMetadata() => new
    {
        issuer = ClaimedIssuer ?? Issuer,
        authorization_endpoint = $"{Issuer}/authorize",
        token_endpoint = ClaimedTokenEndpoint ?? $"{Issuer}/token",
        jwks_uri = $"{Issuer}/keys",
        end_session_endpoint = $"{Issuer}/logout",
        response_types_supported = new[] { "code" },
        subject_types_supported = new[] { "public" },
        id_token_signing_alg_values_supported = new[] { "RS256" },
        code_challenge_methods_supported = new[] { "S256" },
    };

    private object CreateKeySet()
    {
        var parameters = key.ExportParameters(includePrivateParameters: false);
        return new
        {
            keys = new[]
            {
                new
                {
                    kty = "RSA",
                    use = "sig",
                    alg = "RS256",
                    kid = $"{keyNumber}",
                    n = Base64Url.EncodeToString(parameters.Modulus),
                    e = Base64Url.EncodeToString(parameters.Exponent),
                },
            },
        };
    }

    private HttpResponseMessage IssueToken(Dictionary<string, string> form)
    {
        if (form["client_id"] != ClientId || form["client_secret"] != ClientSecret)
        {
            return Json(new { error = "invalid_client" }, HttpStatusCode.Unauthorized);
        }

        if (!grants.Remove(form["code"], out var grant) || form["redirect_uri"] != grant.RedirectUri
            || Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(form["code_verifier"]))) != grant.Challenge)
        {
            return Json(new { error = "invalid_grant" }, HttpStatusCode.BadRequest);
        }

        var claims = CreateClaims(grant.Person);
        claims["nonce"] = grant.Nonce;
        claims["name"] = grant.Person.Name;
        claims["email"] = grant.Person.Email;
        if (AuthenticatedAt is { } authenticatedAt)
        {
            claims["auth_time"] = authenticatedAt.ToUnixTimeSeconds();
        }

        Tamper?.Invoke(claims);
        return Json(new { access_token = "opaque", token_type = "Bearer", expires_in = 300, id_token = Sign(claims) });
    }

    private Dictionary<string, object> CreateClaims(OidcPerson person)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        return new Dictionary<string, object>
        {
            ["iss"] = Issuer,
            ["aud"] = ClientId,
            ["sub"] = person.Subject,
            ["sid"] = person.SessionId,
            ["iat"] = now,
            ["exp"] = now + 300,
        };
    }

    private string Sign(Dictionary<string, object> claims)
    {
        using var foreign = RSA.Create(2048);
        var signingKey = new RsaSecurityKey(SignsWithForeignKey ? foreign : key)
        {
            KeyId = $"{keyNumber}",
            CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false },
        };
        return new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(new SecurityTokenDescriptor
        {
            Claims = claims,
            SigningCredentials = new SigningCredentials(signingKey, SecurityAlgorithms.RsaSha256),
        });
    }

    private sealed record IssuedCode(OidcPerson Person, string Nonce, string Challenge, string RedirectUri);
}

/// <summary>A person as the issuer knows them.</summary>
public sealed record OidcPerson(string Subject, string Email, string Name = "Pat Example")
{
    public string SessionId { get; } = Guid.NewGuid().ToString();
}

/// <summary>Connects the API to the issuers of a test and to nothing else.</summary>
public sealed class IssuerNetwork(IReadOnlyList<OidcIssuer> issuers) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var issuer = issuers.SingleOrDefault(item => new Uri(item.Issuer).Host == request.RequestUri!.Host)
            ?? throw new InvalidOperationException($"The API called {request.RequestUri!.Host}.");
        return issuer.RespondAsync(request, cancellationToken);
    }
}
