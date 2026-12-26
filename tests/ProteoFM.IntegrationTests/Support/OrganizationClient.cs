using System.Net;
using System.Text.Json;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>Reads and changes the records of one organization through the API, as the person who is signed in.</summary>
public sealed class OrganizationClient(BrowserClient browser, TestOrganization organization)
{
    public Task<JsonElement> ReadAsync(string path) => browser.GetJsonAsync(Address(path));

    public Task<Answer> GetAsync(string path) => AnswerAsync(browser.GetAsync(Address(path)));

    public async Task<byte[]> ReadBytesAsync(string path)
    {
        using var response = await browser.GetAsync(Address(path));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
    }

    public Task<Answer> PostAsync(string path, object body, string? idempotencyKey = null) =>
        AnswerAsync(browser.PostAsync(Address(path), body, idempotencyKey));

    public Task<Answer> PutAsync(string path, object body) => AnswerAsync(browser.PutAsync(Address(path), body));

    public Task<Answer> DeleteAsync(string path) => AnswerAsync(browser.DeleteAsync(Address(path)));

    /// <summary>Finds the membership of a person by the email address.</summary>
    public async Task<Guid> MemberAsync(string email)
    {
        var found = await ReadAsync($"members?search={Uri.EscapeDataString(email)}");
        return Assert.Single(found.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();
    }

    /// <summary>Adds a member with one role in the first facility, and returns the membership.</summary>
    public async Task<Guid> AddMemberAsync(string name, Modules.Identity.Role role)
    {
        var email = $"{name}@{organization.Slug}.test";
        await organization.AddMemberAsync(email, role);
        return await MemberAsync(email);
    }

    public async Task<Guid> AddFacilityAsync(string code)
    {
        var created = await PostAsync("locations", new { kind = "Facility", code, name = code, timeZone = "UTC" });
        Assert.Equal(HttpStatusCode.Created, created.Status);
        return created.Id;
    }

    public static async Task<Answer> AnswerAsync(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        return new Answer(response.StatusCode, text.Length == 0 ? default : JsonSerializer.Deserialize<JsonElement>(text));
    }

    private string Address(string path) => $"/api/v1/orgs/{organization.Id}/{path}";
}

/// <summary>The status and the body of an answer.</summary>
public sealed record Answer(HttpStatusCode Status, JsonElement Body)
{
    public Guid Id => Body.GetProperty("id").GetGuid();

    public int Version => Body.GetProperty("version").GetInt32();

    public (HttpStatusCode Status, string? Code) Refusal => (Status, Body.GetProperty("code").GetString());

    /// <summary>The fields that a refused request names.</summary>
    public IEnumerable<string> Fields => Body.GetProperty("errors").EnumerateObject().Select(error => error.Name);
}
