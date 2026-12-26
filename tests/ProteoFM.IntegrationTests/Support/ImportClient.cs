using System.Net;
using System.Text;
using System.Text.Json;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>Imports files into one organization, as the person who is signed in.</summary>
public sealed class ImportClient(BrowserClient browser, TestOrganization organization)
{
    private readonly OrganizationClient client = new(browser, organization);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public string Address => $"/api/v1/orgs/{organization.Id}/imports";

    public OrganizationClient Records => client;

    public async Task<Answer> PreviewAsync(string kind, string text, Guid? facilityId = null, object? mapping = null) =>
        await OrganizationClient.AnswerAsync(SendAsync(kind, Encoding.UTF8.GetBytes(text), facilityId, mapping));

    public async Task<HttpResponseMessage> SendAsync(
        string kind, byte[] content, Guid? facilityId = null, object? mapping = null)
    {
        using var form = Form(kind, content, facilityId);
        if (mapping is not null)
        {
            form.Add(new StringContent(JsonSerializer.Serialize(mapping)), "mapping");
        }

        return await browser.PostAsync($"{Address}/preview", form);
    }

    /// <summary>The form of a preview, for a test that changes it before it is sent.</summary>
    public MultipartFormDataContent Form(string kind, byte[] content, Guid? facilityId = null) => new()
    {
        { new ByteArrayContent(content), "file", "file.csv" },
        { new StringContent(kind), "kind" },
        { new StringContent($"{facilityId ?? organization.FacilityId}"), "facilityId" },
    };

    /// <summary>Sends a form without its last bytes, as when the connection of a client breaks.</summary>
    public async Task<Answer> SendCutAsync(string kind, string text, int missingBytes)
    {
        using var form = Form(kind, Encoding.UTF8.GetBytes(text));
        var bytes = await form.ReadAsByteArrayAsync(Token);
        using var cut = new ByteArrayContent(bytes[..^missingBytes]);
        cut.Headers.ContentType = form.Headers.ContentType;
        return await client.PostAsync("imports/preview", cut);
    }

    /// <summary>Confirms a preview that has to be free of errors.</summary>
    public Task<Answer> ApplyAsync(Answer preview, string? key = null)
    {
        ArgumentNullException.ThrowIfNull(preview);
        return client.PostAsync($"imports/{preview.Id}/apply", new { version = preview.Version }, key);
    }

    /// <summary>Previews and confirms a file that has to be free of errors.</summary>
    public async Task<Answer> ImportAsync(string kind, string text)
    {
        var preview = await PreviewAsync(kind, text);
        Assert.Equal((HttpStatusCode.Created, "Ready"), (preview.Status, StatusOf(preview)));
        var applied = await ApplyAsync(preview);
        Assert.Equal((HttpStatusCode.Created, "Applied"), (applied.Status, StatusOf(applied)));
        return applied;
    }

    /// <summary>Reads a file such as a template or a report.</summary>
    public async Task<string> ReadTextAsync(string path)
    {
        using var response = await browser.GetAsync($"{Address}/{path}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        return await response.Content.ReadAsStringAsync(Token);
    }

    public static string? StatusOf(Answer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return answer.Body.GetProperty("status").GetString();
    }

    /// <summary>The number of new, faulty and skipped rows.</summary>
    public static (int New, int Invalid, int Skipped) CountsOf(Answer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return (answer.Body.GetProperty("validCount").GetInt32(), answer.Body.GetProperty("invalidCount").GetInt32(),
            answer.Body.GetProperty("skippedCount").GetInt32());
    }

    /// <summary>The reasons as row, field and code.</summary>
    public static IEnumerable<(int Row, string? Column, string? Code)> IssuesOf(Answer answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return answer.Body.GetProperty("issues").GetProperty("items").EnumerateArray().Select(issue => (
            issue.GetProperty("row").GetInt32(), issue.GetProperty("column").GetString(),
            issue.GetProperty("code").GetString()));
    }
}
