using System.Net;
using System.Text.Json;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>One open window that follows the messages of its person, or something else that is live.</summary>
public sealed class LiveConnection : IDisposable
{
    private const string DataLine = "data: ";

    /// <summary>The server looks every two seconds. More than that is only for a busy computer.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly HttpClient http;
    private readonly HttpResponseMessage response;
    private readonly StreamReader reader;

    private LiveConnection(HttpClient http, HttpResponseMessage response, Stream content)
    {
        this.http = http;
        this.response = response;
        reader = new StreamReader(content);
    }

    public HttpStatusCode Status => response.StatusCode;

    public string? ContentType => response.Content.Headers.ContentType?.MediaType;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static async Task<LiveConnection> OpenAsync(
        ApiHost api, TestOrganization organization, BrowserClient browser, string path = "messages/live")
    {
        ArgumentNullException.ThrowIfNull(api);
        ArgumentNullException.ThrowIfNull(organization);
        ArgumentNullException.ThrowIfNull(browser);
        var http = new HttpClient(api.Server.CreateHandler()) { BaseAddress = new Uri("https://localhost") };
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/orgs/{organization.Id}/{path}");
        request.Headers.Add("Cookie", $"{BrowserClient.SessionCookie}={browser.SessionKey}");
        var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, Token);
        return new LiveConnection(http, response, await response.Content.ReadAsStreamAsync(Token));
    }

    /// <summary>The next signal, or null when the server has closed the connection.</summary>
    public async Task<JsonElement?> ReadAsync()
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(Patience);
        while (await reader.ReadLineAsync(limit.Token) is { } line)
        {
            if (line.StartsWith(DataLine, StringComparison.Ordinal))
            {
                return JsonSerializer.Deserialize<JsonElement>(line[DataLine.Length..]);
            }
        }

        return null;
    }

    /// <summary>Reads on until a signal of this kind comes.</summary>
    public async Task<JsonElement> WaitAsync(string kind)
    {
        while (await ReadAsync() is { } signal)
        {
            if (signal.GetProperty("kind").GetString() == kind)
            {
                return signal;
            }
        }

        throw new InvalidOperationException($"The connection has ended without {kind}.");
    }

    public void Dispose()
    {
        reader.Dispose();
        response.Dispose();
        http.Dispose();
    }
}
