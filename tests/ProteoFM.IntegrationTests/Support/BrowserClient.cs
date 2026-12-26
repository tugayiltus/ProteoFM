using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>Behaves like the web client: keeps cookies and sends an antiforgery token with each write.</summary>
public sealed class BrowserClient(HttpMessageHandler handler) : IDisposable
{
    public const string SessionCookie = "__Host-proteofm-session";
    private const string OnboardingCookie = "__Host-proteofm-onboarding";
    private const string AntiforgeryHeader = "X-CSRF-TOKEN";
    private static readonly Uri Origin = new("https://localhost");
    private readonly HttpClient http = new(handler) { BaseAddress = Origin };
    private readonly CookieContainer cookies = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>The client address that the gateway, or an attacker, claims in a header.</summary>
    public string? ForwardedFor { get; set; }

    /// <summary>The languages that the browser asks for, as in the header.</summary>
    public string? AcceptLanguage { get; set; }

    /// <summary>The name of the server that a request claims to ask.</summary>
    public string? ClaimedHost { get; set; }

    public string? SessionKey
    {
        get => cookies.GetCookies(Origin)[SessionCookie]?.Value;
        set => cookies.Add(Origin, new Cookie(SessionCookie, value) { Secure = true });
    }

    /// <summary>The key of a person who confirmed an address and has no session yet.</summary>
    public string? OnboardingKey
    {
        get => cookies.GetCookies(Origin)[OnboardingCookie]?.Value;
        set => cookies.Add(Origin, new Cookie(OnboardingCookie, value) { Secure = true });
    }

    public Task<HttpResponseMessage> GetAsync(string path) => SendAsync(HttpMethod.Get, path, null, null);

    public async Task<JsonElement> GetJsonAsync(string path)
    {
        using var response = await GetAsync(path);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>(Token);
    }

    public Task<HttpResponseMessage> PostWithoutTokenAsync(string path, object body) =>
        SendAsync(HttpMethod.Post, path, body, null);

    public async Task<HttpResponseMessage> PostAsync(string path, object? body = null, string? idempotencyKey = null)
    {
        var token = (await GetJsonAsync("/api/v1/antiforgery")).GetProperty("token").GetString();
        return await SendAsync(HttpMethod.Post, path, body, token, idempotencyKey);
    }

    public async Task<HttpResponseMessage> PutAsync(string path, object body, string? idempotencyKey = null)
    {
        var token = (await GetJsonAsync("/api/v1/antiforgery")).GetProperty("token").GetString();
        return await SendAsync(HttpMethod.Put, path, body, token, idempotencyKey);
    }

    public async Task<HttpResponseMessage> DeleteAsync(string path)
    {
        var token = (await GetJsonAsync("/api/v1/antiforgery")).GetProperty("token").GetString();
        return await SendAsync(HttpMethod.Delete, path, null, token);
    }

    public Task<HttpResponseMessage> SignInAsync(string organization, string email, string password) =>
        PostAsync("/api/v1/auth/local/sign-in", new { organization, email, password });

    public static async Task<string?> ReadCodeAsync(HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        return problem.GetProperty("code").GetString();
    }

    public void Dispose() => http.Dispose();

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string path, object? body, string? token, string? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(method, path);
        var address = new Uri(Origin, path);
        if (cookies.GetCookieHeader(address) is { Length: > 0 } header)
        {
            request.Headers.Add("Cookie", header);
        }

        if (ForwardedFor is not null)
        {
            request.Headers.Add("X-Forwarded-For", ForwardedFor);
        }

        if (AcceptLanguage is not null)
        {
            request.Headers.Add("Accept-Language", AcceptLanguage);
        }

        if (ClaimedHost is not null)
        {
            request.Headers.Host = ClaimedHost;
            request.Headers.Add("X-Forwarded-Host", ClaimedHost);
        }

        if (token is not null)
        {
            request.Headers.Add(AntiforgeryHeader, token);
        }

        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        request.Content = body is null ? null : body as HttpContent ?? JsonContent.Create(body);
        var response = await http.SendAsync(request, Token);
        if (response.Headers.TryGetValues("Set-Cookie", out var values))
        {
            foreach (var value in values)
            {
                cookies.SetCookies(address, value);
            }
        }

        return response;
    }
}
