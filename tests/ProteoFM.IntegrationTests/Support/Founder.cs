using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Npgsql;

namespace ProteoFM.IntegrationTests.Support;

/// <summary>A person with a confirmed address who opens organizations.</summary>
public sealed class Founder(DatabaseFixture database, BrowserClient browser, string email) : IDisposable
{
    private const string Organizations = "/api/v1/onboarding/organizations";

    /// <summary>The setting that lets people open organizations. It is off in every installation until then.</summary>
    public static readonly IReadOnlyDictionary<string, string?> Open =
        new Dictionary<string, string?> { ["Onboarding:Enabled"] = "true" };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public string Email => email;

    public BrowserClient Browser => browser;

    /// <summary>Settings with other limits, and with the switch on.</summary>
    public static IReadOnlyDictionary<string, string?> OpenWith(string name, int value) =>
        new Dictionary<string, string?>(Open) { [$"Onboarding:{name}"] = $"{value}" };

    /// <summary>Registers without the message: the code is put in the database, where only its hash is kept.</summary>
    public static async Task<Founder> RegisterAsync(DatabaseFixture database, ApiHost api, string? email = null)
    {
        ArgumentNullException.ThrowIfNull(api);
        var founder = new Founder(database, api.CreateBrowser(), email ?? $"founder-{Guid.NewGuid():N}@example.test");
        var confirmed = await founder.ConfirmAsync(await founder.CreateCodeAsync());
        Assert.Equal(HttpStatusCode.NoContent, confirmed.Status);
        return founder;
    }

    public async Task<string> CreateCodeAsync(string expires = "2099-01-01")
    {
        var code = $"{Guid.NewGuid():N}";
        await ExecuteAsync(
            "INSERT INTO identity.registrations (id, email, normalized_email, locale, code_hash, mail_attempts, "
            + "created_at, expires_at) VALUES (gen_random_uuid(), $1, upper($1), 'de', $2, 0, now(), $3::timestamptz)",
            email, SHA256.HashData(Encoding.UTF8.GetBytes(code)), DateTimeOffset.Parse(
                expires, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal));
        return code;
    }

    public Task<Answer> ConfirmAsync(
        string code, string? password = null, string? displayName = "Founder", string? mfaCode = null) =>
        OrganizationClient.AnswerAsync(browser.PostAsync(
            "/api/v1/registration/confirm", new { code, displayName, password = password ?? TestOrganization.Password, mfaCode }));

    public Task<Answer> OpenAsync(string? key, string name = "Example Works", string facilityName = "Main site") =>
        OrganizationClient.AnswerAsync(browser.PostAsync(
            Organizations, new { name, sector = "Offices", timeZone = "Europe/Istanbul", facilityName }, key));

    public Task<JsonElement> ReadAsync(string? key = null) =>
        browser.GetJsonAsync($"/api/v1/onboarding?attempt={key}");

    /// <summary>Counts the organizations, sites, memberships, roles and attempts that belong to the person.</summary>
    public async Task<string> CountAsync() => (string)(await ExecuteAsync(
        """
        WITH person AS (SELECT id FROM identity.users WHERE email = $1),
        member AS (SELECT m.* FROM identity.memberships m JOIN person p ON p.id = m.user_id)
        SELECT concat_ws(' ', (SELECT count(*) FROM platform.tenants t JOIN member m ON m.tenant_id = t.id),
            (SELECT count(*) FROM org.facilities f JOIN member m ON m.tenant_id = f.tenant_id),
            (SELECT count(*) FROM member),
            (SELECT count(*) FROM identity.role_assignments r JOIN member m ON m.id = r.membership_id),
            (SELECT count(*) FROM identity.onboarding_attempts a JOIN person p ON p.id = a.user_id))
        """, email))!;

    /// <summary>Uses the superuser, so that checking does not depend on the policies under test.</summary>
    public async Task<object?> ExecuteAsync(string sql, params object[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        await using var connection = await DatabaseFixture.OpenAsync(database.SuperuserConnection);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var value in values)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        return await command.ExecuteScalarAsync(Token);
    }

    public void Dispose() => browser.Dispose();
}
