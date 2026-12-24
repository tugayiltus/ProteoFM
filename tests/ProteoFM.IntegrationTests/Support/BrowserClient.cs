using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>Behaves like the web client: keeps cookies and sends an antiforgery token with each write.</summary>
public sealed class BrowserClient(HttpMessageHandler handler) : IDisposable
{
    public const string SessionCookie = "__Host-proteofm-session";
    private const string AntiforgeryHeader = "X-CSRF-TOKEN";
    private static readonly Uri Origin = new("https://localhost");
    private readonly HttpClient http = new(handler) { BaseAddress = Origin };
    private readonly CookieContainer cookies = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public string? SessionKey
    {
        get => cookies.GetCookies(Origin)[SessionCookie]?.Value;
        set => cookies.Add(Origin, new Cookie(SessionCookie, value) { Secure = true });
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

    public async Task<HttpResponseMessage> PostAsync(string path, object? body = null)
    {
        var token = (await GetJsonAsync("/api/v1/antiforgery")).GetProperty("token").GetString();
        return await SendAsync(HttpMethod.Post, path, body, token);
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

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, string? token)
    {
        using var request = new HttpRequestMessage(method, path);
        if (cookies.GetCookieHeader(Origin) is { Length: > 0 } header)
        {
            request.Headers.Add("Cookie", header);
        }

        if (token is not null)
        {
            request.Headers.Add(AntiforgeryHeader, token);
        }

        request.Content = body is null ? null : JsonContent.Create(body);
        var response = await http.SendAsync(request, Token);
        if (response.Headers.TryGetValues("Set-Cookie", out var values))
        {
            foreach (var value in values)
            {
                cookies.SetCookies(Origin, value);
            }
        }

        return response;
    }
}
